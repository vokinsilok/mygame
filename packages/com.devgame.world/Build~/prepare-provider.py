#!/usr/bin/env python3
"""Восстановить точный NuGet lock и подготовить только private dedicated plugins."""
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import xml.etree.ElementTree as ET
import zipfile
import urllib.request

here = Path(__file__).resolve().parent
root = here.parent
subprocess.run(['dotnet', 'restore', str(here / 'Provider.Compile.csproj'), '--locked-mode', '--nologo'], check=True)
subprocess.run(['dotnet', 'build', str(here / 'Provider.Compile.csproj'), '--no-restore', '--nologo', '-v', 'minimal'], check=True)
output = here / 'bin/provider/netstandard2.1'
manifest = []
for variant, constraint in [('Server', 'UNITY_SERVER || UNITY_EDITOR')]:
    plugins = root / 'Plugins' / variant
    plugins.mkdir(parents=True, exist_ok=True)
    for source in sorted(output.glob('*.dll')):
        if source.name == 'Provider.Compile.dll':
            continue
        target = plugins / source.name
        shutil.copyfile(source, target)
        manifest.append({'file': variant + '/' + source.name, 'sha256': hashlib.sha256(target.read_bytes()).hexdigest()})
        meta = target.with_suffix('.dll.meta')
        if meta.exists():
            guid = next(line.split(': ',1)[1] for line in meta.read_text().splitlines() if line.startswith('guid: '))
        else:
            guid = hashlib.sha256(('devgame-world-plugin:' + variant + ':' + source.name).encode()).hexdigest()[:32]
        editor = True
        constraints = '  defineConstraints:\n  - UNITY_SERVER || UNITY_EDITOR\n'
        text = f"""fileFormatVersion: 2
guid: {guid}
PluginImporter:
  externalObjects: {{}}
  serializedVersion: 3
  iconMap: {{}}
  executionOrder: {{}}
{constraints}  isPreloaded: 0
  isOverridable: 1
  isExplicitlyReferenced: 1
  validateReferences: 1
  platformData:
    Any:
      enabled: 0
      settings:
        Exclude Editor: 0
    Editor:
      enabled: {int(editor)}
      settings:
        CPU: AnyCPU
        DefaultValueInitialized: true
        OS: AnyOS
"""
        for platform in ('Linux64', 'OSXUniversal', 'Win64'):
            text += f"""    {platform}:
      enabled: 1
      settings: {{}}
"""
        text += '  userData:\n  assetBundleName:\n  assetBundleVariant:\n'
        meta.write_text(text)
(root / 'Plugins' / 'provider-manifest.json').write_text(json.dumps(manifest, indent=2) + '\n')
assets = json.loads((here / 'obj/Provider.Compile/project.assets.json').read_text())
cache = Path(next(iter(assets['packageFolders'])))
licenses = root / 'ThirdParty~'
licenses.mkdir(exist_ok=True)
npgsql_license = licenses / 'Npgsql-8.0.8-LICENSE.txt'
if not npgsql_license.exists():
    npgsql_license.write_bytes(urllib.request.urlopen('https://raw.githubusercontent.com/npgsql/npgsql/v8.0.8/LICENSE').read())
if hashlib.sha256(npgsql_license.read_bytes()).hexdigest() != '2e1d9cc6ed4eb7fe6fa82091846c06b4f58571a2c3b54777db6baeca10dd2d74':
    raise RuntimeError('Изменилось содержимое Npgsql license')
notices = []
for name, data in sorted(assets['libraries'].items()):
    package = cache / data['path']
    nuspec = next(package.glob('*.nuspec'))
    tree = ET.parse(nuspec)
    meta = next(x for x in tree.getroot() if x.tag.endswith('metadata'))
    fields = {x.tag.rsplit('}', 1)[-1]: x for x in meta}
    license_field = fields.get('license')
    identity = name.replace('/', '-')
    lines = [name, 'https://www.nuget.org/packages/' + name,
             'package contentHash: ' + assets['libraries'][name]['sha512']]
    if license_field is not None:
        lines.append('License ' + license_field.attrib.get('type', '') + ': ' + (license_field.text or ''))
        if license_field.attrib.get('type') == 'file':
            license_path = package / license_field.text
            shutil.copyfile(license_path, licenses / (identity + '-LICENSE.txt'))
    archive = next(package.glob('*.nupkg'))
    with zipfile.ZipFile(archive) as z:
        for member in z.namelist():
            if member.upper().endswith(('LICENSE.TXT', 'LICENSE', 'THIRD-PARTY-NOTICES.TXT')):
                (licenses / (identity + '-' + Path(member).name)).write_bytes(z.read(member))
    notices.append('\n'.join(lines))
(licenses / 'PROVENANCE.txt').write_text('\n\n'.join(notices) + '\n')
print('Подготовлено DLL:', len(manifest), '; provenance:', licenses)
