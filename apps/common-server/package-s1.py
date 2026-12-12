#!/usr/bin/env python3
"""Локальный TEST_ONLY publisher S3 (сохранённое имя инструмента). Не является production signing/release."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import plistlib
import sys
import tempfile
import time

REPO = Path(__file__).resolve().parents[2]
PROFILE_ID = "s3"
PROFILE_REVISION = "s3.0.0-dev"
PROFILE_SHA256 = hashlib.sha256(PROFILE_REVISION.encode("utf-8")).hexdigest()
sys.path.insert(0, str(REPO / "tools/release-delivery"))
import release_delivery as delivery
from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import rsa


def write_atomic(path, data):
    temporary = path.with_name(path.name + ".pending")
    with temporary.open("wb") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())
    os.replace(temporary, path)


def verify_s3_build(source, entrypoint, os_name, parser):
    targets = {"macos": ("StandaloneOSX", "DevGameS1.app/Contents/MacOS/DevGameS3"), "windows": ("StandaloneWindows64", "DevGameS1.exe")}
    if os_name not in targets:
        parser.error("S3 release предназначен для macOS/Windows client; dedicated распространяется отдельно")
    target, expected_entrypoint = targets[os_name]
    if entrypoint != expected_entrypoint:
        parser.error("Нужен entrypoint новой S3 сборки: " + expected_entrypoint)
    marker = source / "s3-build.json"
    if not marker.is_file() or marker.is_symlink() or marker.stat().st_size > 65536:
        parser.error("Нет корректной s3-build.json; сначала выполнить S3Builder, старый пакет несовместим")
    try:
        identity = json.loads(marker.read_bytes())
    except (ValueError, OSError):
        parser.error("Не удалось прочитать s3-build.json")
    expected = {"schema": "devgame-build-v1", "profile_id": PROFILE_ID, "profile_revision": PROFILE_REVISION,
                "protocol": "s1-v1", "network_protocol": 204, "product": "DevGameS3", "product_version": "3.0.0",
                "target": target, "role": "client", "entrypoint": entrypoint}
    if not isinstance(identity, dict) or any(identity.get(key) != value for key, value in expected.items()):
        parser.error("s3-build.json не соответствует S3 client/profile/target")
    executable = source / entrypoint
    if not executable.is_file() or executable.is_symlink():
        parser.error("Отсутствует обычный executable S3")
    digest = hashlib.sha256()
    with executable.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    if identity.get("entrypoint_sha256") != digest.hexdigest():
        parser.error("Executable изменился после S3Builder; нужен новый build marker")
    if os_name == "macos":
        plist = source / "DevGameS1.app/Contents/Info.plist"
        try:
            info = plistlib.loads(plist.read_bytes())
        except (ValueError, OSError, plistlib.InvalidFileException):
            parser.error("Некорректный Info.plist S3")
        if info.get("CFBundleExecutable") != "DevGameS3" or info.get("CFBundleShortVersionString") != "3.0.0" or info.get("CFBundleIdentifier") != "com.devgame.s3":
            parser.error("Info.plist принадлежит другой версии игры; нужен DevGameS3 3.0.0")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, required=True, help="Каталог build, включает .app или .exe")
    parser.add_argument("--entrypoint", required=True, help="Относительно source")
    parser.add_argument("--os", choices=["macos", "windows", "linux"], required=True)
    parser.add_argument("--arch", choices=["arm64", "x86_64", "universal2"], required=True)
    parser.add_argument("--release-id", required=True)
    parser.add_argument("--sequence", type=int, required=True)
    parser.add_argument("--root", type=Path, required=True, help="Локальный delivery root вне репозитория")
    parser.add_argument("--private-key", type=Path, required=True, help="Новый dev signing key вне репозитория")
    args = parser.parse_args()
    source, root, private_path = args.source.resolve(), args.root.resolve(), args.private_key.resolve()
    if root.is_relative_to(REPO) or private_path.is_relative_to(REPO) or root.is_relative_to(source) or source.is_relative_to(root):
        parser.error("Release root и приватный ключ должны быть вне репозитория/build; build не должен быть внутри release root")
    if args.sequence < 1:
        parser.error("sequence >=1")
    # До любых изменений release root/ключа подтверждаем происхождение новой сборки.
    verify_s3_build(source, args.entrypoint, args.os, parser)
    root.mkdir(mode=0o700, parents=True, exist_ok=True)
    selected_path = root / "selected.json"
    if selected_path.exists():
        selected = delivery.load(selected_path.read_bytes())
        if args.sequence < selected["sequence"] or args.sequence == selected["sequence"] and args.release_id != selected["release_id"]:
            parser.error("Нельзя откатить sequence или выбрать другой release под прежней sequence")
    private_path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
    if not private_path.exists():
        key = rsa.generate_private_key(public_exponent=65537, key_size=3072)
        with private_path.open("xb") as stream:
            os.chmod(private_path, 0o600)
            stream.write(key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption()))
            stream.flush()
            os.fsync(stream.fileno())
    if private_path.stat().st_mode & 0o077:
        parser.error("Приватный ключ должен иметь mode0600")
    key = serialization.load_pem_private_key(private_path.read_bytes(), password=None)
    key_id = "s1-local-dev-" + hashlib.sha256(key.public_key().public_bytes(serialization.Encoding.DER, serialization.PublicFormat.SubjectPublicKeyInfo)).hexdigest()[:16]
    public = key.public_key().public_bytes(serialization.Encoding.PEM, serialization.PublicFormat.SubjectPublicKeyInfo).decode("ascii")
    inventory = []
    for directory, directories, files in os.walk(source, followlinks=False):
        for name in directories + files:
            path = Path(directory) / name
            if path.is_symlink():
                parser.error("Символические ссылки не поддержаны этим release форматом")
        inventory.extend((Path(directory) / name).relative_to(source).as_posix() for name in files)
    now = int(time.time())
    issued, expires = now, now + 7 * 86400
    previous_manifest = root / args.release_id / "manifest.json"
    if previous_manifest.exists():
        envelope = delivery.load(previous_manifest.read_bytes())
        previous = delivery.load(delivery.unb64(envelope["payload"]))
        issued, expires = previous["issued_at"], previous["expires_at"]
    with tempfile.TemporaryDirectory(prefix=".s1-package-", dir=root) as scratch:
        artifact = Path(scratch) / f"{args.os}-{args.arch}-client.tar"
        variant = delivery.package_variant(source, sorted(inventory), {"os": args.os, "arch": args.arch, "role": "client"}, args.entrypoint, artifact)
        file_digest = hashlib.sha256(delivery.canonical(variant["files"])).hexdigest()
        compatibility = {"protocol": "s1-v1", "profile_id": PROFILE_ID, "profile_revision": PROFILE_REVISION, "profile_sha256": PROFILE_SHA256, "content_sha256": file_digest}
        payload = {"release_id": args.release_id, "sequence": args.sequence, "issued_at": issued, "expires_at": expires, "channel": "TEST_ONLY", "compatibility": compatibility, "provenance": {"source_sha256": file_digest, "deps_sha256": hashlib.sha256((REPO / "apps/unity/DevGame/Packages/packages-lock.json").read_bytes()).hexdigest(), "evidence_sha256": hashlib.sha256(b"S3 local development package; gameplay and T3 not verified").hexdigest()}, "variants": [variant]}
        delivery.publish(payload, {artifact.name: artifact}, root, key_id, key)
    descriptor = {"release_id": args.release_id, "sequence": args.sequence, "payload_sha256": hashlib.sha256(delivery.canonical(payload)).hexdigest(), "compatibility": compatibility}
    trust = {"channel": "TEST_ONLY", "keys": {key_id: public}, "revoked": [], "trust_until": expires, "minimum_sequence": args.sequence}
    # Доверие устанавливается локально этим publisher; сервер не отдаёт его в descriptor.
    write_atomic(root / "dev-trust.json", delivery.canonical(trust))
    write_atomic(root / "selected.json", delivery.canonical(descriptor))
    print(json.dumps({"release_id": args.release_id, "root": str(root), "public_trust": str(root / "dev-trust.json"), "files": len(inventory), "channel": "TEST_ONLY"}))


if __name__ == "__main__":
    main()
