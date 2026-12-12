from pathlib import Path
import hashlib,json,shutil
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=Path(__file__).parent;H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
bindings=D/'RUNTIME-BINDINGS93.json';proof=D/'COPLANAR93-VERIFIED.json';render=D/'preview-r8/RESULT.json'
source='''using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
namespace DevGame.S4.Editor
{
    public static class S4WorkshopWallRepair93
    {
        const string Work="work/s5-completion/workshop-walls91/";
        static string Repo=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
        static string Hash(string path){using var h=SHA256.Create();using var f=File.OpenRead(path);return string.Concat(h.ComputeHash(f).Select(b=>b.ToString("x2")));}
        static void Need(bool condition,string code){if(!condition)throw new InvalidOperationException("S5_WORKSHOP93_"+code);}
        public static void ValidateForBuild()
        {
            Need(Hash(Path.Combine(Repo,Work+"RUNTIME-BINDINGS93.json"))=="BINDING_SHA","BINDINGS_PIN");
            Need(Hash(Path.Combine(Repo,Work+"COPLANAR93-VERIFIED.json"))=="PROOF_SHA","GEOMETRY_PROOF_PIN");
            Need(Hash(Path.Combine(Repo,Work+"preview-r8/RESULT.json"))=="RENDER_SHA","EDITOR_RENDER_PIN");
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(Repo,Work+"RUNTIME-BINDINGS93.json")));var rows=(JArray)doc["bindings"];Need(rows.Count==10,"BINDING_COUNT");
            foreach(var row in rows)
            {
                string original=(string)row["source"],resource=(string)row["resource"];
                Need(Hash(original)==(string)row["sourceSha256"]&&Hash(resource)==(string)row["resourceSha256"],"MESH_BYTES");
                Need(AssetDatabase.AssetPathToGUID(resource)==(string)row["resourceGuid"]&&resource=="Assets/DevGame/S1/Resources/"+(string)row["resourceKey"]+".asset","RESOURCE_BINDING");
                var before=AssetDatabase.LoadAssetAtPath<Mesh>(original);var after=AssetDatabase.LoadAssetAtPath<Mesh>(resource);
                Need(before!=null&&after!=null&&before.name==(string)row["sourceMeshName"]&&after.name==before.name&&before.vertexCount==(int)row["sourceVertices"]&&after.vertexCount==(int)row["resourceVertices"]&&before.subMeshCount==1&&before.GetIndexCount(0)==(uint)(int)row["sourceIndices"]&&after.subMeshCount==1&&after.GetIndexCount(0)==after.vertexCount,"IMPORTED_MESH");
            }
        }
        public static string[] BuildEvidencePaths()
        {
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(Repo,Work+"RUNTIME-BINDINGS93.json")));
            return ((JArray)doc["bindings"]).SelectMany(x=>new[]{(string)x["source"],(string)x["resource"]}).Concat(new[]{"repo:"+Work+"RUNTIME-BINDINGS93.json","repo:"+Work+"COPLANAR93.json","repo:"+Work+"COPLANAR93-VERIFIED.json","repo:"+Work+"preview-r8/RESULT.json"}).Distinct().ToArray();
        }
    }
}
'''.replace('BINDING_SHA',H(bindings)).replace('PROOF_SHA',H(proof)).replace('RENDER_SHA',H(render))
p=P/'Assets/DevGame/S4/Editor/S4WorkshopWallRepair93.cs';assert not p.exists();p.write_text(source)
p=P/'Assets/DevGame/S4/Editor/S4BuildReadiness.cs';shutil.copy2(p,D/'runtime93-before'/p.name);s=p.read_text();assert s.count('var polish=S4UnifiedGroundRepair81.ValidateForBuild(manifest);')==1
s=s.replace('var polish=S4UnifiedGroundRepair81.ValidateForBuild(manifest);','var polish=S4UnifiedGroundRepair81.ValidateForBuild(manifest);S4WorkshopWallRepair93.ValidateForBuild();')
s=s.replace('foreach(string path in S4UnifiedGroundRepair81.BuildEvidencePaths())pinned.Add(path);','foreach(string path in S4UnifiedGroundRepair81.BuildEvidencePaths())pinned.Add(path);foreach(string path in S4WorkshopWallRepair93.BuildEvidencePaths())pinned.Add(path);')
for a,b in [('ExportBuildPackageRoots92','ExportBuildPackageRoots93'),('READINESS92.json','READINESS93.json'),('PACKAGE-ROOTS92.json','PACKAGE-ROOTS93.json')]:assert a in s;s=s.replace(a,b)
p.write_text(s)
A=R/'work/s5-completion/active-integration93';A.mkdir(exist_ok=False)
changed=['Assets/DevGame/S1/Runtime/S3ApprovedRenderProfile.cs','Assets/DevGame/S3/Verification/S3GameplayProbe.cs','Assets/DevGame/S4/Editor/S4BuildReadiness.cs','Assets/DevGame/S4/Editor/S4WorkshopWallRepair93.cs']
(A/'APPLIED.json').write_text(json.dumps({'status':'CLIENT_VISUAL_COPLANAR_REPAIR93_APPLIED_NOT_NATIVE_VERIFIED','sources':{x:H(P/x) for x in changed},'bindingsSha256':H(bindings),'geometryVerificationSha256':H(proof),'actualEditorRenderSha256':H(render),'ineffectivePointBiasCorrectionRemoved':True,'originalAuthorScenesMeshesMaterialsLightsPhysicsAndDataChanged':False,'lagCompensationActivated':False,'protocol':208,'saveFormat':8,'corpseFormat':6},indent=2)+'\n')
src=R/'work/s4-integration/build92.py';s=src.read_text()
for a,b in [('candidate-92-s5-world','candidate-93-s5-world'),('Mac92','Mac93'),('Windows68','Windows69'),('LinuxARM64r75','LinuxARM64r76'),('READINESS92','READINESS93'),('PACKAGE-ROOTS92','PACKAGE-ROOTS93'),("'candidate':92","'candidate':93"),("'--keep-candidate','90','--keep-candidate','92'","'--keep-candidate','92','--keep-candidate','93'")]:s=s.replace(a,b)
(R/'work/s4-integration/build93.py').write_text(s)
for name in ['preflight-build','build']:
 src=R/'work/s5-completion'/(name+'92'+('.py' if name=='preflight-build' else '-all.py'));s=src.read_text()
 for a,b in [('active-integration92','active-integration93'),('ExportBuildPackageRoots92','ExportBuildPackageRoots93'),('PREFLIGHT92','PREFLIGHT93'),('build92','build93'),('BUILD92','BUILD93'),('LinuxARM64r75','LinuxARM64r76'),('Mac92','Mac93'),('Windows68','Windows69')]:s=s.replace(a,b)
 (src.parent/src.name.replace('92','93')).write_text(s)
print('93 census and coherent build scripts prepared; 81 parent chain and main scene remain unchanged')
