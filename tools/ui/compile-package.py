#!/usr/bin/env python3
"""Компилирует только UI C# против заданных Unity DLL; не запускает Editor/Package Manager."""
import argparse
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--unity', type=Path, required=True, help='Путь к Unity.app')
parser.add_argument('--script-assemblies', type=Path, required=True, help='Уже собранные UI/TMP DLL игры')
args = parser.parse_args()
scripting = args.unity.resolve() / 'Contents/Resources/Scripting'
api = scripting / 'UnityReferenceAssemblies/unity-4.8-api'
references = [api / 'mscorlib.dll', api / 'System.dll', api / 'Facades/netstandard.dll']
references += [scripting / 'Managed/UnityEngine' / f'UnityEngine.{name}Module.dll'
               for name in ['Core', 'UI', 'TextRendering', 'IMGUI', 'InputLegacy', 'Animation',
                            'TextCoreFontEngine', 'TextCoreTextEngine']]
references += [args.script_assemblies.resolve() / name for name in ['UnityEngine.UI.dll', 'Unity.TextMeshPro.dll']]
mono = scripting / 'MonoBleedingEdge/bin/mono'
compiler = scripting / 'MonoBleedingEdge/lib/mono/4.5/csc.exe'
for source in references + [mono, compiler]:
    if not source.is_file():
        raise SystemExit(f'Не найден требуемый файл: {source}')
sources = sorted((ROOT / 'packages/com.devgame.presentation/Runtime').glob('*.cs'))
output = Path(tempfile.mkdtemp(prefix='devgame-ui-compile-'))
flags = ['-nologo', '-target:library', '-langversion:9', '-nostdlib+',
         f'-out:{output / "DevGame.Presentation.dll"}']
flags += [f'-r:{reference}' for reference in references] + [str(source) for source in sources]
response = output / 'compile.rsp'
response.write_text('\n'.join('"' + value + '"' for value in flags))
result = subprocess.run([str(mono), str(compiler), '@' + str(response)], text=True, capture_output=True)
(output / 'compile.log').write_text(result.stdout + result.stderr)
if result.returncode:
    print(result.stdout + result.stderr)
    raise SystemExit(result.returncode)
print(f'PASS: {len(sources)} C# файлов; результат {output}. Unity runtime/asmdef не проверены.')
