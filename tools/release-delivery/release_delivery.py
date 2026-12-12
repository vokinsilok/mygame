"""Изолированная упаковка и проверка подписанных TEST_ONLY releases."""

from __future__ import annotations

import argparse
import base64
import hashlib
import json
import os
import re
import shutil
import stat
import tarfile
import tempfile
import time
from pathlib import Path, PurePosixPath
from typing import Any, NoReturn, cast

from cryptography.exceptions import InvalidSignature
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import padding, rsa

FORMAT = "devgame.release.v1"
MAX_MANIFEST = 16 * 1024 * 1024
MAX_FILES = 100000
MAX_FILE = 8 * 1024**3
MAX_TOTAL = 32 * 1024**3
ID = re.compile(r"[A-Za-z0-9][A-Za-z0-9._-]{0,79}\Z")
HEX = re.compile(r"[0-9a-f]{64}\Z")
RESERVED = {
    "CON",
    "PRN",
    "AUX",
    "NUL",
    *(f"COM{i}" for i in range(1, 10)),
    *(f"LPT{i}" for i in range(1, 10)),
}


class ReleaseError(ValueError):
    """Отказ до публикации либо активации."""


def require(condition: bool, code: str) -> None:
    if not condition:
        raise ReleaseError(code)


def canonical(value: Any) -> bytes:
    return json.dumps(
        value, sort_keys=True, separators=(",", ":"), ensure_ascii=True, allow_nan=False
    ).encode("ascii")


def pairs(items: list[tuple[str, Any]]) -> dict[str, Any]:
    result: dict[str, Any] = {}
    for key, value in items:
        require(key not in result, "DUPLICATE_FIELD")
        result[key] = value
    return result


def reject_json_number(value: str) -> NoReturn:
    raise ReleaseError("JSON_NUMBER_FORBIDDEN")


def load(data: bytes) -> Any:
    require(len(data) <= MAX_MANIFEST, "MANIFEST_LIMIT")
    try:
        return json.loads(
            data,
            object_pairs_hook=pairs,
            parse_float=reject_json_number,
            parse_constant=reject_json_number,
        )
    except (UnicodeError, json.JSONDecodeError) as exc:
        raise ReleaseError("INVALID_JSON") from exc


def b64(data: bytes) -> str:
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode("ascii")


def unb64(value: str) -> bytes:
    require(
        isinstance(value, str) and re.fullmatch(r"[A-Za-z0-9_-]*", value) is not None,
        "INVALID_BASE64",
    )
    try:
        decoded = base64.urlsafe_b64decode(value + "=" * (-len(value) % 4))
    except ValueError as exc:
        raise ReleaseError("INVALID_BASE64") from exc
    require(b64(decoded) == value, "NONCANONICAL_BASE64")
    return decoded


def path_check(value: str) -> None:
    require(
        isinstance(value, str) and 0 < len(value.encode("utf-8")) <= 240, "INVALID_PATH"
    )
    require(
        all(32 <= ord(c) < 127 for c in value)
        and "\\" not in value
        and not any(char in value for char in ':?*"<>|'),
        "INVALID_PATH",
    )
    parts = value.split("/")
    require(
        not PurePosixPath(value).is_absolute()
        and all(p not in {"", ".", ".."} for p in parts),
        "INVALID_PATH",
    )
    require(
        all(
            not p.endswith((".", " ")) and p.split(".")[0].upper() not in RESERVED
            for p in parts
        ),
        "INVALID_PATH",
    )


def client_check(path: str) -> None:
    parts = [p.lower() for p in path.split("/")]
    require(
        not any(
            p in {"private", "pki", "secrets", "server", "dedicated"} for p in parts
        ),
        "CLIENT_PRIVATE_FILE",
    )
    require(
        not path.lower().endswith((".key", ".pem", ".pfx", ".p12")),
        "CLIENT_PRIVATE_FILE",
    )
    require(
        not any(".server." in p or ".dedicated." in p for p in parts),
        "CLIENT_SERVER_ASSEMBLY",
    )


def deadline_check(deadline: float) -> None:
    require(time.monotonic() < deadline, "DEADLINE")


def digest_file(
    path: Path, deadline: float, maximum: int = MAX_TOTAL + MAX_FILES * 1024
) -> tuple[int, str]:
    count = 0
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        while chunk := stream.read(1024 * 1024):
            deadline_check(deadline)
            count += len(chunk)
            require(count <= maximum, "SIZE_LIMIT")
            digest.update(chunk)
    return count, digest.hexdigest()


def fields(value: Any, expected: set[str]) -> None:
    require(isinstance(value, dict) and set(value) == expected, "INVALID_FIELDS")


def artifact_name(target: dict[str, Any]) -> str:
    return f"{target['os']}-{target['arch']}-{target['role']}.tar"


def validate_variant(variant: Any) -> None:
    fields(variant, {"target", "entrypoint", "artifact", "files"})
    fields(variant["target"], {"os", "arch", "role"})
    target = variant["target"]
    require(
        target["os"] in ("macos", "windows", "linux")
        and target["arch"] in ("x86_64", "arm64", "universal2")
        and target["role"] in ("client", "server"),
        "INVALID_TARGET",
    )
    require(target["arch"] != "universal2" or target["os"] == "macos", "INVALID_TARGET")
    fields(variant["artifact"], {"name", "sha256", "size"})
    artifact = variant["artifact"]
    require(
        artifact["name"] == artifact_name(variant["target"])
        and isinstance(artifact["sha256"], str)
        and HEX.fullmatch(artifact["sha256"]) is not None,
        "INVALID_ARTIFACT",
    )
    require(
        type(artifact["size"]) is int
        and 0 < artifact["size"] <= MAX_TOTAL + MAX_FILES * 1024,
        "SIZE_LIMIT",
    )
    rows = variant["files"]
    require(isinstance(rows, list) and 0 < len(rows) <= MAX_FILES, "FILE_COUNT")
    names: list[str] = []
    total = 0
    for row in rows:
        fields(row, {"path", "size", "sha256", "mode"})
        path_check(row["path"])
        if variant["target"]["role"] == "client":
            client_check(row["path"])
        names.append(row["path"])
        require(type(row["size"]) is int and 0 <= row["size"] <= MAX_FILE, "SIZE_LIMIT")
        require(
            type(row["mode"]) is int and row["mode"] in (0o644, 0o755), "INVALID_MODE"
        )
        require(
            isinstance(row["sha256"], str) and HEX.fullmatch(row["sha256"]) is not None,
            "INVALID_DIGEST",
        )
        total += row["size"]
    require(
        total <= MAX_TOTAL
        and names == sorted(names)
        and len({p.casefold() for p in names}) == len(names),
        "INVENTORY_CONFLICT",
    )
    lowered = {n.casefold() for n in names}
    require(
        not any(
            "/".join(n.split("/")[:i]).casefold() in lowered
            for n in names
            for i in range(1, len(n.split("/")))
        ),
        "PATH_PREFIX_CONFLICT",
    )
    require(variant["entrypoint"] in names, "ENTRYPOINT_MISSING")
    require(
        variant["target"]["os"] == "windows"
        or next(r["mode"] for r in rows if r["path"] == variant["entrypoint"]) == 0o755,
        "ENTRYPOINT_MODE",
    )


def validate(payload: Any) -> None:
    fields(
        payload,
        {
            "release_id",
            "sequence",
            "issued_at",
            "expires_at",
            "channel",
            "compatibility",
            "provenance",
            "variants",
        },
    )
    require(
        isinstance(payload["release_id"], str)
        and ID.fullmatch(payload["release_id"]) is not None,
        "INVALID_ID",
    )
    require(payload["channel"] == "TEST_ONLY", "INVALID_CHANNEL")
    for name in ("sequence", "issued_at", "expires_at"):
        require(
            type(payload[name]) is int and 0 <= payload[name] <= 2**53 - 1,
            "INVALID_INTEGER",
        )
    require(
        payload["issued_at"]
        < payload["expires_at"]
        <= payload["issued_at"] + 7 * 86400,
        "INVALID_LIFETIME",
    )
    fields(
        payload["compatibility"],
        {
            "protocol",
            "profile_id",
            "profile_revision",
            "profile_sha256",
            "content_sha256",
        },
    )
    for key in ("protocol", "profile_id", "profile_revision"):
        require(
            isinstance(payload["compatibility"][key], str)
            and ID.fullmatch(payload["compatibility"][key]) is not None,
            "INVALID_COMPATIBILITY",
        )
    fields(payload["provenance"], {"source_sha256", "deps_sha256", "evidence_sha256"})
    for value in [
        payload["compatibility"]["profile_sha256"],
        payload["compatibility"]["content_sha256"],
        *payload["provenance"].values(),
    ]:
        require(
            isinstance(value, str) and HEX.fullmatch(value) is not None,
            "INVALID_DIGEST",
        )
    require(
        isinstance(payload["variants"], list) and 0 < len(payload["variants"]) <= 12,
        "VARIANT_COUNT",
    )
    require(
        sum(len(v.get("files", [])) for v in payload["variants"] if isinstance(v, dict))
        <= MAX_FILES,
        "FILE_COUNT",
    )
    targets = []
    for variant in payload["variants"]:
        validate_variant(variant)
        targets.append(artifact_name(variant["target"]))
    require(
        sum(r["size"] for v in payload["variants"] for r in v["files"]) <= MAX_TOTAL,
        "SIZE_LIMIT",
    )
    require(
        targets == sorted(targets) and len(set(targets)) == len(targets),
        "TARGET_CONFLICT",
    )
    # universal2 покрывает оба native Mac target, одновременный второй выбор неоднозначен.
    for variant in payload["variants"]:
        t = variant["target"]
        if t["arch"] == "universal2":
            require(
                not any(
                    v["target"]["os"] == t["os"]
                    and v["target"]["role"] == t["role"]
                    and v["target"]["arch"] != "universal2"
                    for v in payload["variants"]
                ),
                "TARGET_AMBIGUOUS",
            )


def select_variant(payload: dict[str, Any], target: dict[str, str]) -> dict[str, Any]:
    matches = [
        v
        for v in payload["variants"]
        if v["target"]["os"] == target.get("os")
        and v["target"]["role"] == target.get("role")
        and (
            v["target"]["arch"] == target.get("arch")
            or v["target"]["arch"] == "universal2"
            and target.get("arch") in ("x86_64", "arm64")
        )
    ]
    require(len(matches) == 1, "TARGET_MISMATCH")
    return cast(dict[str, Any], matches[0])


def pss() -> padding.PSS:
    return padding.PSS(mgf=padding.MGF1(hashes.SHA256()), salt_length=32)


def signed_bytes(key_id: str, payload: bytes) -> bytes:
    require(
        isinstance(key_id, str) and ID.fullmatch(key_id) is not None, "INVALID_KEY_ID"
    )
    return FORMAT.encode() + b"\n" + key_id.encode("ascii") + b"\n" + payload


def sign(payload: dict[str, Any], key_id: str, private: rsa.RSAPrivateKey) -> bytes:
    validate(payload)
    require(
        private.key_size == 3072 and private.public_key().public_numbers().e == 65537,
        "KEY_SIZE",
    )
    raw = canonical(payload)
    envelope = {
        "format": FORMAT,
        "key_id": key_id,
        "payload": b64(raw),
        "signature": b64(
            private.sign(signed_bytes(key_id, raw), pss(), hashes.SHA256())
        ),
    }
    data = canonical(envelope)
    require(len(data) <= MAX_MANIFEST, "MANIFEST_LIMIT")
    return data


def verify_manifest(
    data: bytes,
    trust: dict[str, bytes],
    *,
    now: int,
    minimum_sequence: int,
    expected: dict[str, Any],
    revoked: frozenset[str] = frozenset(),
) -> dict[str, Any]:
    envelope = load(data)
    fields(envelope, {"format", "key_id", "payload", "signature"})
    require(envelope["format"] == FORMAT, "INVALID_FORMAT")
    key_id = envelope["key_id"]
    require(
        isinstance(key_id, str) and key_id in trust and key_id not in revoked,
        "UNTRUSTED_KEY",
    )
    raw = unb64(envelope["payload"])
    try:
        public = serialization.load_pem_public_key(trust[key_id])
        require(
            isinstance(public, rsa.RSAPublicKey)
            and public.key_size == 3072
            and public.public_numbers().e == 65537,
            "KEY_SIZE",
        )
        assert isinstance(public, rsa.RSAPublicKey)
        public.verify(
            unb64(envelope["signature"]),
            signed_bytes(key_id, raw),
            pss(),
            hashes.SHA256(),
        )
    except (InvalidSignature, ValueError) as exc:
        raise ReleaseError("INVALID_SIGNATURE") from exc
    payload = load(raw)
    require(canonical(payload) == raw, "NONCANONICAL_PAYLOAD")
    validate(payload)
    require(payload["issued_at"] <= now < payload["expires_at"], "EXPIRED_OR_FUTURE")
    require(payload["sequence"] >= minimum_sequence, "REPLAY")
    fields(expected, {"release_id", "compatibility", "variant_target"})
    require(
        all(payload[k] == expected[k] for k in ("release_id", "compatibility")),
        "EXPECTED_MISMATCH",
    )
    select_variant(payload, expected["variant_target"])
    return cast(dict[str, Any], payload)


def preflight_ustar(
    path: Path, payload: dict[str, Any], size: int, deadline: float
) -> None:
    """Проверяет только fixed-size USTAR headers до общего parser и его side effects."""
    data_end = 0
    with path.open("rb") as stream:
        for row in payload["files"]:
            deadline_check(deadline)
            header = stream.read(512)
            require(len(header) == 512, "TAR_MISSING")
            # PAX/GNU/link headers запрещены до чтения заявленного ими body.
            require(header[156:157] == tarfile.REGTYPE, "TAR_TYPE")
            expected = tarfile.TarInfo(row["path"])
            expected.size, expected.mode = row["size"], row["mode"]
            require(header == expected.tobuf(format=tarfile.USTAR_FORMAT), "TAR_HEADER")
            padding = (-row["size"]) % 512
            data_end += 512 + row["size"] + padding
            require(data_end <= size, "TAR_TRUNCATED")
            stream.seek(row["size"], os.SEEK_CUR)
            require(stream.read(padding) == bytes(padding), "TAR_PADDING")
        eof_size = 2 * tarfile.BLOCKSIZE
        expected_size = (
            (data_end + eof_size + tarfile.RECORDSIZE - 1) // tarfile.RECORDSIZE
        ) * tarfile.RECORDSIZE
        require(size == expected_size, "TAR_SIZE")
        # Два EOF blocks и округление record дают максимум RECORDSIZE+BLOCKSIZE.
        trailer_size = size - data_end
        require(
            eof_size <= trailer_size <= tarfile.RECORDSIZE + tarfile.BLOCKSIZE,
            "TAR_SIZE",
        )
        require(stream.read(trailer_size) == bytes(trailer_size), "TAR_TRAILER")
        require(stream.read(1) == b"", "TAR_EXTRA")


def verify_artifact(
    path: Path, payload: dict[str, Any], deadline: float | None = None
) -> None:
    validate_variant(payload)
    deadline = deadline or time.monotonic() + 300
    size, digest = digest_file(path, deadline)
    require(
        size == payload["artifact"]["size"] and digest == payload["artifact"]["sha256"],
        "ARTIFACT_DIGEST",
    )
    preflight_ustar(path, payload, size, deadline)
    with tarfile.open(path, mode="r:") as archive:
        for row in payload["files"]:
            deadline_check(deadline)
            member = archive.next()
            if member is None:
                raise ReleaseError("TAR_MISSING")
            require(
                member is not None
                and member.isfile()
                and not member.pax_headers
                and member.name == row["path"]
                and member.size == row["size"]
                and member.mode == row["mode"],
                "TAR_INVENTORY",
            )
            require(
                member.uid == member.gid == member.mtime == 0
                and member.uname == member.gname == "",
                "TAR_METADATA",
            )
            canonical_member = tarfile.TarInfo(row["path"])
            canonical_member.size, canonical_member.mode = row["size"], row["mode"]
            with path.open("rb") as raw_stream:
                raw_stream.seek(member.offset)
                require(
                    raw_stream.read(512)
                    == canonical_member.tobuf(format=tarfile.USTAR_FORMAT),
                    "TAR_HEADER",
                )
            stream = archive.extractfile(member)
            if stream is None:
                raise ReleaseError("TAR_FILE")
            digest_object = hashlib.sha256()
            with stream:
                while chunk := stream.read(1024 * 1024):
                    deadline_check(deadline)
                    digest_object.update(chunk)
            require(digest_object.hexdigest() == row["sha256"], "FILE_DIGEST")
        require(archive.next() is None, "TAR_EXTRA")


def package_variant(
    source: Path,
    inventory: list[str],
    target: dict[str, str],
    entrypoint: str,
    artifact: Path,
) -> dict[str, Any]:
    deadline = time.monotonic() + 300
    require(
        0 < len(inventory) <= MAX_FILES and len(set(inventory)) == len(inventory),
        "FILE_COUNT",
    )
    source = source.resolve(strict=True)
    rows: list[dict[str, Any]] = []
    total_size = 0
    for name in sorted(inventory):
        path_check(name)
        path = source / name
        require(
            not any(
                p.is_symlink()
                for p in [
                    path,
                    *list(path.parents)[: len(PurePosixPath(name).parts) - 1],
                ]
            ),
            "SYMLINK",
        )
        info = path.stat()
        require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1, "NONREGULAR_FILE")
        require(path.resolve().is_relative_to(source), "PATH_ESCAPE")
        total_size += info.st_size
        require(info.st_size <= MAX_FILE and total_size <= MAX_TOTAL, "SIZE_LIMIT")
        size, digest = digest_file(path, deadline, MAX_FILE)
        require(size == info.st_size, "SOURCE_CHANGED")
        rows.append(
            {
                "path": name,
                "size": size,
                "sha256": digest,
                "mode": 0o755 if info.st_mode & 0o111 else 0o644,
            }
        )
    variant = {
        "target": target,
        "entrypoint": entrypoint,
        "files": rows,
        "artifact": {"name": artifact_name(target), "size": 10240, "sha256": "0" * 64},
    }
    validate_variant(variant)
    require(not artifact.exists(), "IMMUTABLE_ARTIFACT_EXISTS")
    created = False
    try:
        with tarfile.open(artifact, "x", format=tarfile.USTAR_FORMAT) as archive:
            created = True
            for row in rows:
                deadline_check(deadline)
                member = tarfile.TarInfo(row["path"])
                member.size, member.mode = row["size"], row["mode"]
                with (source / row["path"]).open("rb") as stream:
                    archive.addfile(member, stream)
        size, digest = digest_file(artifact, deadline)
        variant["artifact"] = {
            "name": artifact_name(target),
            "size": size,
            "sha256": digest,
        }
        verify_artifact(artifact, variant, deadline)
        return variant
    except BaseException:
        if created:
            artifact.unlink(missing_ok=True)
        raise


def publish(
    payload: dict[str, Any],
    artifacts: dict[str, Path],
    output: Path,
    key_id: str,
    private: rsa.RSAPrivateKey,
) -> Path:
    deadline = time.monotonic() + 300
    validate(payload)
    require(
        set(artifacts) == {v["artifact"]["name"] for v in payload["variants"]},
        "ARTIFACT_SET",
    )
    output.mkdir(parents=True, exist_ok=True)
    destination = output / str(payload["release_id"])

    def existing() -> Path:
        data = read_json(destination / "manifest.json")
        require(
            data["key_id"] == key_id and unb64(data["payload"]) == canonical(payload),
            "IMMUTABLE_RELEASE_CONFLICT",
        )
        verify_manifest(
            canonical(data),
            {
                key_id: private.public_key().public_bytes(
                    serialization.Encoding.PEM,
                    serialization.PublicFormat.SubjectPublicKeyInfo,
                )
            },
            now=payload["issued_at"],
            minimum_sequence=payload["sequence"],
            expected={
                "release_id": payload["release_id"],
                "compatibility": payload["compatibility"],
                "variant_target": payload["variants"][0]["target"],
            },
        )
        for variant in payload["variants"]:
            verify_artifact(
                destination / variant["artifact"]["name"], variant, deadline
            )
        return destination

    if destination.exists():
        return existing()
    staging = Path(tempfile.mkdtemp(prefix=".staging-", dir=output))
    try:
        for variant in payload["variants"]:
            name = variant["artifact"]["name"]
            # Reuse exact immutable tar bytes; проверка копии до публикации.
            with (
                artifacts[name].open("rb") as source_stream,
                (staging / name).open("xb") as target_stream,
            ):
                copied = 0
                while chunk := source_stream.read(1024 * 1024):
                    deadline_check(deadline)
                    copied += len(chunk)
                    require(copied <= variant["artifact"]["size"], "SIZE_LIMIT")
                    target_stream.write(chunk)
            verify_artifact(staging / name, variant, deadline)
        (staging / "manifest.json").write_bytes(sign(payload, key_id, private))
        for file in staging.iterdir():
            with file.open("rb") as stream:
                os.fsync(stream.fileno())
        directory_fd = os.open(staging, os.O_RDONLY)
        try:
            os.fsync(directory_fd)
        finally:
            os.close(directory_fd)
        lock = output / (".lock-" + payload["release_id"])
        try:
            lock.mkdir()
        except FileExistsError as exc:
            raise ReleaseError("PUBLICATION_BUSY") from exc
        try:
            if destination.exists():
                return existing()
            os.rename(staging, destination)
            directory_fd = os.open(output, os.O_RDONLY)
            try:
                os.fsync(directory_fd)
            finally:
                os.close(directory_fd)
        finally:
            lock.rmdir()
        return destination
    finally:
        if staging.exists():
            shutil.rmtree(staging)


def read_json(path: Path) -> Any:
    with path.open("rb") as stream:
        return load(stream.read(MAX_MANIFEST + 1))


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    packager = commands.add_parser("package")
    for name in (
        "source",
        "inventory",
        "target",
        "entrypoint",
        "artifact",
        "variant-output",
    ):
        packager.add_argument("--" + name, required=True)
    producer = commands.add_parser("publish")
    for name in ("payload", "artifacts", "output", "private-key", "key-id"):
        producer.add_argument("--" + name, required=True)
    consumer = commands.add_parser("verify")
    for name in ("release", "trust", "expected", "minimum-sequence", "now"):
        consumer.add_argument("--" + name, required=True)
    args = parser.parse_args()
    if args.command == "package":
        variant = package_variant(
            Path(args.source),
            read_json(Path(args.inventory)),
            read_json(Path(args.target)),
            args.entrypoint,
            Path(args.artifact),
        )
        with Path(args.variant_output).open("xb") as stream:
            stream.write(canonical(variant))
        print(json.dumps({"code": "PACKAGED", "artifact": variant["artifact"]}))
    elif args.command == "publish":
        key_path = Path(args.private_key)
        require(key_path.stat().st_mode & 0o077 == 0, "PRIVATE_KEY_PERMISSIONS")
        private = serialization.load_pem_private_key(
            key_path.read_bytes(), password=None
        )
        require(isinstance(private, rsa.RSAPrivateKey), "KEY_TYPE")
        assert isinstance(private, rsa.RSAPrivateKey)
        result = publish(
            read_json(Path(args.payload)),
            {k: Path(v) for k, v in read_json(Path(args.artifacts)).items()},
            Path(args.output),
            args.key_id,
            private,
        )
        print(json.dumps({"code": "PUBLISHED", "path": str(result)}))
    else:
        trust_document = read_json(Path(args.trust))
        fields(trust_document, {"keys", "revoked"})
        trust = {k: v.encode("ascii") for k, v in trust_document["keys"].items()}
        folder = Path(args.release)
        with (folder / "manifest.json").open("rb") as stream:
            manifest_bytes = stream.read(MAX_MANIFEST + 1)
        expected = read_json(Path(args.expected))
        payload = verify_manifest(
            manifest_bytes,
            trust,
            now=int(args.now),
            minimum_sequence=int(args.minimum_sequence),
            expected=expected,
            revoked=frozenset(trust_document["revoked"]),
        )
        variant = select_variant(payload, expected["variant_target"])
        verify_artifact(folder / variant["artifact"]["name"], variant)
        print(
            json.dumps(
                {
                    "code": "VERIFIED",
                    "release_id": payload["release_id"],
                    "runtime_release_sha256": hashlib.sha256(
                        canonical(payload)
                    ).hexdigest(),
                    "files": len(variant["files"]),
                }
            )
        )


if __name__ == "__main__":
    main()
