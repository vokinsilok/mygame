"""Extract the exact synchronous production S2 receipt codec, adapting only DTO member names."""
from pathlib import Path
import hashlib
import json
import re
BASE=Path(__file__).resolve().parent
ROOT=BASE.parents[2]
source=ROOT/'apps/unity/DevGame/Assets/DevGame/S1/Server/S2PersistenceServer.cs'
text=source.read_text()
def body(name):
    match=re.search(r'^        static [^\n]+\b'+name+r'\([^)]*\)\s*\{',text,re.M)
    assert match
    start=match.end()-1;end=start+1;depth=1
    while depth:
        depth+=(text[end]=='{')-(text[end]=='}');end+=1
    return text[start:end]
encode=body('SurvivalReceipt');decode=body('ValidateSurvivalReceipt')
mapping={'s.Character':'actor','(int)job.Action':'action','job.Item':'item','job.Target':'target','(int)job.Part':'part'}
def adapt(value):
    for old,new in mapping.items():value=value.replace(old,new)
    assert not any(word in value for word in ('job.','s.Character','await ','Session','S2ActionJob'))
    return value
output='using System;\nusing System.IO;\nusing System.Text;\nusing DevGame.World.Server;\n'
output+='internal static class SurvivalCodec {\npublic static byte[] Encode(int action,Guid item,ulong target,int part,string message)\n'+adapt(encode)
output+='\npublic static string Read(WorldTransactionResult old,Guid actor,int action,Guid item,ulong target,int part)\n'+adapt(decode)+'\n}\n'
(BASE/'SurvivalCodec.generated.cs').write_text(output)
sha=lambda data:hashlib.sha256(data).hexdigest()
(BASE/'codec-source.json').write_text(json.dumps({'source':str(source.relative_to(ROOT)),'source_sha256':sha(source.read_bytes()),
    'production_encode_body_sha256':sha(encode.encode()),'production_decode_body_sha256':sha(decode.encode()),
    'identifier_only_adaptations':mapping,'generated_sha256':sha(output.encode()),'async_server_stub':False},indent=2)+'\n')
