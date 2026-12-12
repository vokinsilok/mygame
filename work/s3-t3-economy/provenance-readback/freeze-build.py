"""Freeze known compiled inputs/binary hashes; no imports of runner, no database/network access."""
from pathlib import Path
import ast
import hashlib
import json
import xml.etree.ElementTree as ET
BASE=Path(__file__).resolve().parent
ROOT=BASE.parents[2]
sha=lambda path:hashlib.sha256(path.read_bytes()).hexdigest()
ast.parse((BASE/'run.py').read_text())
codec=json.loads((BASE/'codec-source.json').read_text())
assert sha(ROOT/codec['source'])==codec['source_sha256']
assert sha(BASE/'SurvivalCodec.generated.cs')==codec['generated_sha256']
paths=set(BASE.glob('*.cs'))
for element in ET.parse(BASE/'ProvenanceReadback.csproj').findall('.//Compile'):
    paths.update(path.resolve() for path in BASE.glob(element.attrib['Include']) if path.is_file())
extra=['run.py','prepare-codec.py','freeze-build.py','ProvenanceReadback.csproj','NuGet.Config','codec-source.json']
paths.update(BASE/name for name in extra)
server='apps/unity/DevGame/Assets/DevGame/S1/Server/'
paths.update(ROOT/server/name for name in ['S2PersistenceServer.cs','S2SurvivalServer.cs','S3ActionAckServer.cs','S3WorldServer.cs','S3HistoryServer.cs','S3EventsServer.cs','S3CommandsServer.cs'])
paths.add(ROOT/'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Hud.cs')
hud=(ROOT/'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Hud.cs').read_text()
assert 'Wire=new JObject{["server"]=serverId,["operation"]=operation.ToString("D"),["action"]=action,["args"]=copy}.ToString(Formatting.None)' in hud
sources={str(path.resolve().relative_to(ROOT)):sha(path) for path in sorted(paths)}
binary=BASE/'bin/Release/net10.0/ProvenanceReadback.dll'
result={'revision':2,'sources':sources,'binary_sha256':sha(binary),'codec_source':codec,
    'linked_binary_dependencies':{name:sha(BASE/'bin/Release/net10.0'/name) for name in ['Npgsql.dll','Newtonsoft.Json.dll']},
    'build':'net10 Release, cache-only NuGet.Config with cleared package sources','local_selfcheck':'11 PASS: canonical t3-r1/bootstrap-owner guards, receipt owner/action/item/truncation/trailing, Format5/6',
    'database_runs':0,'network_runs':0,'native_runs':0,'t3_go':False}
(BASE/'build-manifest.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n')
manifest={'revision':2,'status':'PREPARED; NOT PG VERIFIED','binary_sha256':result['binary_sha256'],'source_count':len(sources),
    'build_manifest_sha256':sha(BASE/'build-manifest.json'),'selfcheck_log_sha256':sha(BASE/'codec-selfcheck.log'),
    'local_argument_guards_sha256':sha(BASE/'local-guards.json'),
    'run_wrapper_sha256':sha(BASE/'run.py'),'production_codec_source_sha256':codec['source_sha256'],
    'connection_enable':'Only explicit root before/after command with --execute-owned-read-only',
    'before_format':'stored1..6 decoded with matching SourceFormat, no migration/write; after naturally6',
    'review_fixes':['canonical t3-r1 only before load/PG in wrapper and C# envelope; ordinary account differs from bootstrap owner','C2 remaining proof Template=Cloth and EventId exact fifth Gather'],
    'raw_evidence':'private0600/directories0700; stdout safe summary only','database_accessed':False,'t3_go':False}
(BASE/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'revision':2,'binary_sha256':result['binary_sha256'],'sources':len(sources),'database_network_native_runs':0,'selfcheck':'11 PASS'},indent=2))
