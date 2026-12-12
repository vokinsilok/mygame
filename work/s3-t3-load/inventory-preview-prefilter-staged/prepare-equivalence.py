"""Извлечение исходных old/new методов для сравнения с теми же production rules."""
from pathlib import Path
import hashlib, json

HERE=Path(__file__).resolve().parent
ROOT=Path('/Users/vokinsilok/DevGame')
hashof=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()

def member(source, declaration):
    start=source.index('        '+declaration)
    opening=source.index('{',start)
    depth=0;quote=None;escaped=False;line_comment=False;block_comment=False;i=opening
    while i<len(source):
        c=source[i];following=source[i:i+2]
        if line_comment:
            if c=='\n':line_comment=False
        elif block_comment:
            if following=='*/':block_comment=False;i+=1
        elif quote:
            if escaped:escaped=False
            elif c=='\\':escaped=True
            elif c==quote:quote=None
        elif following=='//':line_comment=True;i+=1
        elif following=='/*':block_comment=True;i+=1
        elif c in '\"\'':quote=c
        elif c=='{':depth+=1
        elif c=='}':
            depth-=1
            if depth==0:return source[start:i+1]+'\n'
        i+=1
    raise ValueError('COMPLETE_MEMBER_REQUIRED')

manifest=json.loads((HERE/'manifest.json').read_text())
proof={}
for name,filename,expected in [('Old','S3InventoryProjectionServer.before.cs',manifest['before_sha256']),('New','S3InventoryProjectionServer.cs',manifest['after_sha256'])]:
    path=HERE/filename
    assert hashof(path)==expected
    source=path.read_text()
    declarations=['JArray S3ProjectItemActions(', 'static JObject S3ProbeInventoryAction(', 'static bool S3InventorySlotChanged(', 'static bool S3InventoryMedicalItem(', 'static string S3InventoryReason(']
    if name=='New':declarations=['struct S3InventoryEquipmentPreview','static S3InventoryEquipmentPreview S3InventoryEquipmentFor(']+declarations
    extracted='\n'.join(member(source,d) for d in declarations)
    cache='var cache=new Dictionary<S1ItemTemplate,S3InventoryEquipmentPreview>();' if name=='New' else ''
    args='state,item,blocked,cache' if name=='New' else 'state,item,blocked'
    generated=('using System;\nusing System.Collections.Generic;\nusing System.Linq;\nusing Newtonsoft.Json.Linq;\nusing DevGame.S1;\n'
        f'public sealed class {name}Preview {{\n const int S3ItemReasonLimit=160;\n'
        f'public JArray Project(ExpeditionState state,string blocked) {{state.Validate();{cache}var result=new JArray();foreach(var item in state.Items)result.Add(new JObject{{["id"]=item.Id.ToString("D"),["actions"]=S3ProjectItemActions({args})}});return result;}}\n'
        +extracted+'}\n')
    output=HERE/(name+'Extracted.cs');output.write_text(generated)
    proof[name]={'source_sha256':expected,'generated_sha256':hashof(output),'extracted_members':declarations,'no_manual_reimplementation_of_compared_members':True}
(HERE/'extraction-proof.json').write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'status':'EXTRACTED_ACTUAL_OLD_NEW_MEMBERS','members':[len(x['extracted_members']) for x in proof.values()]}))
