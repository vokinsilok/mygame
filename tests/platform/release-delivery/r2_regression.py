"""Изолированный RED/GREEN на реальных Windows files и малом extension tar."""

from __future__ import annotations

import argparse
import hashlib
import importlib.util
import json
import resource
import tarfile
import tempfile
import time
import tracemalloc
from pathlib import Path


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--module", required=True)
    parser.add_argument("--case", choices=("paths", "extension"), required=True)
    parser.add_argument("--type", default="x")
    args = parser.parse_args()
    spec = importlib.util.spec_from_file_location("delivery_probe", args.module)
    assert spec and spec.loader
    d = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(d)
    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder)
        if args.case == "paths":
            (root / "game.exe").write_bytes(b"actual executable fixture")
            result = []
            for index, char in enumerate('?*"<>|'):
                name = f"data{char}.json"
                (root / name).write_bytes(b"actual Windows data fixture")
                try:
                    d.package_variant(
                        root,
                        ["game.exe", name],
                        {"os": "windows", "arch": "x86_64", "role": "client"},
                        "game.exe",
                        root / f"negative{index}.tar",
                    )
                    status = "ACCEPTED"
                except d.ReleaseError as exc:
                    status = str(exc)
                result.append({"character": char, "status": status})
            for name in ("data-a.json", "data_b.json", "data (1).json"):
                (root / name).write_bytes(b"positive file")
                d.package_variant(
                    root,
                    ["game.exe", name],
                    {"os": "windows", "arch": "x86_64", "role": "client"},
                    "game.exe",
                    root / (name + ".tar"),
                )
            print(
                json.dumps(
                    {"case": "paths", "results": result, "positive_neighbors": 3}
                )
            )
            return
        body_size = 8 * 1024 * 1024
        path = root / "extension.tar"
        header = tarfile.TarInfo("extension")
        header.type = args.type.encode("ascii")
        header.size = body_size
        with path.open("wb") as stream:
            stream.write(header.tobuf(format=tarfile.USTAR_FORMAT))
            stream.seek(body_size, 1)
            stream.write(bytes(10240))
        size, digest = d.digest_file(path, time.monotonic() + 10)
        variant = {
            "target": {"os": "windows", "arch": "x86_64", "role": "client"},
            "entrypoint": "game.exe",
            "artifact": {
                "name": "windows-x86_64-client.tar",
                "size": size,
                "sha256": digest,
            },
            "files": [
                {
                    "path": "game.exe",
                    "size": body_size,
                    "sha256": hashlib.sha256(b"unused").hexdigest(),
                    "mode": 420,
                }
            ],
        }
        reads = []
        original = tarfile.bltn_open

        class Observed:
            def __init__(self, stream):
                self.stream = stream

            def read(self, size=-1):
                if size > 16 * 1024 * 1024:
                    raise RuntimeError("PROBE_READ_SAFETY_CAP")
                value = self.stream.read(size)
                reads.append({"requested": size, "returned": len(value)})
                return value

            def __getattr__(self, name):
                return getattr(self.stream, name)

        def observed_open(*a, **kw):
            return Observed(original(*a, **kw))

        tarfile.bltn_open = observed_open
        rss_before = resource.getrusage(resource.RUSAGE_SELF).ru_maxrss
        tracemalloc.start()
        try:
            d.verify_artifact(path, variant)
            status = "ACCEPTED"
        except (d.ReleaseError, tarfile.TarError, UnicodeError, RuntimeError) as exc:
            status = type(exc).__name__ + ":" + str(exc)
        _, peak = tracemalloc.get_traced_memory()
        tracemalloc.stop()
        print(
            json.dumps(
                {
                    "case": "extension",
                    "type": args.type,
                    "body_bytes": body_size,
                    "artifact_bytes": size,
                    "status": status,
                    "tarfile_reads": reads,
                    "max_parser_read": max((r["requested"] for r in reads), default=0),
                    "tracemalloc_peak_bytes": peak,
                    "rss_before": rss_before,
                    "rss_after": resource.getrusage(resource.RUSAGE_SELF).ru_maxrss,
                    "rss_units": "bytes_on_macOS",
                }
            )
        )


if __name__ == "__main__":
    main()
