from pathlib import Path
import ast,hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent
src=R/'work/s3-t3-load/inventory-preview-prefilter-staged/prepare-equivalence.py'
node=next(n for n in ast.parse(src.read_text()).body if isinstance(n,ast.FunctionDef) and n.name=='member')
scope={};exec(compile(ast.Module(body=[node],type_ignores=[]),'existing-member-extractor','exec'),scope);member=scope['member']
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
proof={}
for version,suffix in [('Old','.before'),('New','')]:
    namespace=version+'Spawn'
    source=(D/('S3Spawn'+suffix+'.cs')).read_text();assert source.count('namespace DevGame.S1')==1
    domain='using DevGame.S1;\n'+source.replace('namespace DevGame.S1','namespace '+namespace)
    dp=D/(version+'SpawnDomain.cs');dp.write_text(domain)
    source=(D/('S3SpawnServer'+suffix+'.cs')).read_text();method=member(source,'JObject SpawnOffer(')
    original=method;method=method.replace('DateTimeOffset.UtcNow.ToUnixTimeSeconds()','TestNow')
    assert method.replace('TestNow','DateTimeOffset.UtcNow.ToUnixTimeSeconds()')==original
    aliases='\n'.join('using '+t+'='+namespace+'.'+t+';' for t in ['S3SpawnState','S3SpawnSettings','S3SpawnAccess','S3SpawnKind','S3SpawnRules'])
    wrapper='''using System;using System.Collections.Generic;using DevGame.S1;using Newtonsoft.Json;using Newtonsoft.Json.Linq;
ALIASES
public sealed class VERSIONSpawnPreview {
 sealed class Session {public Guid Character;}
 sealed class Realm {public S3SpawnState Spawn;public S3SocietyState Society;}
 Realm s3Realm;long TestNow;
 static string S3Json(object value)=>JsonConvert.SerializeObject(value,Formatting.None);
 public JObject Project(ExpeditionState state,Guid actor,string spawn,string society,string settings,string access,string kind,string id,bool group,long now) {
 s3Realm=new Realm{Spawn=JsonConvert.DeserializeObject<S3SpawnState>(spawn),Society=JsonConvert.DeserializeObject<S3SocietyState>(society)};
 var cfg=JsonConvert.DeserializeObject<S3SpawnSettings>(settings);var rights=JsonConvert.DeserializeObject<S3SpawnAccess>(access);TestNow=now;
 string before=S3Json(s3Realm),configBefore=S3Json(cfg),accessBefore=S3Json(rights);byte[] stateBefore=state.Encode();
 JObject result;try{result=SpawnOffer(new Session{Character=actor},state,cfg,rights,(S3SpawnKind)Enum.Parse(typeof(S3SpawnKind),kind),id,"Проверка",123,456,group);}
 catch(Exception error){result=new JObject{["uncaught_type"]=error.GetType().Name,["uncaught_message"]=error.Message};}
 if(before!=S3Json(s3Realm)||configBefore!=S3Json(cfg)||accessBefore!=S3Json(rights)||!System.Linq.Enumerable.SequenceEqual(stateBefore,state.Encode()))throw new InvalidOperationException("PREVIEW_INPUT_MUTATION");
 return result;
 }
'''.replace('ALIASES',aliases).replace('VERSION',version)
    wp=D/(version+'SpawnExtracted.cs');wp.write_text(wrapper+method+'}\n')
    proof[version]={'domain_source_sha256':sha(D/('S3Spawn'+suffix+'.cs')),'domain_generated_sha256':sha(dp),'namespace_only_domain_transform':True,'server_source_sha256':sha(D/('S3SpawnServer'+suffix+'.cs')),'extracted_generated_sha256':sha(wp),'actual_offer_method_verbatim_except_identical_clock_injection':True,'clock_injection_only':'DateTimeOffset.UtcNow.ToUnixTimeSeconds()→TestNow'}
(D/'spawn-extraction-proof.json').write_text(json.dumps(proof,indent=2)+'\n')
project=(R/'work/s3-t3-load/inventory-preview-prefilter-staged/PreviewEquivalence.csproj').read_text().replace('<AssemblyName>PreviewEquivalence</AssemblyName>','<AssemblyName>SpawnSupplyEquivalence</AssemblyName>')
project=project.replace('<Compile Include="Program.cs" /><Compile Include="OldExtracted.cs" /><Compile Include="NewExtracted.cs" />','<Compile Include="ProgramSpawn.cs" /><Compile Include="OldSpawnDomain.cs" /><Compile Include="NewSpawnDomain.cs" /><Compile Include="OldSpawnExtracted.cs" /><Compile Include="NewSpawnExtracted.cs" />')
(D/'SpawnSupplyEquivalence.csproj').write_text(project)
print('SPAWN_EXTRACTED',sha(D/'spawn-extraction-proof.json'))
