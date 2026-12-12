"""Малые реальные USTAR границы, включая package/sign/publish/verify."""

from __future__ import annotations

import argparse
import hashlib
import importlib.util
import json
import tempfile
import time
from pathlib import Path

from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import rsa


def run(module: str) -> dict:
    spec = importlib.util.spec_from_file_location("boundary_delivery", module)
    assert spec and spec.loader
    d = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(d)
    results = []
    negative = []
    private = rsa.generate_private_key(public_exponent=65537, key_size=3072)
    public = private.public_key().public_bytes(
        serialization.Encoding.PEM, serialization.PublicFormat.SubjectPublicKeyInfo
    )
    with tempfile.TemporaryDirectory() as temporary:
        root = Path(temporary)
        source = root / "source"
        source.mkdir()
        target = {"os": "linux", "arch": "x86_64", "role": "server"}
        for size in sorted(
            set([512 * i for i in range(20)] + [1, 511, 513, 9215, 9217, 9729, 10241])
        ):
            (source / "game").write_bytes(b"a" * size)
            (source / "game").chmod(0o755)
            try:
                variant = d.package_variant(
                    source, ["game"], target, "game", root / f"{size}.tar"
                )
                payload = {
                    "release_id": f"boundary-{size}",
                    "sequence": 1,
                    "issued_at": 1000,
                    "expires_at": 2000,
                    "channel": "TEST_ONLY",
                    "compatibility": {
                        "protocol": "test",
                        "profile_id": "test",
                        "profile_revision": "r3",
                        "profile_sha256": "a" * 64,
                        "content_sha256": "b" * 64,
                    },
                    "provenance": {
                        "source_sha256": "c" * 64,
                        "deps_sha256": "d" * 64,
                        "evidence_sha256": "e" * 64,
                    },
                    "variants": [variant],
                }
                release = d.publish(
                    payload,
                    {variant["artifact"]["name"]: root / f"{size}.tar"},
                    root / "releases",
                    "boundary-test",
                    private,
                )
                expected = {
                    "release_id": payload["release_id"],
                    "compatibility": payload["compatibility"],
                    "variant_target": target,
                }
                decoded = d.verify_manifest(
                    (release / "manifest.json").read_bytes(),
                    {"boundary-test": public},
                    now=1000,
                    minimum_sequence=1,
                    expected=expected,
                )
                d.verify_artifact(
                    release / variant["artifact"]["name"], decoded["variants"][0]
                )
                trailer = (
                    variant["artifact"]["size"] - 512 - ((size + 511) // 512) * 512
                )
                results.append(
                    {"size": size, "status": "VERIFIED", "trailer_bytes": trailer}
                )
                if size == 9216:
                    original = (root / f"{size}.tar").read_bytes()
                    for label, data in (
                        ("missing_eof", original[:9728]),
                        ("one_eof_only", original[:10240]),
                        ("truncated", original[:-1]),
                        ("nonzero_eof", original[:9728] + b"x" + original[9729:]),
                        ("nonzero_trailer", original[:-1] + b"x"),
                        ("extra_zero", original + b"\0"),
                        ("extra_header", original + b"x" * 512),
                    ):
                        path = root / (label + ".tar")
                        path.write_bytes(data)
                        modified = json.loads(json.dumps(variant))
                        modified["artifact"].update(
                            size=len(data), sha256=hashlib.sha256(data).hexdigest()
                        )
                        try:
                            d.verify_artifact(path, modified, time.monotonic() + 10)
                            status = "ACCEPTED"
                        except d.ReleaseError as exc:
                            status = str(exc)
                        negative.append({"case": label, "status": status})
            except d.ReleaseError as exc:
                results.append({"size": size, "status": str(exc)})
    return {"positive": results, "negative": negative}


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--module", required=True)
    args = parser.parse_args()
    print(json.dumps(run(args.module)))


if __name__ == "__main__":
    main()
