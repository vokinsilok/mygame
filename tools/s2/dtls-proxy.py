#!/usr/bin/env python3
"""TEST_ONLY loopback UDP proxy; сохраняет только счётчики/публичные fingerprints."""
import argparse
from collections import Counter
import hashlib
import json
import os
from pathlib import Path
import selectors
import signal
import socket
import time


class BoundedCounter(Counter):
    def __setitem__(self, key, value):
        if key not in self and len(self) >= 4096:
            key = "metadata_key_limit"
            value = self.get(key, 0) + 1
        super().__setitem__(key, value)


class Observer:
    def __init__(self):
        self.counts = BoundedCounter()
        self.alerts = Counter()
        self.leaves = set()
        self.certificates = {}

    def observe(self, data, direction):
        self.counts[direction + ":datagrams"] += 1
        self.counts[direction + ":bytes"] += len(data)
        offset = 0
        while offset + 13 <= len(data):
            kind = data[offset]
            if data[offset+1:offset+3] != b"\xfe\xfd" or kind not in (20, 21, 22, 23):
                break
            epoch = int.from_bytes(data[offset+3:offset+5], "big")
            length = int.from_bytes(data[offset+11:offset+13], "big")
            end = offset + 13 + length
            if end > len(data):
                break
            body = data[offset+13:end]
            self.counts[f"{direction}:type={kind}:epoch={epoch}"] += 1
            if kind == 21 and epoch == 0 and length == 2:
                alert = (direction, body[0], body[1])
                if alert in self.alerts or len(self.alerts) < 128:
                    self.alerts[alert] += 1
                else:
                    self.counts["alert_metadata_limit"] += 1
            if kind == 22 and epoch == 0:
                self.handshakes(body, direction)
            offset = end
        if offset != len(data):
            self.counts[direction + ":unparsed_datagrams"] += 1

    def handshakes(self, body, direction):
        offset = 0
        while offset + 12 <= len(body):
            kind = body[offset]
            size = int.from_bytes(body[offset+1:offset+4], "big")
            sequence = int.from_bytes(body[offset+4:offset+6], "big")
            start = int.from_bytes(body[offset+6:offset+9], "big")
            length = int.from_bytes(body[offset+9:offset+12], "big")
            end = offset+12+length
            if end > len(body) or start+length > size:
                self.counts[direction + ":malformed_handshake"] += 1
                break
            self.counts[f"{direction}:handshake={kind}"] += 1
            # Только Certificate публичен; прочие handshake body не сохраняются.
            if kind == 11 and 6 <= size <= 16384:
                key = (direction, sequence)
                if key not in self.certificates and len(self.certificates) < 4:
                    self.certificates[key] = (bytearray(size), bytearray(size))
                if key in self.certificates:
                    buffer, seen = self.certificates[key]
                    if len(buffer) == size:
                        fragment = body[offset+12:end]
                        if any(seen[start+i] and buffer[start+i] != value for i, value in enumerate(fragment)):
                            self.counts[direction + ":certificate_fragment_conflict"] += 1
                        else:
                            buffer[start:start+length] = fragment
                            seen[start:start+length] = b"\x01" * length
                            if all(seen):
                                chain_size = int.from_bytes(buffer[:3], "big")
                                leaf_size = int.from_bytes(buffer[3:6], "big")
                                if chain_size == size-3 and 0 < leaf_size <= size-6:
                                    self.leaves.add((direction, hashlib.sha256(buffer[6:6+leaf_size]).hexdigest()))
            offset = end

    def summary(self):
        return {"test_only": True, "counts": dict(sorted(self.counts.items())),
                "plaintext_alerts": [{"direction": d, "level": l, "description": a, "count": n}
                                     for (d, l, a), n in sorted(self.alerts.items())],
                "public_leaf_sha256": [{"direction": d, "sha256": h} for d, h in sorted(self.leaves)]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--seconds", type=float, default=90)
    parser.add_argument("--summary", required=True, type=Path)
    args = parser.parse_args()
    if not 0 < args.seconds <= 120:
        parser.error("--seconds должен быть >0 и <=120")
    observer = Observer()
    stopped = False
    def stop(_signal, _frame):
        nonlocal stopped
        stopped = True
    signal.signal(signal.SIGINT, stop)
    signal.signal(signal.SIGTERM, stop)
    client = None
    backend_address = ("127.0.0.1", 7778)
    started = time.monotonic()
    status = "duration_complete"
    try:
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as front, socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as back, selectors.DefaultSelector() as selector:
            front.bind(("127.0.0.1", 7777))
            back.bind(("127.0.0.1", 0))
            front.setblocking(False)
            back.setblocking(False)
            selector.register(front, selectors.EVENT_READ, "client_to_server")
            selector.register(back, selectors.EVENT_READ, "server_to_client")
            while not stopped and time.monotonic()-started < args.seconds:
                for key, _ in selector.select(timeout=min(0.25, max(0, args.seconds-(time.monotonic()-started)))):
                    packet, address = key.fileobj.recvfrom(65535)
                    if key.data == "client_to_server":
                        if address[0] != "127.0.0.1" or (client is not None and address != client):
                            observer.counts["dropped_other_client"] += 1
                            continue
                        if client is None:
                            client = address
                        observer.observe(packet, key.data)
                        back.sendto(packet, backend_address)
                    else:
                        if address != backend_address or client is None:
                            observer.counts["dropped_other_backend"] += 1
                            continue
                        observer.observe(packet, key.data)
                        front.sendto(packet, client)
        if stopped:
            status = "signal_stop"
    except OSError:
        status = "socket_error"
    finally:
        result = observer.summary()
        result.update({"status": status, "elapsed_seconds": round(time.monotonic()-started, 3)})
        # Ни адресов клиента, ни payload, ни PEM; только bounded metadata.
        args.summary.parent.mkdir(parents=True, exist_ok=True)
        fd = os.open(args.summary, os.O_WRONLY | os.O_CREAT | os.O_TRUNC | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, "w") as output:
            json.dump(result, output, indent=2)
            output.write("\n")
        os.chmod(args.summary, 0o600)
    return 1 if status == "socket_error" else 0


if __name__ == "__main__":
    raise SystemExit(main())
