#!/usr/bin/env python3
"""Compile staged UI sources with the unchanged 0.2.0 sources, without starting Unity."""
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
# Refuse to verify a different base accidentally; Unity-created .meta files are outside this source freeze.
for line in (ROOT / 'assets-source/ui/UI-001/releases/0.2.0.sha256').read_text().splitlines():
    expected, name = line.split('  ', 1)
    if hashlib.sha256((ROOT / name).read_bytes()).hexdigest() != expected:
        raise SystemExit('Frozen package differs: ' + name)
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
        raise SystemExit('Missing reference: ' + str(source))
sources = sorted((ROOT / 'packages/com.devgame.presentation/Runtime').glob('*.cs'))
staged = sorted((Path(__file__).parent / 'Runtime').glob('*.cs'))
for path in staged:
    text = path.read_text()
    if any(token in text for token in ['using Unity.Netcode', 'using Newtonsoft', 'using DevGame.S1', 'using DevGame.Server']):
        raise SystemExit('Forbidden transport dependency: ' + str(path))
output = Path(tempfile.mkdtemp(prefix='devgame-ui-next-'))
flags = ['-nologo', '-target:library', '-langversion:9', '-nostdlib+', f'-out:{output / "DevGame.Presentation.Next.dll"}']
flags += [f'-r:{ref}' for ref in refs] + [str(path.resolve()) for path in sources + staged]
response = output / 'compile.rsp'
response.write_text('\n'.join('"' + value + '"' for value in flags))
result = subprocess.run([str(mono), str(csc), '@' + str(response)], text=True, capture_output=True)
(output / 'compile.log').write_text(result.stdout + result.stderr)
if result.returncode:
    print(result.stdout + result.stderr)
    raise SystemExit(result.returncode)
print(f'PASS: {len(sources)} frozen + {len(staged)} staged C# files, dependency check, 0.2.0 hashes. Output: {output}')
print('Unity runtime, visual layout, input and gameplay integration are not verified.')
