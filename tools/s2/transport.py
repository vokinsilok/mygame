#!/usr/bin/env python3
"""Локальный TEST_ONLY CA мира S2; выводит только публичные метаданные."""
import argparse
import datetime as dt
import json
import os
from pathlib import Path

from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import padding, rsa
from cryptography.x509.oid import ExtendedKeyUsageOID, NameOID

NAME = "devgame-world-s2.local"
FILES = ("ca-key.pem", "ca-cert.pem", "server-key.pem", "server-cert.pem")
UTC = dt.timezone.utc


def require(condition, message):
    if not condition:
        raise ValueError(message)


def write_file(path, data, mode):
    # Не следовать симлинкам и не оставлять частично записанный PEM.
    temporary = path.with_name(path.name + ".new")
    fd = os.open(temporary, os.O_WRONLY | os.O_CREAT | os.O_EXCL, mode)
    try:
        with os.fdopen(fd, "wb") as output:
            output.write(data)
            output.flush()
            os.fsync(output.fileno())
        os.replace(temporary, path)
        os.chmod(path, mode)
    finally:
        if temporary.exists():
            temporary.unlink()


def key_bytes(key):
    return key.private_bytes(serialization.Encoding.PEM,
                             serialization.PrivateFormat.PKCS8,
                             serialization.NoEncryption())


def public_bytes(key):
    return key.public_key().public_bytes(serialization.Encoding.DER,
                                        serialization.PublicFormat.SubjectPublicKeyInfo)


def validate(directory, now):
    keys = [serialization.load_pem_private_key((directory / f).read_bytes(), None)
            for f in (FILES[0], FILES[2])]
    ca, leaf = [x509.load_pem_x509_certificate((directory / f).read_bytes())
                for f in (FILES[1], FILES[3])]
    for key, cert, bits in zip(keys, (ca, leaf), (3072, 2048)):
        require(isinstance(key, rsa.RSAPrivateKey) and key.key_size >= bits,
                "Неверный тип или размер ключа")
        require(public_bytes(key) == cert.public_key().public_bytes(
            serialization.Encoding.DER, serialization.PublicFormat.SubjectPublicKeyInfo),
            "Сертификат не соответствует ключу")
        require(cert.not_valid_before_utc <= now < cert.not_valid_after_utc,
                "Сертификат ещё не действует или истёк; требуется явная ротация")
        require(isinstance(cert.signature_hash_algorithm, hashes.SHA256), "Ожидается SHA256")
    require(ca.subject == ca.issuer and leaf.issuer == ca.subject, "Неверный issuer")
    for cert in (ca, leaf):
        ca.public_key().verify(cert.signature, cert.tbs_certificate_bytes,
                               padding.PKCS1v15(), cert.signature_hash_algorithm)
    require(ca.extensions.get_extension_for_class(x509.BasicConstraints).value.ca,
            "Trust anchor не CA")
    require(not leaf.extensions.get_extension_for_class(x509.BasicConstraints).value.ca,
            "Серверный сертификат не должен быть CA")
    require(ca.extensions.get_extension_for_class(x509.KeyUsage).value.key_cert_sign,
            "CA не разрешено подписывать сертификаты")
    require(leaf.extensions.get_extension_for_class(x509.KeyUsage).value.digital_signature,
            "Нет digitalSignature")
    require(leaf.subject.get_attributes_for_oid(NameOID.COMMON_NAME)[0].value == NAME,
            "Неверный CN")
    require(leaf.extensions.get_extension_for_class(x509.SubjectAlternativeName).value
            .get_values_for_type(x509.DNSName) == [NAME], "Неверный SAN")
    require(ExtendedKeyUsageOID.SERVER_AUTH in leaf.extensions.get_extension_for_class(
        x509.ExtendedKeyUsage).value, "Нет serverAuth")
    require(leaf.not_valid_after_utc <= ca.not_valid_after_utc, "Leaf переживает CA")
    return ca, leaf


def generate(directory, now):
    ca_key = rsa.generate_private_key(public_exponent=65537, key_size=3072)
    server_key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
    ca_name = x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, "DevGame S2 TEST ONLY CA")])
    server_name = x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, NAME)])
    def builder(subject, issuer, key, days):
        return (x509.CertificateBuilder().subject_name(subject).issuer_name(issuer)
                .public_key(key.public_key()).serial_number(x509.random_serial_number())
                .not_valid_before(now - dt.timedelta(minutes=5))
                .not_valid_after(now + dt.timedelta(days=days)))
    ca = (builder(ca_name, ca_name, ca_key, 30)
          .add_extension(x509.BasicConstraints(ca=True, path_length=0), critical=True)
          .add_extension(x509.KeyUsage(False, False, False, False, False, True, True,
                                       False, False), critical=True)
          .add_extension(x509.SubjectKeyIdentifier.from_public_key(ca_key.public_key()), False)
          .sign(ca_key, hashes.SHA256()))
    leaf = (builder(server_name, ca_name, server_key, 7)
            .add_extension(x509.BasicConstraints(ca=False, path_length=None), True)
            .add_extension(x509.SubjectAlternativeName([x509.DNSName(NAME)]), False)
            .add_extension(x509.KeyUsage(True, False, True, False, False, False, False,
                                         False, False), True)
            .add_extension(x509.ExtendedKeyUsage([ExtendedKeyUsageOID.SERVER_AUTH]), False)
            .add_extension(x509.AuthorityKeyIdentifier.from_issuer_public_key(ca_key.public_key()), False)
            .sign(ca_key, hashes.SHA256()))
    for filename, data in zip(FILES, (key_bytes(ca_key), ca.public_bytes(serialization.Encoding.PEM),
                                    key_bytes(server_key), leaf.public_bytes(serialization.Encoding.PEM))):
        write_file(directory / filename, data, 0o600)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--private-dir", required=True, type=Path)
    parser.add_argument("--public-out", required=True, type=Path)
    parser.add_argument("--rotate", action="store_true", help="Явно заменить CA и серверный ключ")
    args = parser.parse_args()
    repo = Path(__file__).resolve().parents[2]
    private = args.private_dir.expanduser().absolute()
    public = args.public_out.expanduser().absolute()
    require(not private.is_symlink(), "Приватный каталог не должен быть симлинком")
    require(not private.resolve().is_relative_to(repo), "Приватный каталог должен быть вне проекта")
    require(not public.resolve().is_relative_to(private.resolve()), "Публичный файл должен быть вне приватного каталога")
    private.mkdir(parents=True, exist_ok=True, mode=0o700)
    os.chmod(private, 0o700)
    for filename in FILES:
        path = private / filename
        require(not path.is_symlink(), "Приватные файлы не должны быть симлинками")
        if path.exists():
            require(path.is_file(), "Ожидается обычный PEM файл")
            require(path.stat().st_mode & 0o077 == 0, "Приватный PEM имеет открытые права")
    existing = [(private / f).exists() for f in FILES]
    now = dt.datetime.now(UTC)
    if any(existing) and not args.rotate:
        require(all(existing), "Неполный комплект; автоматическая замена запрещена")
    else:
        generate(private, now)
    ca, leaf = validate(private, now)
    public.parent.mkdir(parents=True, exist_ok=True)
    require(not public.is_symlink(), "Публичный файл не должен быть симлинком")
    write_file(public, ca.public_bytes(serialization.Encoding.PEM), 0o644)
    print(json.dumps({"test_only": True, "server_name": NAME,
                      "ca_expires_utc": ca.not_valid_after_utc.isoformat(),
                      "server_expires_utc": leaf.not_valid_after_utc.isoformat(),
                      "ca_sha256": ca.fingerprint(hashes.SHA256()).hex(),
                      "server_sha256": leaf.fingerprint(hashes.SHA256()).hex()}, indent=2))


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        # Ошибки библиотек не должны случайно вывести содержимое ключа.
        raise SystemExit("Подготовка транспорта отклонена: " + type(error).__name__)
