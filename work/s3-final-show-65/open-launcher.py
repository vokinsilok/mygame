"""Открывает уже собранный локальный лаунчер с проверенной конфигурацией показа S3."""
import json
import os
from pathlib import Path
import urllib.request

ROOT = Path('/Users/vokinsilok/DevGame')
HERE = Path(__file__).resolve().parent
RELEASES = ROOT.parent / 'DevGame-local-s3-qa/releases'
selected = json.loads((RELEASES / 'selected.json').read_text())
if selected['sequence'] != 13 or selected['release_id'] != 's3.0.0-dev-qa-macos-r13':
    raise SystemExit('Выбрана другая версия. Сначала обновите маршрут показа.')
try:
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    with opener.open('http://127.0.0.1:5280/s1/v1/releases/current', timeout=3) as response:
        current = json.load(response)
    if current != selected:
        raise ValueError('другая версия')
except Exception:
    raise SystemExit('Сначала запустите локальный мир по инструкции в МАРШРУТ.md.')
app = ROOT / 'apps/launcher/Builds/S3Current65/DevGameLauncher.app/Contents/MacOS/DevGame.Launcher'
env = {k: v for k, v in os.environ.items() if not k.startswith(('DEVGAME_', 'UNITY_'))}
env.update(DEVGAME_COMMON_URL='http://127.0.0.1:5280',
           DEVGAME_RELEASE_TRUST=str(RELEASES / 'dev-trust.json'),
           DEVGAME_LAUNCHER_DATA_ROOT=str(HERE / 'launcher-data'),
           DOTNET_ROOT='/Users/vokinsilok/.dotnet')
os.execve(app, [str(app)], env)
