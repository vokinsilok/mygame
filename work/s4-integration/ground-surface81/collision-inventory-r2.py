from pathlib import Path
import json,re,hashlib
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=Path(__file__).parent
old=json.loads((D/'SOURCE-SURFACES.json').read_text());I=json.loads((P/'Assets/DevGame/S4/Editor/S4GarageGroundRepair78.inputs.json').read_text());H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def scalar(s,k):
 m=re.search(r'^\s*'+re.escape(k)+r': ([^\n]+)',s,re.M);assert m,k;return m.group(1).strip()
def ref(s,k):return int(re.search(r'fileID: (-?\d+)',scalar(s,k))[1])
def name(s):
 n=re.search(r'm_Name: (.*?)\n  m_TagString:',s,re.S).group(1).strip();n=re.sub(r'\\\n\s*','',n);n=re.sub(r'\n\s*',' ',n).strip('"');return re.sub(r'\\[ux]([0-9a-fA-F]{4}|[0-9a-fA-F]{2})',lambda m:chr(int(m.group(1),16)),n)
rows=[];pins={}
for t in I['targets']:
 p=P/t['collision']['path'];assert H(p)==t['collision']['sha256'];pins[str(p.relative_to(R))]=H(p);s=p.read_text();blocks={int(i):(int(k),b) for k,i,b in re.findall(r'^--- !u!(\d+) &(-?\d+)\n(.*?)(?=^--- !u!|\Z)',s,re.M|re.S)}
 for fid,(kind,b) in blocks.items():
  if kind!=64:continue
  go=ref(b,'m_GameObject');parts=[name(blocks[go][1])];transform=next(z for z,(k,v) in blocks.items() if k==4 and ref(v,'m_GameObject')==go)
  parent=ref(blocks[transform][1],'m_Father')
  while parent:
   pb=blocks[parent][1];parts.append(name(blocks[ref(pb,'m_GameObject')][1]));parent=ref(pb,'m_Father')
  n='/'.join(reversed(parts))
  if not any(k in n for k in ['Ground_LOD0/default','Продолжение дороги / грунт','New apron / existing ground unchanged','GEO_Ground_']):continue
  guid=re.search(r'guid: ([0-9a-f]{32})',scalar(b,'m_Mesh')).group(1)
  rows.append({'tile':t['id'],'scene':t['collision']['path'],'goFileId':go,'colliderFileId':fid,'name':n,'meshGuid':guid,'enabled':scalar(b,'m_Enabled'),'trigger':scalar(b,'m_IsTrigger')})
p=D/'COLLISION-GROUND-r2.json';assert not p.exists();p.write_text(json.dumps({'scope':'READONLY_SERIALIZED_GROUND_COLLIDER_INVENTORY','rows':rows,'sourcePins':pins},ensure_ascii=False,indent=2)+'\n')
for t in I['targets']:
 group=[r for r in rows if r['tile']==t['id']];print(t['id'],'groundColliders',len(group),'special',[r['name'] for r in group if 'GEO_Ground_' not in r['name']])
