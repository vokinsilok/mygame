from pathlib import Path
import hashlib,json,xml.etree.ElementTree as ET
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';P=D/'reader8';P.mkdir(exist_ok=False);original=R/'tests/s3/ScenarioFixture';tree=ET.parse(original/'ScenarioFixture.csproj');root=tree.getroot();pins={};H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
for group in root.findall('ItemGroup'):
 for node in list(group):
  if node.tag=='Compile':
   source=(original/node.attrib['Include']).resolve();matches=sorted(source.parent.glob(source.name)) if '*' in str(source) else [source];group.remove(node)
   for source in matches:
    rel=str(source.relative_to(R));candidate=D/'proposed'/rel;selected=candidate if candidate.exists() else source
    ET.SubElement(group,'Compile',Include=str(selected));pins[str(selected.relative_to(R))]=H(selected)
  elif node.tag=='Reference':
   hint=node.find('HintPath')
   if hint is not None:hint.text=str((original/hint.text).resolve())
for n in ['Program.cs','CalendarFixture.cs']:
 b=(original/n).read_bytes();s=b.decode()
 if n=='Program.cs':
  a='Require(action is "seed-population" or "inspect" or "inspect-life" or "inspect-world" or "self-check" or "self-check-calendar", "ARGUMENTS");';assert s.count(a)==1;s=s.replace(a,'Require(action is "inspect" or "inspect-life" or "inspect-world", "READONLY_ACTIONS_ONLY");')
 (P/n).write_text(s);pins[str((P/n).relative_to(R))]=H(P/n)
F=P/'SourceFragments';F.mkdir()
for p in (D/'probe/SourceFragments').iterdir():
 if p.is_file():(F/p.name).write_bytes(p.read_bytes())
(P/'verify-source-fragments.py').write_bytes((D/'probe/verify-source-fragments.py').read_bytes())
for p in list(F.glob('*.cs'))+[P/'verify-source-fragments.py',F/'SCOPE.json']:pins[str(p.relative_to(R))]=H(p)
ET.indent(tree,space='  ');tree.write(P/'ScenarioReadOnly8.csproj',encoding='unicode');pins[str((P/'ScenarioReadOnly8.csproj').relative_to(R))]=H(P/'ScenarioReadOnly8.csproj');(P/'SOURCE-PINS.json').write_text(json.dumps(pins,indent=2)+'\n');print('READONLY_FORMAT8_READER_SOURCE_PREPARED_NO_SEED_OR_WRITE_ENTRYPOINT')
