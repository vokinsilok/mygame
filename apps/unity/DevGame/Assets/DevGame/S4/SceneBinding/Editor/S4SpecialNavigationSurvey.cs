using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DevGame.S1;
using DevGame.S4.WorldContent;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using static DevGame.S4.SceneAuthoring.S4SceneAuthoringShared;

namespace DevGame.S4.SceneAuthoring
{
    public static partial class S4SceneBindingsCreateNew
    {
        const string SurveyRuntimeSha45="a9c17faf057db826f3fb40bd29a9b1e419fee16c177999e3b6aa24d634e141ab";
        const string SurveyFullSha45="7627228898124c0d6978d1b68f3d9d15db0ed2aeff347e284392a2910c681626";
        // Только диагностика. Не вызывает CreateNew/Begin/Save, не меняет готовность или PathComplete gate.
        [MenuItem("DevGame/S4/Scene/Survey special navigation45 readonly")]
        public static void SurveySpecialNavigation45()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode,"S4_SPECIAL_SURVEY_EDITOR_ONLY");
            for(int i=0;i<SceneManager.sceneCount;i++)Require(!SceneManager.GetSceneAt(i).isDirty,"S4_SPECIAL_SURVEY_DIRTY_SCENE");
            string reportPath=Path.Combine(Repo,"work/s4-integration/special-nav-fix45/diagnostic-45.json");
            Require(Directory.Exists(Path.GetDirectoryName(reportPath))&&!File.Exists(reportPath),"S4_SPECIAL_SURVEY_NEW_REPORT_ONLY");
            ContractPins();Pin(Full(RuntimeManifest),SurveyRuntimeSha45);Pin(Full(Root+"/manifest-navigable.json"),SurveyFullSha45);
            Pin(Full(SourceScene),SourceSha);Pin(Full(SceneTarget),StubSha);GuardNoOtherNavigation();
            var runtime=Read(RuntimeManifest);Require(runtime.EvidenceManifest==Root+"/manifest-navigable.json"&&runtime.EvidenceManifestSha256==SurveyFullSha45,"S4_SPECIAL_SURVEY_EVIDENCE");
            var full=Read(runtime.EvidenceManifest);var savedPins=evidencePins;var setup=EditorSceneManager.GetSceneManagerSetup();
            var observed=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(string path in new[]{RuntimeManifest,runtime.EvidenceManifest,SourceScene,SceneTarget})observed.Add(path,Hash(Full(path)));
            var services=new JArray();var report=new JObject{{"schema","devgame-s4-special-nav-diagnostic-v1"},{"scope","READONLY_MEASUREMENTS_NOT_ACCEPTANCE"},
                {"runtimeManifest",RuntimeManifest},{"runtimeSha256",SurveyRuntimeSha45},{"fullManifest",runtime.EvidenceManifest},{"fullSha256",SurveyFullSha45},{"services",services}};
            try
            {
                evidencePins=full.SourcePins.ToDictionary(p=>p.Path,StringComparer.Ordinal);
                foreach(string path in new[]{SpecialServices+"/service-bindings.json",SpecialServices+"/RECEIPT.json",full.NavigationSourceCatalog})ObserveSpecial45(path,observed);
                Require(full.NavigationSourceCatalog==SpecialServices+"/navigation-source-catalog.json","S4_SPECIAL_SURVEY_CATALOG");
                Pin(Full(full.NavigationSourceCatalog),full.NavigationSourceCatalogSha256);
                var bindings=JObject.Parse(File.ReadAllText(Full(SpecialServices+"/service-bindings.json")));
                Require((string)bindings["world"]==S4SceneAuthoringShared.World&&(string)bindings["revision"]==runtime.Revision&&((JArray)bindings["stations"]).Count==2,"S4_SPECIAL_SURVEY_BINDINGS");
                report["authoringReceipt"]=JObject.Parse(File.ReadAllText(Full(SpecialServices+"/RECEIPT.json")));
                var catalog=JObject.Parse(File.ReadAllText(Full(full.NavigationSourceCatalog)));
                // Сохранённый stub — безопасная пустая entry; S3 и owned outputs не сохраняются.
                EditorSceneManager.OpenScene(SceneTarget,OpenSceneMode.Single);
                foreach(JObject entry in (JArray)bindings["stations"])
                {
                    var row=new JObject{{"id",entry["id"]},{"binding",entry.DeepClone()}};services.Add(row);
                    try{MeasureSpecial45(runtime,entry,catalog,row,observed);}catch(Exception e){row["measurementError"]=e.ToString();}
                }
                report["status"]="DIAGNOSTIC_COMPLETE_NO_GEOMETRY_OR_NAV_WRITES";
            }
            catch(Exception e){report["status"]="DIAGNOSTIC_FAILED_NO_GEOMETRY_OR_NAV_WRITES";report["error"]=e.ToString();}
            finally
            {
                evidencePins=savedPins;GuardNoOtherNavigation();
                if(setup.Length>0&&setup.All(s=>!string.IsNullOrEmpty(s.path)))EditorSceneManager.RestoreSceneManagerSetup(setup);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                foreach(var item in observed)Pin(Full(item.Key),item.Value);
            }
            report["protectedAndObservedFiles"]=new JArray(observed.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new JObject{{"path",p.Key},{"beforeAndAfterSha256",p.Value}}));
            using(var file=new FileStream(reportPath,FileMode.CreateNew,FileAccess.Write))using(var writer=new StreamWriter(file))writer.Write(report.ToString());
            Debug.Log("S4_SPECIAL_NAV_DIAGNOSTIC45_WRITTEN:"+reportPath+":services="+services.Count+":NOT_PATH_ACCEPTANCE");
        }
        static void ObserveSpecial45(string path,Dictionary<string,string> observed)
        {
            PinProduced(path);string current=Hash(Full(path));
            if(observed.TryGetValue(path,out string before))Require(before==current,"S4_SPECIAL_SURVEY_INPUT_DRIFT:"+path);else observed.Add(path,current);
            if(File.Exists(Full(path+".meta")))
            {
                string meta=Hash(Full(path+".meta"));
                if(observed.TryGetValue(path+".meta",out string old))Require(old==meta,"S4_SPECIAL_SURVEY_META_DRIFT");else observed.Add(path+".meta",meta);
            }
        }
        static JObject SpecialPoint45(Vector3 p)=>new JObject{{"x",p.x},{"y",p.y},{"z",p.z}};
        static string SpecialHierarchy45(Transform t)=>t.parent==null?t.name:SpecialHierarchy45(t.parent)+"/"+t.name;
        static string SpecialCollider45(Collider c)=>SpecialHierarchy45(c.transform)+"/collider-"+Array.IndexOf(c.GetComponents<Collider>(),c);
        static JObject SpecialSample45(Vector3 point,float radius)
        {
            bool found=NavMesh.SamplePosition(point,out var hit,radius,NavMesh.AllAreas);
            var result=new JObject{{"radius",radius},{"found",found}};
            if(found){result["point"]=SpecialPoint45(hit.position);result["delta"]=SpecialPoint45(hit.position-point);result["distance"]=Vector3.Distance(point,hit.position);result["mask"]=hit.mask;
                if(NavMesh.FindClosestEdge(hit.position,out var edge,NavMesh.AllAreas))result["closestEdge"]=new JObject{{"point",SpecialPoint45(edge.position)},{"normal",SpecialPoint45(edge.normal)},{"distance",edge.distance}};}
            return result;
        }
        static JObject SpecialPath45(Vector3 from,Vector3 to,float fromRadius,float toRadius,bool agentFilter=false)
        {
            var filter=new NavMeshQueryFilter{agentTypeID=0,areaMask=NavMesh.AllAreas};
            NavMeshHit start,end;
            bool a=agentFilter?NavMesh.SamplePosition(from,out start,fromRadius,filter):NavMesh.SamplePosition(from,out start,fromRadius,NavMesh.AllAreas);
            bool b=agentFilter?NavMesh.SamplePosition(to,out end,toRadius,filter):NavMesh.SamplePosition(to,out end,toRadius,NavMesh.AllAreas);
            var result=new JObject{{"from",SpecialPoint45(from)},{"to",SpecialPoint45(to)},{"fromRadius",fromRadius},{"toRadius",toRadius},{"fromFound",a},{"toFound",b},{"explicitAgent0",agentFilter}};
            if(!a||!b)return result;
            var path=new NavMeshPath();bool calculated=agentFilter?NavMesh.CalculatePath(start.position,end.position,filter,path):NavMesh.CalculatePath(start.position,end.position,NavMesh.AllAreas,path);
            result["sampledFrom"]=SpecialPoint45(start.position);result["sampledTo"]=SpecialPoint45(end.position);result["fromSampleDistance"]=Vector3.Distance(from,start.position);result["toSampleDistance"]=Vector3.Distance(to,end.position);result["calculated"]=calculated;result["status"]=path.status.ToString();result["corners"]=new JArray(path.corners.Select(SpecialPoint45));
            bool blocked=NavMesh.Raycast(start.position,end.position,out var obstruction,NavMesh.AllAreas);result["navRayBlocked"]=blocked;
            if(blocked)result["navRayHit"]=new JObject{{"point",SpecialPoint45(obstruction.position)},{"normal",SpecialPoint45(obstruction.normal)},{"distance",obstruction.distance},{"mask",obstruction.mask}};
            return result;
        }
        static JObject SpecialProbe45(string name,Vector3 p,Collider[] colliders)
        {
            var hits=new List<JObject>();var ray=new Ray(p+Vector3.up*3,Vector3.down);
            foreach(var c in colliders)if(c.Raycast(ray,out var h,6))hits.Add(new JObject{{"collider",SpecialCollider45(c)},{"scene",c.gameObject.scene.path},{"point",SpecialPoint45(h.point)},{"normal",SpecialPoint45(h.normal)},{"slopeDegrees",Vector3.Angle(h.normal,Vector3.up)},{"rayDistance",h.distance}});
            return new JObject{{"name",name},{"requested",SpecialPoint45(p)},{"navSamples",new JArray(new[]{.05f,.25f,.5f,1f,2f}.Select(r=>SpecialSample45(p,r)))},{"physicalHits",new JArray(hits.OrderBy(h=>(float)h["rayDistance"]))}};
        }
        static JObject SpecialBox45(BoxCollider box,JArray sources)
        {
            var top=new JArray();foreach(float x in new[]{-1f,1f})foreach(float z in new[]{-1f,1f})top.Add(SpecialPoint45(box.transform.TransformPoint(box.center+new Vector3(x*box.size.x/2,box.size.y/2,z*box.size.z/2))));
            var matches=sources.OfType<JObject>().Where(s=>(string)s["Shape"]=="Box"&&Vector3.Distance(SpecialVector45(s["Position"]),box.transform.position)<.002f&&
                Vector3.Distance(SpecialVector45(s["Size"]),box.size)<.002f&&Vector3.Distance(SpecialVector45(s["Center"]),box.center)<.002f&&Vector3.Distance(SpecialVector45(s["Scale"]),box.transform.lossyScale)<.002f&&Quaternion.Angle(SpecialRotation45(s["Rotation"]),box.transform.rotation)<.01f).Select(s=>(string)s["Id"]).ToArray();
            return new JObject{{"collider",SpecialCollider45(box)},{"globalObjectId",GlobalObjectId.GetGlobalObjectIdSlow(box).ToString()},{"scene",box.gameObject.scene.path},
                {"position",SpecialPoint45(box.transform.position)},{"rotation",JObject.FromObject(new{x=box.transform.rotation.x,y=box.transform.rotation.y,z=box.transform.rotation.z,w=box.transform.rotation.w})},
                {"size",SpecialPoint45(box.size)},{"center",SpecialPoint45(box.center)},{"lossyScale",SpecialPoint45(box.transform.lossyScale)},{"forward",SpecialPoint45(box.transform.forward)},{"up",SpecialPoint45(box.transform.up)},
                {"topCorners",top},{"catalogGeometryMatchIds",new JArray(matches)}};
        }
        static Vector3 SpecialVector45(JToken p)=>new Vector3((float)p["x"],(float)p["y"],(float)p["z"]);
        static Quaternion SpecialRotation45(JToken p)=>new Quaternion((float)p["x"],(float)p["y"],(float)p["z"],(float)p["w"]);
        static void MeasureSpecial45(S4OriginalWorldManifest m,JObject binding,JObject catalog,JObject row,Dictionary<string,string> observed)
        {
            var station=Position(binding["station"].ToObject<S4VehiclePose>());var shore=SpecialVector45(binding["shore"]);var tile=Tile(m,station);
            row["tile"]=tile.Id;var nearby=m.Surface.Tiles.Where(t=>Mathf.Abs(t.X-tile.X)<=1&&Mathf.Abs(t.Z-tile.Z)<=1).ToArray();
            foreach(var t in nearby){ObserveSpecial45(t.CollisionScene,observed);ObserveSpecial45(Root+"/NavigationData/"+t.Id+".asset",observed);}ObserveSpecial45(tile.VisualScene,observed);
            var sourceRow=(JObject)((JArray)catalog["Tiles"]).Single(t=>(string)t["Id"]==tile.Id);string sourcePath=(string)sourceRow["SourcePath"];
            ObserveSpecial45(sourcePath,observed);Pin(Full(sourcePath),(string)sourceRow["Sha256"]);var sources=(JArray)JObject.Parse(File.ReadAllText(Full(sourcePath)))["Sources"];
            row["sourceBundle"]=sourceRow.DeepClone();row["specialCatalogSources"]=new JArray(sources.Where(s=>((string)s["Id"]).StartsWith("special/",StringComparison.Ordinal)).Select(s=>s.DeepClone()));
            string production=Path.Combine(Repo,"work/s4-integration/navigation-production/"+tile.Id+".json");
            if(File.Exists(production))row["navigationProductionReceipt"]=new JObject{{"sha256",Hash(production)},{"receipt",JObject.Parse(File.ReadAllText(production))}};
            using(var collision=new CollisionLease(m,station))using(var navigation=new NavigationLease(m,station))
            {
                row["registeredNavigation"]=new JArray(nearby.Select(t=>{string path=Root+"/NavigationData/"+t.Id+".asset";var data=AssetDatabase.LoadAssetAtPath<NavMeshData>(path);return new JObject{{"tile",t.Id},{"path",path},{"sha256",Hash(Full(path))},{"serializedAgentTypeID",new SerializedObject(data).FindProperty("m_AgentTypeID")?.intValue},{"queryAgentTypeID",0},{"sourceBoundsCenter",SpecialPoint45(data.sourceBounds.center)},{"sourceBoundsSize",SpecialPoint45(data.sourceBounds.size)},{"registrationPosition",SpecialPoint45(Vector3.zero)},{"registrationRotation","identity"}};}));
                var marker=collision.Colliders.Select(c=>c.gameObject.scene).Distinct().Where(s=>s.path==tile.CollisionScene).SelectMany(Components<S4SurfaceTileContent>).Single();
                row["serializedTileNavigation"]=new JObject{{"path",AssetDatabase.GetAssetPath(marker.Navigation)},{"position",SpecialPoint45(marker.NavigationPosition)},{"rotation",JObject.FromObject(new{x=marker.NavigationRotation.x,y=marker.NavigationRotation.y,z=marker.NavigationRotation.z,w=marker.NavigationRotation.w})}};
                var owned=collision.Colliders.OfType<BoxCollider>().Where(c=>c.gameObject.scene.path==tile.CollisionScene&&c.GetComponentInParent<S4ShelterStructure>()?.StructureId=="s4-special-service:"+tile.Id).ToArray();
                row["actualOwnedBoxes"]=new JArray(owned.Select(c=>SpecialBox45(c,sources)));
                var deck=owned.Single(c=>c.name==((string)binding["category"]=="Boat"?"DockDeck":"MeasuredHelipad"));var ramp=owned.Single(c=>c.name=="WalkRamp");
                Vector3 deckTop=deck.transform.TransformPoint(deck.center+Vector3.up*deck.size.y/2);
                Vector3 intendedTo=(string)binding["category"]=="Boat"?deck.transform.TransformPoint(deck.center+new Vector3(0,deck.size.y/2,-deck.size.z/2+.5f)):new Vector3(shore.x,deckTop.y,shore.z)+deck.transform.forward*3;
                Vector3 rampA=ramp.transform.TransformPoint(ramp.center+new Vector3(0,ramp.size.y/2,-ramp.size.z/2)),rampB=ramp.transform.TransformPoint(ramp.center+new Vector3(0,ramp.size.y/2,ramp.size.z/2));
                row["rampAlignment"]=new JObject{{"intendedFrom",SpecialPoint45(shore)},{"intendedTo",SpecialPoint45(intendedTo)},{"actualTopFaceFrom",SpecialPoint45(rampA)},{"actualTopFaceTo",SpecialPoint45(rampB)},
                    {"angleFromIntendedDegrees",Vector3.Angle(intendedTo-shore,ramp.transform.forward)},{"slopeDegrees",Vector3.Angle(ramp.transform.up,Vector3.up)},
                    {"nominalTopLineMidpointDelta",SpecialPoint45(ramp.transform.TransformPoint(ramp.center+Vector3.up*ramp.size.y/2)-(shore+intendedTo)/2)}};
                row["exactReadSpecialStationsForward"]=SpecialPath45(shore,station,1,.5f);row["reverse"]=SpecialPath45(station,shore,.5f,1);row["explicitAgent0Comparison"]=SpecialPath45(shore,station,1,.5f,true);
                var probes=new JArray();row["probes"]=probes;
                foreach(var p in new[]{new KeyValuePair<string,Vector3>("shore",shore),new KeyValuePair<string,Vector3>("ramp_actual_from",rampA),new KeyValuePair<string,Vector3>("ramp_actual_to",rampB),new KeyValuePair<string,Vector3>("ramp_intended_to",intendedTo),new KeyValuePair<string,Vector3>("deck_center_top",deckTop),new KeyValuePair<string,Vector3>("station",station)})probes.Add(SpecialProbe45(p.Key,p.Value,collision.Colliders));
                var route=new[]{shore,intendedTo,deckTop,station};var segments=new JArray();row["sampledCorridor"]=segments;
                for(int part=0;part<route.Length-1;part++)
                {
                    int steps=Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(route[part],route[part+1])/.25f),1,128);var samples=new JArray();segments.Add(new JObject{{"segment",part},{"samples",samples}});Vector3 previous=route[part];
                    for(int i=0;i<=steps;i++){var p=Vector3.Lerp(route[part],route[part+1],(float)i/steps);var sample=SpecialProbe45(part+":"+i,p,collision.Colliders);if(i>0)sample["pathFromPrevious"]=SpecialPath45(previous,p,.5f,.5f);samples.Add(sample);previous=p;}
                }
                var bounds=new Bounds(shore,Vector3.zero);foreach(var p in route)bounds.Encapsulate(p);bounds.Expand(new Vector3(8,6,8));var triangles=NavMesh.CalculateTriangulation();var local=new JArray();int count=0;
                for(int i=0;i<triangles.indices.Length;i+=3)
                {
                    var a=triangles.vertices[triangles.indices[i]];var b=triangles.vertices[triangles.indices[i+1]];var c=triangles.vertices[triangles.indices[i+2]];var tb=new Bounds(a,Vector3.zero);tb.Encapsulate(b);tb.Encapsulate(c);
                    if(!tb.Intersects(bounds))continue;count++;if(local.Count<2048)local.Add(new JObject{{"area",triangles.areas[i/3]},{"a",SpecialPoint45(a)},{"b",SpecialPoint45(b)},{"c",SpecialPoint45(c)}});
                }
                row["localNavTriangles"]=new JObject{{"totalIntersecting",count},{"truncated",count>2048},{"triangles",local}};
            }
        }
    }
}
