"""Открывает подготовленный лаунчер только для локальной копии мира S4."""
import hashlib
import json
import os
from pathlib import Path
import urllib.request

ROOT = Path('/Users/vokinsilok/DevGame')
HERE = Path(__file__).resolve().parent
RELEASES = HERE / 'local-release20'
selected = json.loads((RELEASES / 'selected.json').read_text())
if selected['sequence'] != 20 or selected['release_id'] != 's4.0.0-dev-qa-r20':
    raise SystemExit('Маршрут требует локальную сборку S4 QA20.')
opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
try:
    with opener.open('http://127.0.0.1:5380/s1/v1/releases/current', timeout=3) as response:
        current = json.load(response)
    if current != selected:
        raise ValueError('Выбрана другая версия')
except Exception:
    raise SystemExit('Сначала запустите копию мира через run-s4-world.py.')
proof = json.loads((HERE / 'launcher35/BUNDLE.json').read_text())
bundle = Path(proof['path'])
for name, expected in proof['files'].items():
    if hashlib.sha256((bundle / name).read_bytes()).hexdigest() != expected:
        raise SystemExit('Подготовленный лаунчер изменился: ' + name)
app = bundle / proof['entry']
env = {k: v for k, v in os.environ.items() if not k.startswith(('DEVGAME_', 'UNITY_'))}
env.update(DEVGAME_COMMON_URL='http://127.0.0.1:5380',
           DEVGAME_RELEASE_TRUST=str(RELEASES / 'dev-trust.json'),
           DEVGAME_LAUNCHER_DATA_ROOT=str(HERE / 'launcher-install76/data'),
           DOTNET_ROOT='/Users/vokinsilok/.dotnet')
os.execve(app, [str(app)], env)
