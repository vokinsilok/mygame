"""Prepare a separate clipped repair helper; keep the f204 helper and scene untouched."""
from pathlib import Path
import hashlib

R = Path('/Users/vokinsilok/DevGame')
P = R / 'apps/unity/DevGame'
D = Path(__file__).parent
source = D / 'S4GarageGroundRepair78.before.cs.txt'
assert hashlib.sha256(source.read_bytes()).hexdigest() == 'f204766fbaf011c578dffa689235b60cfd61e29767895520c8f34864ad6fb1fe'
text = source.read_text()

def replace(old, new):
    global text
    assert text.count(old) == 1, (old[:120], text.count(old))
    text = text.replace(old, new)

text = text.replace('S4GarageGroundRepair78', 'S4GarageGroundClipRepair78')
text = text.replace('garage-ground-078-r1', 'garage-ground-078-r2')
text = text.replace('garage-ground-repair78-execution-r1', 'garage-ground-clip78-execution-r4')
# Reuse the unchanged source identity inputs, rather than a second divergent copy.
replace('S4GarageGroundClipRepair78.inputs.json', 'S4GarageGroundRepair78.inputs.json')
replace('const string InputsSha =', '''const string Plan = "Assets/DevGame/S4/Editor/S4GarageGroundClipRepair78.plan.json";
        const string PlanSha = "32f3010b93d89ce28872fd542da708fb58225e57556776b8215167d8e5601f42";
        const string PreviousHelper = "Assets/DevGame/S4/Editor/S4GarageGroundRepair78.cs";
        const string PreviousHelperSha = "744fdca4d0ac1b124d615cf29b0d5cea7dcb85aa706defab113f898f7ea9738b";
        const string PreviousSourceArchive = "repo:work/s4-integration/garage-ground-clip78/S4GarageGroundRepair78.before.cs.txt";
        const string InputsSha =''')
replace('static JObject Pin(string p)', 'static string NewMesh(JToken t) => Repair + "/Meshes/" + (string)t["id"] + "-fill-and-seam.asset";\n        static JObject Pin(string p)')
replace('return input;\n        }', '''Need(Hash(PreviousHelper)==PreviousHelperSha && Hash(Plan)==PlanSha,"CLIPPED_PLAN_ROOTS");
            Need(Hash(PreviousSourceArchive)=="f204766fbaf011c578dffa689235b60cfd61e29767895520c8f34864ad6fb1fe","PREVIOUS_SOURCE_ARCHIVE");
            var plan=JObject.Parse(Read(Plan));
            Need((string)plan["schema"]=="devgame-ground78-clipped-geometry-proposal-v1" && (string)plan["inputSha256"]==InputsSha && ((JArray)plan["unresolvedBoundarySegments"]).Count==0 && (bool)plan["existingRenderersUnchanged"] && (bool)plan["seamGeometryIsMeasuredBoundaryConnectionNotOffsetOrPlane"],"CLIPPED_PLAN_CONTRACT");
            Need(((JArray)plan["targets"]).Select(t=>(string)t["id"]).SequenceEqual(((JArray)input["targets"]).Select(t=>(string)t["id"])),"CLIPPED_PLAN_TARGETS");
            return input;
        }''')
replace('static string Hierarchy(Transform t)', (D / 'mesh_methods.cs.txt').read_text() + '\n        static string Hierarchy(Transform t)')
replace('var support=Triangles(mesh,Matrix4x4.identity,true,bounds);', '''var exactSupport=Triangles(mesh,Matrix4x4.identity,true,bounds);
            var proposal=BuildMesh(target); List<Triangle> support;
            try { support=Triangles(proposal,Matrix4x4.identity,true,bounds); }
            finally { UnityEngine.Object.DestroyImmediate(proposal); }''')
replace('["UV0Count"]=mesh.uv.Length,', '["UV0Count"]=mesh.uv.Length,["plannedFillTriangles"]=support.Count,["clippedPlanSha256"]=PlanSha,["seamRequiresActualVisualInspection"]=true,')
replace('["inputsSha256"]=InputsSha,["sceneBeforeSha256"]', '["inputsSha256"]=InputsSha,["planSha256"]=PlanSha,["sceneBeforeSha256"]')
# Do not mistake already covered points for ones which still need a new triangle.
replace('float? after=Height(support,p.Item2);', 'float? after=Height(support,p.Item2);') if False else None
replace('string before=Read((string)target["visual"]["path"]),guid=(string)target["support"]["guid"];', 'string before=Read((string)target["visual"]["path"]),guid=AssetDatabase.AssetPathToGUID(NewMesh(target)); Need(Regex.IsMatch(guid,"^[0-9a-f]{32}$"),"DERIVED_MESH_GUID");')
replace('Restored exact Zastava Ground /', 'Restored clipped Zastava Ground /')
replace('if(full)foreach(bool meta in new[]{false,true})((JArray)doc["SourcePins"]).Add(new JObject{["Path"]=next+(meta?".meta":""),["Sha256"]=row[meta?"newMetaSha256":"newSha256"],["Guid"]=meta?"":(string)row["newGuid"],["Role"]=meta?"garage-ground78-derived-visual-meta":"garage-ground78-derived-visual"});', '''if(full) {
                    foreach(bool meta in new[]{false,true})((JArray)doc["SourcePins"]).Add(new JObject{["Path"]=next+(meta?".meta":""),["Sha256"]=row[meta?"newMetaSha256":"newSha256"],["Guid"]=meta?"":(string)row["newGuid"],["Role"]=meta?"garage-ground78-derived-visual-meta":"garage-ground78-derived-visual"});
                    foreach(bool meta in new[]{false,true})((JArray)doc["SourcePins"]).Add(new JObject{["Path"]=(string)row["meshPath"]+(meta?".meta":""),["Sha256"]=row[meta?"meshMetaSha256":"meshSha256"],["Guid"]=meta?"":(string)row["meshGuid"],["Role"]=meta?"garage-ground78-derived-mesh-meta":"garage-ground78-derived-mesh"});
                }''')
replace('int n=0;foreach(var target in (JArray)input["targets"]){string path=NewVisual(target);', '''int n=0;foreach(var target in (JArray)input["targets"]){
                    string mp=NewMesh(target);Directory.CreateDirectory(Path.GetDirectoryName(Disk(mp)));
                    AssetDatabase.ImportAsset(Repair,ImportAssetOptions.ForceSynchronousImport);AssetDatabase.ImportAsset(Repair+"/Meshes",ImportAssetOptions.ForceSynchronousImport);
                    Need(!File.Exists(Disk(mp))&&!File.Exists(Disk(mp+".meta")),"MESH_CREATE_ONLY");
                    var generated=BuildMesh(target); AssetDatabase.CreateAsset(generated,mp); AssetDatabase.SaveAssetIfDirty(generated);AssetDatabase.ImportAsset(mp,ImportAssetOptions.ForceSynchronousImport);
                    ValidateMesh(target,AssetDatabase.LoadAssetAtPath<Mesh>(mp));
                    string path=NewVisual(target);''')
replace('["supportGuid"]=target["support"]["guid"]});}', '["supportGuid"]=target["support"]["guid"],["meshPath"]=mp,["meshGuid"]=AssetDatabase.AssetPathToGUID(mp),["meshSha256"]=Hash(mp),["meshMetaSha256"]=Hash(mp+".meta"),["meshVertices"]=generated.vertexCount,["meshTriangles"]=generated.triangles.Length/3});}')
replace('["inputsSha256"]=InputsSha,["preflightSha256"]', '["inputsSha256"]=InputsSha,["planSha256"]=PlanSha,["preflightSha256"]')
replace('(string)measured["inputsSha256"]==InputsSha&&Hash(Preimage)', '(string)measured["inputsSha256"]==InputsSha&&(string)measured["planSha256"]==PlanSha&&Hash(Preimage)')
replace('InputsSha==(string)receipt["inputsSha256"]&&Hash(Census)', 'InputsSha==(string)receipt["inputsSha256"]&&PlanSha==(string)receipt["planSha256"]&&PlanSha==(string)census["planSha256"]&&Hash(Census)')
replace('&&Read(path)==VisualText(target,n++),"BUILD_VISUAL_BYTE_WHITELIST");}', '''&&Read(path)==VisualText(target,n++),"BUILD_VISUAL_BYTE_WHITELIST");
                string mp=NewMesh(target);Need((string)row["meshPath"]==mp&&Hash(mp)==(string)row["meshSha256"]&&Hash(mp+".meta")== (string)row["meshMetaSha256"]&&AssetDatabase.AssetPathToGUID(mp)==(string)row["meshGuid"],"BUILD_DERIVED_MESH_PINS");
                var actual=AssetDatabase.LoadAssetAtPath<Mesh>(mp);ValidateMesh(target,actual);Need(actual.vertexCount==(int)row["meshVertices"]&&actual.triangles.Length/3==(int)row["meshTriangles"],"BUILD_DERIVED_MESH_COUNTS");}''')
replace('new[]{Helper,Helper+".meta",Inputs,Inputs+".meta",Receipt,', 'new[]{Helper,Helper+".meta",PreviousHelper,PreviousHelper+".meta",PreviousSourceArchive,Plan,Plan+".meta",Inputs,Inputs+".meta",Receipt,')
replace('new[]{NewVisual(t),NewVisual(t)+".meta"}', 'new[]{NewVisual(t),NewVisual(t)+".meta",NewMesh(t),NewMesh(t)+".meta"}')
# The old helper has not been compiled: keep its source fixed and resolve the
# foreach/outer local name collision in this separate successor.
replace('string guid=AssetDatabase.AssetPathToGUID(Runtime),after=MainText(Read(Preimage),guid,Hash(Runtime));Need(Regex.IsMatch(guid,"^[0-9a-f]{32}$")', 'string runtimeGuid=AssetDatabase.AssetPathToGUID(Runtime),after=MainText(Read(Preimage),runtimeGuid,Hash(Runtime));Need(Regex.IsMatch(runtimeGuid,"^[0-9a-f]{32}$")')
replace('["runtimeGuid"]=guid,["runtimeMetaSha256"]', '["runtimeGuid"]=runtimeGuid,["runtimeMetaSha256"]')
text = text.replace('devgame-s4-garage-ground078-v1', 'devgame-s4-garage-ground078-r2-v1')
text = text.replace('devgame-s4-garage-ground-preflight078-v1', 'devgame-s4-garage-ground-clip-preflight078-v1')
from contact_observability import add_contact_observability
text = add_contact_observability(text)
replace('static JObject LoadInputs(bool originalMain)', (D/'contact_review_methods.cs.txt').read_text()+'\n        static JObject LoadInputs(bool originalMain)')
replace('return input;\n        }', 'LoadContactReview();\n            return input;\n        }')
replace('["overlap"]=OverlapCensus(support,all)', '["overlap"]=ReviewContacts(target,OverlapCensus(support,all))')
replace('PreviousSourceArchive,Plan,Plan+".meta"', 'PreviousSourceArchive,ContactReview,ContactReview+".meta",ContactReference,Plan,Plan+".meta"')
out = D / 'S4GarageGroundClipRepair78.cs'
out.write_text(text)
print(out)
