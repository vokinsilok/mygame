#!/usr/bin/env python3
"""Целевая компиляция approved GUI и проверка совместимости staged API, без запуска Unity."""
import argparse
import hashlib
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[4]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--unity', type=Path, required=True)
parser.add_argument('--script-assemblies', type=Path, required=True)
args = parser.parse_args()
import json
baseline=json.loads((Path(__file__).parent/'active-baseline.json').read_text())
for name, expected in baseline.items():
    if not (ROOT/name).is_file() or hashlib.sha256((ROOT/name).read_bytes()).hexdigest()!=expected:
        raise SystemExit('Активный пакет изменён после исходного checkpoint: '+name)
scripting = args.unity.resolve() / 'Contents/Resources/Scripting'
api = scripting / 'UnityReferenceAssemblies/unity-4.8-api'
refs = [api / 'mscorlib.dll', api / 'System.dll', api / 'Facades/netstandard.dll']
refs += [scripting / 'Managed/UnityEngine' / f'UnityEngine.{name}Module.dll' for name in
         ['Core', 'UI', 'TextRendering', 'IMGUI', 'InputLegacy', 'Animation', 'TextCoreFontEngine', 'TextCoreTextEngine']]
refs += [args.script_assemblies.resolve() / name for name in ['UnityEngine.UI.dll', 'Unity.TextMeshPro.dll']]
mono = scripting / 'MonoBleedingEdge/bin/mono'
csc = scripting / 'MonoBleedingEdge/lib/mono/4.5/csc.exe'
for source in refs + [mono, csc]:
    if not source.is_file():
        raise SystemExit('Нет требуемой ссылки: ' + str(source))
sources = sorted((Path(__file__).parent/'Runtime').glob('*.cs'))
staged = sorted((ROOT/'assets-source/ui/UI-001/next/Runtime').glob('*.cs')) + sorted((ROOT/'assets-source/ui/UI-001/next-02/Runtime').glob('*.cs'))
for path in staged:
    text = path.read_text()
    if any(token in text for token in ['using Unity.Netcode', 'using Newtonsoft', 'using DevGame.S1', 'using DevGame.Server']):
        raise SystemExit('Запрещённая транспортная зависимость: ' + str(path))
output = Path(tempfile.mkdtemp(prefix='devgame-ui-approved-'))
flags = ['-nologo', '-target:library', '-langversion:9', '-nostdlib+', f'-out:{output / "DevGame.Presentation.Approved.dll"}']
flags += [f'-r:{ref}' for ref in refs] + [str(path.resolve()) for path in sources + staged]
response = output / 'compile.rsp'
response.write_text('\n'.join('"' + value + '"' for value in flags))
result = subprocess.run([str(mono), str(csc), '@' + str(response)], text=True, capture_output=True)
(output / 'compile.log').write_text(result.stdout + result.stderr)
if result.returncode:
    print(result.stdout + result.stderr)
    raise SystemExit(result.returncode)
print(f'PASS: {len(sources)} approved + {len(staged)} совместимых staged C#; активный пакет неизменён. Выход: {output}')
print('Unity runtime, визуал, ввод и игровая интеграция не проверены.')
