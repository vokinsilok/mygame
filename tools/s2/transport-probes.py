#!/usr/bin/env python3
"""Создать только приватные TEST_ONLY negative DTLS fixtures S2."""
import argparse
import datetime as dt
import importlib.util
import json
import os
from pathlib import Path
from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import rsa, padding
from cryptography.x509.oid import NameOID, ExtendedKeyUsageOID

spec = importlib.util.spec_from_file_location("s2_transport", Path(__file__).with_name("transport.py"))
support = importlib.util.module_from_spec(spec)
spec.loader.exec_module(support)
IDS = ("unknown-ca", "wrong-san", "expired-leaf")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--trusted-dir", type=Path, default=Path("/Users/vokinsilok/DevGame-local-s2/transport"))
    parser.add_argument("--output-dir", type=Path, default=Path(__file__).resolve().parents[2] / "work/s1-local/s2-transport-probes")
    args = parser.parse_args()
    now = dt.datetime.now(dt.timezone.utc)
    trusted = args.trusted_dir.resolve()
    output = args.output_dir.absolute()
    allowed = Path(__file__).resolve().parents[2] / "work/s1-local/s2-transport-probes"
    support.require(output.resolve() == allowed.resolve() and not output.is_symlink(), "Разрешён только выделенный private work каталог")
    ca, _ = support.validate(trusted, now)
    ca_key = serialization.load_pem_private_key((trusted / "ca-key.pem").read_bytes(), None)
    output.mkdir(parents=True, exist_ok=True, mode=0o700)
    os.chmod(output, 0o700)
    metadata = []
    for fixture in IDS:
        directory = output / fixture
        support.require(not directory.is_symlink(), "Симлинки запрещены")
        directory.mkdir(exist_ok=True, mode=0o700)
        os.chmod(directory, 0o700)
        paths = [directory / name for name in ("server-cert.pem", "server-key.pem")]
        for path in paths:
            support.require(not path.is_symlink(), "Симлинки запрещены")
        existing = [p.exists() for p in paths]
        support.require(not any(existing) or all(existing), "Неполный fixture; автоматическая замена запрещена")
        issuer_cert, issuer_key = ca, ca_key
        if fixture == "unknown-ca":
            # Отдельный issuer key существует только в памяти и контейнеру не нужен.
            if all(existing):
                issuer_cert = x509.load_pem_x509_certificate((directory / "fixture-ca.pem").read_bytes())
            else:
                issuer_key = rsa.generate_private_key(public_exponent=65537, key_size=3072)
                subject = x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, "DevGame S2 TEST ONLY UNKNOWN CA")])
                issuer_cert = (x509.CertificateBuilder().subject_name(subject).issuer_name(subject)
                    .public_key(issuer_key.public_key()).serial_number(x509.random_serial_number())
                    .not_valid_before(now-dt.timedelta(minutes=5)).not_valid_after(now+dt.timedelta(days=7))
                    .add_extension(x509.BasicConstraints(True, 0), True)
                    .add_extension(x509.KeyUsage(False, False, False, False, False, True, True, False, False), True)
                    .sign(issuer_key, hashes.SHA256()))
                support.write_file(directory / "fixture-ca.pem", issuer_cert.public_bytes(serialization.Encoding.PEM), 0o600)
        name = "wrong-world-s2.local" if fixture == "wrong-san" else support.NAME
        if not any(existing):
            key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
            before = now-dt.timedelta(days=2) if fixture == "expired-leaf" else now-dt.timedelta(minutes=5)
            after = now-dt.timedelta(days=1) if fixture == "expired-leaf" else min(now+dt.timedelta(days=2), issuer_cert.not_valid_after_utc)
            cert = (x509.CertificateBuilder().subject_name(x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, name)]))
                .issuer_name(issuer_cert.subject).public_key(key.public_key()).serial_number(x509.random_serial_number())
                .not_valid_before(before).not_valid_after(after)
                .add_extension(x509.BasicConstraints(False, None), True)
                .add_extension(x509.SubjectAlternativeName([x509.DNSName(name)]), False)
                .add_extension(x509.KeyUsage(True, False, True, False, False, False, False, False, False), True)
                .add_extension(x509.ExtendedKeyUsage([ExtendedKeyUsageOID.SERVER_AUTH]), False)
                .sign(issuer_key, hashes.SHA256()))
            support.write_file(paths[0], cert.public_bytes(serialization.Encoding.PEM), 0o600)
            support.write_file(paths[1], support.key_bytes(key), 0o600)
        cert = x509.load_pem_x509_certificate(paths[0].read_bytes())
        key = serialization.load_pem_private_key(paths[1].read_bytes(), None)
        support.require(support.public_bytes(key) == cert.public_key().public_bytes(serialization.Encoding.DER, serialization.PublicFormat.SubjectPublicKeyInfo), "Fixture key mismatch")
        issuer_cert.public_key().verify(cert.signature, cert.tbs_certificate_bytes, padding.PKCS1v15(), cert.signature_hash_algorithm)
        support.require(cert.issuer == issuer_cert.subject, "Fixture issuer mismatch")
        support.require(cert.subject.get_attributes_for_oid(NameOID.COMMON_NAME)[0].value == name, "Fixture CN mismatch")
        support.require(cert.extensions.get_extension_for_class(x509.SubjectAlternativeName).value.get_values_for_type(x509.DNSName) == [name], "Fixture SAN mismatch")
        support.require((cert.not_valid_after_utc < now) if fixture == "expired-leaf" else (cert.not_valid_before_utc <= now < cert.not_valid_after_utc), "Fixture time condition mismatch")
        support.require((issuer_cert.fingerprint(hashes.SHA256()) != ca.fingerprint(hashes.SHA256())) if fixture == "unknown-ca" else (issuer_cert == ca), "Fixture trust condition mismatch")
        for path in directory.iterdir():
            support.require(path.is_file() and not path.is_symlink(), "Неожиданный fixture файл")
            os.chmod(path, 0o600)
        metadata.append({"fixture_id": fixture, "test_only": True, "certificate_sha256": cert.fingerprint(hashes.SHA256()).hex(), "expires_utc": cert.not_valid_after_utc.isoformat()})
    print(json.dumps(metadata, indent=2))


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        raise SystemExit("TEST_ONLY fixtures отклонены: " + type(error).__name__)
