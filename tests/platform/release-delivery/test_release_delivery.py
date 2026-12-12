"""Реальные RSA-PSS подписи, file bytes, неизменность и отказные сценарии."""

from __future__ import annotations

import copy
import hashlib
import importlib.util
import io
import subprocess
import sys
import tarfile
import tempfile
import time
import unittest
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import jsonschema
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import rsa

ROOT = Path(__file__).resolve().parents[3]
SPEC = importlib.util.spec_from_file_location(
    "delivery", ROOT / "tools/release-delivery/release_delivery.py"
)
d = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(d)


class DeliveryTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.private = rsa.generate_private_key(public_exponent=65537, key_size=3072)
        cls.other = rsa.generate_private_key(public_exponent=65537, key_size=3072)

    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.source = self.root / "source"
        self.source.mkdir()
        (self.source / "game").write_bytes(b"actual file bytes")
        (self.source / "game").chmod(0o755)
        self.target = {"os": "macos", "arch": "universal2", "role": "client"}
        self.variant = d.package_variant(
            self.source, ["game"], self.target, "game", self.root / "input.tar"
        )
        self.payload = {
            "release_id": "test-rsa-r1",
            "sequence": 5,
            "issued_at": 1000,
            "expires_at": 2000,
            "channel": "TEST_ONLY",
            "compatibility": {
                "protocol": "v1",
                "profile_id": "fixture",
                "profile_revision": "r1",
                "profile_sha256": "a" * 64,
                "content_sha256": "b" * 64,
            },
            "provenance": {
                "source_sha256": "c" * 64,
                "deps_sha256": "d" * 64,
                "evidence_sha256": "e" * 64,
            },
            "variants": [self.variant],
        }
        self.trust = {"test-release": self.public(self.private)}
        self.expected = {
            "release_id": self.payload["release_id"],
            "compatibility": self.payload["compatibility"],
            "variant_target": self.target,
        }
        self.artifacts = {self.variant["artifact"]["name"]: self.root / "input.tar"}
        self.release = d.publish(
            self.payload,
            self.artifacts,
            self.root / "out",
            "test-release",
            self.private,
        )
        self.data = (self.release / "manifest.json").read_bytes()

    def public(self, key):
        return key.public_key().public_bytes(
            serialization.Encoding.PEM, serialization.PublicFormat.SubjectPublicKeyInfo
        )

    def verify(self, data=None, **overrides):
        args = {"now": 1500, "minimum_sequence": 5, "expected": self.expected}
        args.update(overrides)
        return d.verify_manifest(data or self.data, self.trust, **args)

    def test_roundtrip_common_digest_universal_modes(self):
        payload = self.verify()
        for arch in ("x86_64", "arm64", "universal2"):
            variant = d.select_variant(payload, dict(self.target, arch=arch))
            self.assertEqual(variant["target"]["arch"], "universal2")
            d.verify_artifact(self.release / variant["artifact"]["name"], variant)
        with tarfile.open(self.root / "input.tar") as archive:
            self.assertEqual(archive.next().mode, 0o755)
        duplicate = d.package_variant(
            self.source, ["game"], self.target, "game", self.root / "duplicate.tar"
        )
        self.assertEqual(duplicate, self.variant)
        self.assertEqual(
            hashlib.sha256(d.canonical(payload)).hexdigest(),
            hashlib.sha256(d.unb64(d.load(self.data)["payload"])).hexdigest(),
        )

    def test_package_existing_never_removes_original(self):
        path = self.root / "input.tar"
        original = path.read_bytes()
        with self.assertRaisesRegex(d.ReleaseError, "IMMUTABLE_ARTIFACT_EXISTS"):
            d.package_variant(self.source, ["game"], self.target, "game", path)
        self.assertEqual(original, path.read_bytes())

    def test_pss_random_repeat_returns_exact_existing(self):
        self.assertNotEqual(
            d.sign(self.payload, "test-release", self.private), self.data
        )
        repeated = d.publish(
            self.payload,
            self.artifacts,
            self.root / "out",
            "test-release",
            self.private,
        )
        self.assertEqual(self.data, (repeated / "manifest.json").read_bytes())
        payload = dict(self.payload, sequence=6)
        with self.assertRaisesRegex(d.ReleaseError, "IMMUTABLE_RELEASE_CONFLICT"):
            d.publish(
                payload, self.artifacts, self.root / "out", "test-release", self.private
            )

    def test_tamper_manifest_wrong_unknown_revoked_key(self):
        env = d.load(self.data)
        altered = dict(self.payload, sequence=6)
        env["payload"] = d.b64(d.canonical(altered))
        with self.assertRaisesRegex(d.ReleaseError, "INVALID_SIGNATURE"):
            self.verify(d.canonical(env))
        with self.assertRaisesRegex(d.ReleaseError, "UNTRUSTED_KEY"):
            self.verify(revoked=frozenset({"test-release"}))
        self.trust["test-release"] = self.public(self.other)
        with self.assertRaisesRegex(d.ReleaseError, "INVALID_SIGNATURE"):
            self.verify()
        self.trust.clear()
        with self.assertRaisesRegex(d.ReleaseError, "UNTRUSTED_KEY"):
            self.verify()

    def test_expiry_replay_target_profile(self):
        for args in (
            {"now": 2000},
            {"now": 999},
            {"minimum_sequence": 6},
            {
                "expected": dict(
                    self.expected, variant_target=dict(self.target, os="windows")
                )
            },
            {"expected": dict(self.expected, compatibility={})},
        ):
            with self.subTest(args=args), self.assertRaises(d.ReleaseError):
                self.verify(**args)

    def test_tamper_artifact_and_filehash(self):
        path = self.root / "input.tar"
        data = bytearray(path.read_bytes())
        data[512] ^= 1
        path.write_bytes(data)
        with self.assertRaisesRegex(d.ReleaseError, "ARTIFACT_DIGEST"):
            d.verify_artifact(path, self.variant)
        variant = copy.deepcopy(self.variant)
        variant["artifact"]["sha256"] = hashlib.sha256(data).hexdigest()
        with self.assertRaisesRegex(d.ReleaseError, "FILE_DIGEST"):
            d.verify_artifact(path, variant)

    def test_signed_hidden_tail_and_tar_extra(self):
        path = self.root / "input.tar"
        data = bytearray(path.read_bytes())
        data[-1] = 1
        path.write_bytes(data)
        variant = copy.deepcopy(self.variant)
        variant["artifact"]["sha256"] = hashlib.sha256(data).hexdigest()
        with self.assertRaisesRegex(d.ReleaseError, "TAR_TRAILER"):
            d.verify_artifact(path, variant)
        path = self.root / "extra.tar"
        with tarfile.open(path, "w", format=tarfile.USTAR_FORMAT) as archive:
            for name in ("game", "extra"):
                member = tarfile.TarInfo(name)
                member.size, member.mode = 1, 0o755
                archive.addfile(member, io.BytesIO(b"x"))
        variant["artifact"]["size"], variant["artifact"]["sha256"] = d.digest_file(
            path, time.monotonic() + 10
        )
        variant["files"][0]["size"] = 1
        variant["files"][0]["sha256"] = hashlib.sha256(b"x").hexdigest()
        with self.assertRaisesRegex(d.ReleaseError, "TAR_EXTRA|TAR_TRAILER"):
            d.verify_artifact(path, variant)

    def test_path_symlink_hardlink_secret(self):
        for path in (
            "../game",
            "/game",
            "a/../game",
            "a\\b",
            "CON.txt",
            "x.",
            "a//b",
            "a:stream",
            "é",
        ):
            with self.subTest(path=path), self.assertRaises(d.ReleaseError):
                d.path_check(path)
        for path in ("pki/ca.key", "data/DevGame.Server.Runtime.dll", "x.pem"):
            with self.assertRaises(d.ReleaseError):
                d.client_check(path)
        (self.source / "link").symlink_to(self.source / "game")
        with self.assertRaisesRegex(d.ReleaseError, "SYMLINK"):
            d.package_variant(
                self.source, ["link"], self.target, "link", self.root / "bad.tar"
            )
        (self.source / "hard").hardlink_to(self.source / "game")
        with self.assertRaisesRegex(d.ReleaseError, "NONREGULAR_FILE"):
            d.package_variant(
                self.source, ["game"], self.target, "game", self.root / "bad.tar"
            )

    def test_concurrency_same_id_different_payload(self):
        def attempt(sequence):
            try:
                return d.publish(
                    dict(self.payload, sequence=sequence),
                    self.artifacts,
                    self.root / "race",
                    "test-release",
                    self.private,
                )
            except d.ReleaseError as exc:
                return str(exc)

        with ThreadPoolExecutor(max_workers=2) as pool:
            results = list(pool.map(attempt, (5, 6)))
        self.assertEqual(sum(isinstance(v, Path) for v in results), 1)
        folder = self.root / "race/test-rsa-r1"
        payload = self.verify((folder / "manifest.json").read_bytes())
        d.verify_artifact(
            folder / self.variant["artifact"]["name"], payload["variants"][0]
        )
        self.assertEqual(list((self.root / "race").glob(".staging-*")), [])

    def test_interrupted_packaging_no_partial_release(self):
        name = "x" * 110
        (self.source / name).write_bytes(b"x")
        with self.assertRaises(ValueError):
            d.package_variant(
                self.source,
                ["game", name],
                self.target,
                "game",
                self.root / "broken.tar",
            )
        self.assertFalse((self.root / "broken.tar").exists())
        path = self.root / "input.tar"
        path.write_bytes(b"broken")
        with self.assertRaises(d.ReleaseError):
            d.publish(
                self.payload,
                self.artifacts,
                self.root / "broken",
                "test-release",
                self.private,
            )
        self.assertEqual(list((self.root / "broken").iterdir()), [])

    def test_limits_conflicts_malformed(self):
        for field, value in (("sequence", True), ("expires_at", 1000 + 8 * 86400)):
            with self.assertRaises(d.ReleaseError):
                d.sign(
                    dict(self.payload, **{field: value}), "test-release", self.private
                )
        for raw in (b'{"x":1,"x":2}', b'{"x":1.5}', b"NaN", b"{}"):
            with self.assertRaises(d.ReleaseError):
                self.verify(raw)
        for arch in ("arm64", "universal2"):
            variant = copy.deepcopy(self.variant)
            variant["target"]["arch"] = arch
            variant["artifact"]["name"] = d.artifact_name(variant["target"])
            with self.assertRaises(d.ReleaseError):
                d.sign(
                    dict(self.payload, variants=[self.variant, variant]),
                    "test-release",
                    self.private,
                )
        variant = copy.deepcopy(self.variant)
        variant["files"].append(dict(variant["files"][0], path="GAME"))
        with self.assertRaises(d.ReleaseError):
            d.validate_variant(variant)
        with self.assertRaisesRegex(d.ReleaseError, "DEADLINE"):
            d.verify_artifact(
                self.root / "input.tar", self.variant, time.monotonic() - 1
            )

    def test_noncanonical_signed_json_and_base64_rejected(self):
        env = d.load(self.data)
        raw = b" " + d.canonical(self.payload)
        env["payload"] = d.b64(raw)
        env["signature"] = d.b64(
            self.private.sign(
                d.signed_bytes("test-release", raw), d.pss(), hashes.SHA256()
            )
        )
        with self.assertRaisesRegex(d.ReleaseError, "NONCANONICAL_PAYLOAD"):
            self.verify(d.canonical(env))
        env = d.load(self.data)
        env["signature"] += "="
        with self.assertRaises(d.ReleaseError):
            self.verify(d.canonical(env))
        for raw in (b'{"x":NaN}', b'{"x":Infinity}', b'{"x":-Infinity}'):
            with self.assertRaisesRegex(d.ReleaseError, "JSON_NUMBER_FORBIDDEN"):
                d.load(raw)

    def test_windows_actual_files_and_bounded_extensions(self):
        import json

        helper = ROOT / "tests/platform/release-delivery/r2_regression.py"
        module = ROOT / "tools/release-delivery/release_delivery.py"

        def probe(*args):
            result = subprocess.run(
                [sys.executable, str(helper), "--module", str(module), *args],
                capture_output=True,
                text=True,
                check=True,
                timeout=15,
            )
            return json.loads(result.stdout)

        paths = probe("--case", "paths")
        self.assertTrue(
            all(row["status"] == "INVALID_PATH" for row in paths["results"])
        )
        self.assertEqual(paths["positive_neighbors"], 3)
        for extension in ("x", "g", "L", "K"):
            result = probe("--case", "extension", "--type", extension)
            self.assertEqual(result["status"], "ReleaseError:TAR_TYPE")
            self.assertEqual(result["tarfile_reads"], [])
            self.assertLess(result["tracemalloc_peak_bytes"], 32 * 1024 * 1024)

    def test_windows_paths_rejected_at_sign_publish_and_verify(self):
        for char in '?*"<>|':
            payload = copy.deepcopy(self.payload)
            variant = payload["variants"][0]
            variant["target"] = {"os": "windows", "arch": "x86_64", "role": "client"}
            variant["artifact"]["name"] = "windows-x86_64-client.tar"
            variant["entrypoint"] = "game.exe"
            variant["files"] = [
                dict(variant["files"][0], path="game.exe"),
                dict(variant["files"][0], path=f"z{char}.json"),
            ]
            with self.assertRaisesRegex(d.ReleaseError, "INVALID_PATH"):
                d.sign(payload, "test-release", self.private)
            with self.assertRaisesRegex(d.ReleaseError, "INVALID_PATH"):
                d.publish(
                    payload, {}, self.root / "bad-publish", "test-release", self.private
                )
            raw = d.canonical(payload)
            envelope = {
                "format": d.FORMAT,
                "key_id": "test-release",
                "payload": d.b64(raw),
                "signature": d.b64(
                    self.private.sign(
                        d.signed_bytes("test-release", raw), d.pss(), hashes.SHA256()
                    )
                ),
            }
            expected = dict(self.expected, variant_target=variant["target"])
            with self.assertRaisesRegex(d.ReleaseError, "INVALID_PATH"):
                self.verify(d.canonical(envelope), expected=expected)

    def test_real_ustar_residue_boundaries(self):
        import json

        result = subprocess.run(
            [
                sys.executable,
                str(ROOT / "tests/platform/release-delivery/r3_boundary.py"),
                "--module",
                str(ROOT / "tools/release-delivery/release_delivery.py"),
            ],
            capture_output=True,
            text=True,
            check=True,
            timeout=20,
        )
        observed = json.loads(result.stdout)
        self.assertEqual(len(observed["positive"]), 27)
        self.assertTrue(
            all(row["status"] == "VERIFIED" for row in observed["positive"])
        )
        boundary = next(row for row in observed["positive"] if row["size"] == 9216)
        self.assertEqual(boundary["trailer_bytes"], 10752)
        self.assertEqual(len(observed["negative"]), 7)
        self.assertTrue(
            all(
                row["status"] in {"TAR_SIZE", "TAR_TRAILER"}
                for row in observed["negative"]
            )
        )

    def test_schema_matches_bytes(self):
        for name, value in (
            ("envelope", d.load(self.data)),
            ("payload", self.verify()),
        ):
            schema = d.read_json(
                ROOT
                / "contracts/platform/release-delivery/v1"
                / (name + ".schema.json")
            )
            jsonschema.Draft202012Validator.check_schema(schema)
            jsonschema.validate(value, schema)


if __name__ == "__main__":
    unittest.main()
