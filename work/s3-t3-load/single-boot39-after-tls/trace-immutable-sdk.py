"""Один boot: записать только виды IPC/этапы HTTP, не меняя SDK и deadlines."""
from pathlib import Path
import hashlib
import importlib.util
import json
import os
import time

ROOT = Path('/Users/vokinsilok/DevGame')
SOURCE = ROOT / 'tools/s3/gameplay-probe.py'
assert hashlib.sha256(SOURCE.read_bytes()).hexdigest() == 'd616f3a89fe146f55283eaadf6d6acba74dde75ba2ae685975ff7735873ec2fd'
spec = importlib.util.spec_from_file_location('root_boot39_immutable_sdk', SOURCE)
native = importlib.util.module_from_spec(spec)
spec.loader.exec_module(native)
started = time.monotonic()
events = []
ALLOWED = {'bootstrap', 'ping', 'pong', 'catalog', 'select', 'admission', 'stop', 'stopped', 'error'}

def note(event):
    assert len(events) < 256
    events.append({'elapsed_seconds': time.monotonic() - started, 'event': event})

class ObservedNative(native.NativeClient):
    async def send(self, **packet):
        kind = packet.get('kind')
        if kind in ALLOWED:
            note('out:' + kind)
        return await super().send(**packet)

    async def http(self, path, body=None):
        safe = path if path in {'login', 'catalog', 'sessions/issue', 'sessions/current', 'logout', 'sessions/stopped'} else 'other'
        note('http-start:' + safe)
        value = await super().http(path, body)
        note('http-end:' + safe)
        return value

    async def read(self):
        original = self.proc.stdout.readline
        async def line():
            raw = await original()
            if raw.startswith(b'{') and len(raw) <= native.LIMIT:
                try:
                    packet = json.loads(raw, object_pairs_hook=native.unique)
                except (ValueError, UnicodeError):
                    packet = None
                if isinstance(packet, dict) and packet.get('nonce') == self.nonce and packet.get('kind') in ALLOWED:
                    note('in:' + packet['kind'])
            return raw
        self.proc.stdout.readline = line
        return await super().read()

native.NativeClient = ObservedNative
result = 1
try:
    result = native.main()
finally:
    assert hashlib.sha256(SOURCE.read_bytes()).hexdigest() == 'd616f3a89fe146f55283eaadf6d6acba74dde75ba2ae685975ff7735873ec2fd'
    target = Path(__file__).parent / 'ipc-kind-events.json'
    fd = os.open(target, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as stream:
        json.dump({'sdk_exit_code': result, 'events': events, 'original_sdk_and_heartbeat12_unchanged': True}, stream, indent=2)
        stream.write('\n')
raise SystemExit(result)
