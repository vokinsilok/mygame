using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
namespace DevGame.S4.WorldResourcesAuthoring
{
    public static class S4AttachWorldResources
    {
        const string Base="Assets/DevGame/S4/OriginalWorld/original-002";
        const string Input=Base+"/manifest-navigation-prepared.json",Output=Base+"/Resources/resources-001";
        const string InputSha="70bf8a68f5b73e4e2ecf4774c9aac2e8189ceade4f654c04aa17a9064c50ad3c";
        const string Entry="Assets/DevGame/S1/Scenes/Zastava.unity";
        static string Full(string p)=>Path.GetFullPath(Path.Combine(Application.dataPath,"..",p));
        static string Hash(string path){using(var h=SHA256.Create())using(var f=File.OpenRead(Full(path)))return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
        static Vector3 V(JToken p)=>new Vector3((float)p["x"],(float)p["y"],(float)p["z"]);
        static string Name(S4WorldResourceDefinition d)=>"S4Resource_"+d.Anchor.Replace('/','_');
        [MenuItem("DevGame/S4/World resources/CreateNew from prepared navigation")]
        public static void CreateNew()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("S4_RESOURCE_EDITOR_ONLY");
            if(Hash(Input)!=InputSha)throw new InvalidDataException("S4_RESOURCE_PREPARED_MANIFEST_PIN");
            if(Directory.Exists(Full(Output))||File.Exists(Full(Base+"/manifest-resources.json")))throw new InvalidOperationException("S4_RESOURCE_OUTPUT_ALREADY_EXISTS");
            for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("S4_RESOURCE_DIRTY_SCENE_HANDOFF");
            string entrySha=Hash(Entry);var entry=EditorSceneManager.OpenScene(Entry,OpenSceneMode.Single);
            var raw=File.ReadAllText(Full(Input));var manifest=JObject.Parse(raw);var surface=(JObject)manifest["Surface"];
            var catalog=new S4WorldResourceContent(Guid.Parse((string)surface["WorldId"]),raw);var tiles=(JArray)surface["Tiles"];var pins=(JArray)manifest["SourcePins"];
            var grouped=catalog.Sources.GroupBy(d=>TileId(d,surface)).OrderBy(g=>g.Key,StringComparer.Ordinal).ToArray();
            if(grouped.Length!=29)throw new InvalidDataException("S4_RESOURCE_29_TILE_PLAN_CHANGED");
            var placements=new Dictionary<string,Placement>(StringComparer.Ordinal);
            // Все51 опоры, объёмы ящиков, доступные подходы и visual reuse проверяются до первой записи.
            using(var probes=new ClearanceProbes())
            foreach(var group in grouped)
            {
                var tile=(JObject)tiles.Single(t=>(string)t["Id"]==group.Key);string collision=(string)tile["CollisionScene"],visual=(string)tile["VisualScene"];
                PinScene(pins,collision,true);PinScene(pins,visual,false);
                var c=EditorSceneManager.OpenScene(collision,OpenSceneMode.Additive);
                try
                {
                    CheckNavigationAbsent(c);Physics.SyncTransforms();var solids=Solids(c);
                    foreach(var d in group)
                    {
                        CheckNoMarker(c,d);var anchor=(JObject)manifest["Anchors"].Single(a=>(string)a["Id"]==d.Anchor);
                        var plan=Plan(c,d,anchor,surface,solids,probes,catalog.Sources,placements);placements.Add(d.Anchor,plan);
                        anchor["ResourcePlacement"]=new JObject{["inputManifestSha256"]=InputSha,["originalPosition"]=anchor["Position"].DeepClone(),["originalColliderId"]=(string)anchor["ColliderId"],
                            ["approachPosition"]=Point(plan.Approach),["ownedObstacleColliderIds"]=new JArray(plan.Obstacles),["clearance"]=plan.Clearance.DeepClone()};
                        if(!d.Water)anchor["Position"]=Point(plan.Position);anchor["ColliderId"]=plan.Support;anchor["SupportSlopeDegrees"]=plan.Slope;anchor["GeometricallyMeasured"]=true;
                    }
                }
                finally{SceneManager.SetActiveScene(entry);EditorSceneManager.CloseScene(c,true);}
                var v=EditorSceneManager.OpenScene(visual,OpenSceneMode.Additive);
                try
                {
                    foreach(var d in group)
                    {
                        if(v.GetRootGameObjects().Any(g=>g.name==Name(d)))throw new InvalidOperationException("S4_RESOURCE_VISUAL_ALREADY_EXISTS:"+d.Anchor);
                        var reuse=d.Water?WaterVisual(v,d):null;
                        if(placements[d.Anchor].Obstacles.Length>0&&reuse==null)throw new InvalidDataException("S4_RESOURCE_OWN_PUMP_VISUAL_MISSING:"+d.Anchor);
                    }
                }
                finally{SceneManager.SetActiveScene(entry);EditorSceneManager.CloseScene(v,true);}
            }
            // Runtime читает именно output Anchors; подпись marker пересчитывается после измеренного смещения.
            var measured=new S4WorldResourceContent(catalog.World,manifest.ToString());
            if(!catalog.Sources.Select(d=>d.Id).SequenceEqual(measured.Sources.Select(d=>d.Id)))throw new InvalidDataException("S4_RESOURCE_SOURCE_ID_CHANGED");
            catalog=measured;grouped=catalog.Sources.GroupBy(d=>TileId(d,surface)).OrderBy(g=>g.Key,StringComparer.Ordinal).ToArray();
            if(Hash(Input)!=InputSha)throw new InvalidDataException("S4_RESOURCE_INPUT_CHANGED_DURING_PREFLIGHT");
            Directory.CreateDirectory(Full(Output));AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var receipt=new JObject{["input"]=Input,["inputSha256"]=InputSha,["contentSignature"]=catalog.Signature,["status"]="BUILDING",["worldSeeded"]=false,["solidCollidersAdded"]=0};
            Write(Output+"/BUILDING.json",receipt);
            try
            {
                var wood=new Material(Shader.Find("Standard")){name="ResourceCrateWood",color=new Color(.29f,.23f,.16f)};wood.SetFloat("_Glossiness",.18f);AssetDatabase.CreateAsset(wood,Output+"/CrateWood.mat");
                var metal=new Material(Shader.Find("Standard")){name="ResourcePumpMetal",color=new Color(.18f,.32f,.33f)};metal.SetFloat("_Metallic",.6f);metal.SetFloat("_Glossiness",.24f);AssetDatabase.CreateAsset(metal,Output+"/PumpMetal.mat");
                var crates=Enumerable.Range(0,3).Select(l=>MakeMesh(false,l)).ToArray();var pumps=Enumerable.Range(0,3).Select(l=>MakeMesh(true,l)).ToArray();
                var rows=new JArray();
                foreach(var group in grouped)
                {
                    var tile=(JObject)tiles.Single(t=>(string)t["Id"]==group.Key);string collision=(string)tile["CollisionScene"],visual=(string)tile["VisualScene"];
                    PinScene(pins,collision,true);PinScene(pins,visual,false);
                    var c=EditorSceneManager.OpenScene(collision,OpenSceneMode.Additive);
                    try
                    {
                        CheckNavigationAbsent(c);SceneManager.SetActiveScene(c);var solids=Solids(c);
                        foreach(var d in group)
                        {
                            CheckNoMarker(c,d);var g=new GameObject(Name(d));g.transform.position=d.Position;g.layer=2;
                            var shape=g.AddComponent<BoxCollider>();shape.isTrigger=true;shape.center=new Vector3(0,.45f,0);shape.size=new Vector3(.9f,.9f,.9f);
                            var marker=g.AddComponent<S4WorldResourceMarker>();marker.Anchor=d.Anchor;marker.ContentSignature=catalog.Signature;
                            marker.OwnedObstacles=placements[d.Anchor].Obstacles.Select(id=>ExactCollider(solids,id)).ToArray();
                        }
                        if(!EditorSceneManager.SaveScene(c,collision,false))throw new IOException("S4_RESOURCE_COLLISION_SAVE");
                    }
                    finally{SceneManager.SetActiveScene(entry);EditorSceneManager.CloseScene(c,true);}
                    var v=EditorSceneManager.OpenScene(visual,OpenSceneMode.Additive);bool dirty=false;
                    try
                    {
                        SceneManager.SetActiveScene(v);
                        foreach(var d in group)
                        {
                            GameObject reuse=null;
                            if(d.Water)reuse=WaterVisual(v,d);
                            string path;
                            if(reuse!=null)path=Hierarchy(reuse.transform);
                            else
                            {
                                var g=new GameObject(Name(d));g.transform.position=d.Position;var forward=d.Forward;forward.y=0;if(forward.sqrMagnitude<.1f)throw new InvalidDataException("S4_RESOURCE_FORWARD");g.transform.rotation=Quaternion.LookRotation(forward,Vector3.up);g.isStatic=true;
                                var lods=new LOD[3];for(int i=0;i<3;i++){var child=new GameObject("LOD"+i);child.transform.SetParent(g.transform,false);child.isStatic=true;child.AddComponent<MeshFilter>().sharedMesh=d.Water?pumps[i]:crates[i];var renderer=child.AddComponent<MeshRenderer>();renderer.sharedMaterial=d.Water?metal:wood;lods[i]=new LOD(i==0?.55f:i==1?.18f:.035f,new Renderer[]{renderer});}
                                var lod=g.AddComponent<LODGroup>();lod.SetLODs(lods);lod.RecalculateBounds();path=Hierarchy(g.transform);dirty=true;
                            }
                            rows.Add(new JObject{["anchor"]=d.Anchor,["tile"]=group.Key,["collisionScene"]=collision,["marker"]=Name(d),["visualScene"]=visual,["visualObject"]=path,["reusedExistingVisual"]=reuse!=null,["position"]=Point(d.Position),["colliderId"]=placements[d.Anchor].Support,["slopeDegrees"]=placements[d.Anchor].Slope,["originalPosition"]=Point(placements[d.Anchor].Original),["originalColliderId"]=placements[d.Anchor].OriginalSupport,["clearance"]=placements[d.Anchor].Clearance.DeepClone(),["approachPosition"]=Point(placements[d.Anchor].Approach),["ownedObstacleColliderIds"]=new JArray(placements[d.Anchor].Obstacles)});
                        }
                        if(dirty&&!EditorSceneManager.SaveScene(v,visual,false))throw new IOException("S4_RESOURCE_VISUAL_SAVE");
                    }
                    finally{SceneManager.SetActiveScene(entry);EditorSceneManager.CloseScene(v,true);}
                    UpdatePin(pins,collision,null);UpdatePin(pins,visual,null);
                }
                AssetDatabase.SaveAssets();AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                foreach(string file in Directory.GetFiles(Full(Output)).Where(f=>f.EndsWith(".asset")||f.EndsWith(".asset.meta")||f.EndsWith(".mat")||f.EndsWith(".mat.meta")))UpdatePin(pins,Output+"/"+Path.GetFileName(file),"world-resource-generated-asset");
                foreach(var f in new[]{"Assets/DevGame/S1/Runtime/S4WorldResourceMarker.cs","Assets/DevGame/S1/Runtime/S4WorldResourceMarker.cs.meta"})UpdatePin(pins,f,"world-resource-code");
                if(Hash(Entry)!=entrySha)throw new InvalidOperationException("S4_RESOURCE_PROTECTED_ENTRY_CHANGED");
                manifest["RuntimeActivationApproved"]=false;manifest["ResourceProduction"]=new JObject{["signature"]=catalog.Signature,["objects"]=51,["queryOnly"]=true,["inputSha256"]=InputSha};
                // Catalog и995 готовых NavigationData/scene pins сохраняются; оставшиеся29 ещё не Ready.
                Write(Base+"/manifest-resources.json",manifest);
                receipt["status"]="RESOURCE_AUTHORING_COMPLETE_NAV29_PENDING_NOT_GAME_TESTED";receipt["sources"]=rows;receipt["outputManifest"]=Base+"/manifest-resources.json";receipt["outputSha256"]=Hash(Base+"/manifest-resources.json");
                receipt["origin"]="Собственные procedural crate/pump meshes/LOD/PBR; existing PotableWaterHandPump reused when exact anchor matches; no external files";
                Write(Output+"/RECEIPT.json",receipt);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);Debug.Log("S4_WORLD_RESOURCES_CREATED_51_NAV29_PENDING");
            }
            catch(Exception e){receipt["status"]="FAILED";receipt["error"]=e.ToString();Write(Output+"/FAILED.json",receipt);throw;}
        }
        public static void SurveySupport()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||Hash(Input)!=InputSha)throw new InvalidOperationException("S4_RESOURCE_SURVEY_INPUT");
            for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("S4_RESOURCE_SURVEY_DIRTY");
            var entry=EditorSceneManager.OpenScene(Entry,OpenSceneMode.Single);var raw=File.ReadAllText(Full(Input));var m=JObject.Parse(raw);var catalog=new S4WorldResourceContent(Guid.Parse((string)m["Surface"]["WorldId"]),raw);var rows=new JArray();
            foreach(var group in catalog.Sources.GroupBy(d=>TileId(d,(JObject)m["Surface"])))
            {
                string path=(string)m["Surface"]["Tiles"].Single(t=>(string)t["Id"]==group.Key)["CollisionScene"];PinScene((JArray)m["SourcePins"],path,true);var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);
                try{Physics.SyncTransforms();foreach(var d in group){var hits=S4PhysicsQuery.RaycastAll(scene.GetPhysicsScene(),d.Position+Vector3.up*2,Vector3.down,4,Physics.DefaultRaycastLayers).Where(h=>h.collider.gameObject.scene==scene).OrderBy(h=>h.distance);rows.Add(new JObject{{"anchor",d.Anchor},{"position",JObject.FromObject(new {x=d.Position.x,y=d.Position.y,z=d.Position.z})},{"expectedCollider",(string)m["Anchors"].Single(a=>(string)a["Id"]==d.Anchor)["ColliderId"]},{"hits",new JArray(hits.Select(h=>new JObject{{"collider",Hierarchy(h.collider.transform)+"/collider-"+Array.IndexOf(h.collider.GetComponents<Collider>(),h.collider)},{"pointY",h.point.y},{"distanceFromAnchor",Vector3.Distance(h.point,d.Position)},{"slope",Vector3.Angle(h.normal,Vector3.up)}}))}});}}
                finally{SceneManager.SetActiveScene(entry);EditorSceneManager.CloseScene(scene,true);}
            }
            string output=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../..","work/s4-integration/resource-support38-survey.json"));using(var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write))using(var w=new StreamWriter(f))w.Write(rows.ToString());Debug.Log("S4_RESOURCE_SUPPORT_SURVEY_51_NO_WRITES_TO_SCENES");
        }
        static string TileId(S4WorldResourceDefinition d,JObject surface)
        {var o=surface["Origin"];float size=(float)surface["TileMeters"];int x=Mathf.FloorToInt((d.Position.x-(float)o["x"])/size),z=Mathf.FloorToInt((d.Position.z-(float)o["y"])/size);if(x<0||x>=(int)surface["Columns"]||z<0||z>=(int)surface["Rows"])throw new InvalidDataException("S4_RESOURCE_TILE_BOUNDS");return "surface-"+x.ToString("00")+"-"+z.ToString("00");}
        static void PinScene(JArray pins,string path,bool collision)
        {if(!path.StartsWith(Base+"/Scenes/",StringComparison.Ordinal))throw new InvalidDataException("S4_RESOURCE_OWNED_SCENE_ONLY");var pin=(JObject)pins.Single(p=>(string)p["Path"]==path);if(Hash(path)!=(string)pin["Sha256"]||collision&&(string)pin["Role"]!="generated-collision-scene")throw new InvalidDataException("S4_RESOURCE_SCENE_PIN:"+path);}
        static void CheckNavigationAbsent(Scene scene)
        {var tile=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<S4SurfaceTileContent>(true)).Single();if(tile.Navigation!=null)throw new InvalidOperationException("S4_RESOURCE_TILE_ALREADY_BAKED:"+scene.path);}
        static void CheckNoMarker(Scene scene,S4WorldResourceDefinition d)
        {if(scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<S4WorldResourceMarker>(true)).Any(m=>m.Anchor==d.Anchor))throw new InvalidOperationException("S4_RESOURCE_MARKER_ALREADY_EXISTS:"+d.Anchor);}
        sealed class Placement
        {
            public Vector3 Original,Position,Approach;public float Slope;public string OriginalSupport,Support;public string[] Obstacles;public JObject Clearance;
        }
        static JObject Point(Vector3 p)=>new JObject{["x"]=p.x,["y"]=p.y,["z"]=p.z};
        static Collider[] Solids(Scene scene)=>scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Collider>(true))
            .Where(c=>c.enabled&&c.gameObject.activeInHierarchy&&!c.isTrigger).ToArray();
        static string ColliderId(Collider c)=>Hierarchy(c.transform)+"/collider-"+Array.IndexOf(c.GetComponents<Collider>(),c);
        static Collider ExactCollider(Collider[] solids,string id)
        {
            var found=solids.Where(c=>ColliderId(c)==id).ToArray();
            if(string.IsNullOrEmpty(id)||found.Length!=1)throw new InvalidDataException("S4_RESOURCE_EXACT_COLLIDER_MISSING_OR_AMBIGUOUS:"+id);
            return found[0];
        }
        static GameObject WaterVisual(Scene scene,S4WorldResourceDefinition d)=>scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true))
            .Where(t=>t.name=="PotableWaterHandPump"&&(t.position-d.Position).sqrMagnitude<.0001f&&t.GetComponentsInChildren<Renderer>().Length>0).Select(t=>t.gameObject).SingleOrDefault();
        static Collider[] OwnWaterObstacles(S4WorldResourceDefinition d,Collider[] solids)
        {
            // Эти два точных boxes созданы Decorate25 для данных water anchors и закреплены scene SHA.
            if(d.Anchor!="depot/water"&&d.Anchor!="station/water")return Array.Empty<Collider>();
            var c=ExactCollider(solids,"S4OwnedHubDecoration_"+d.Place+"/"+d.Place+"-water-pump/collider-0");
            if(!(c is BoxCollider box)||c.attachedRigidbody!=null||box.center.sqrMagnitude>.000001f||
                (box.size-new Vector3(.75f,1.4f,.85f)).sqrMagnitude>.000001f||
                (c.transform.position-d.Position-Vector3.up*.7f).sqrMagnitude>.00001f||
                (c.transform.lossyScale-Vector3.one).sqrMagnitude>.000001f||Quaternion.Angle(c.transform.rotation,Quaternion.identity)>.01f)
                throw new InvalidDataException("S4_RESOURCE_OWN_PUMP_GEOMETRY_CHANGED:"+d.Anchor);
            return new[]{c};
        }
        static bool Ground(Collider support,Vector3 near,out RaycastHit hit)=>support.Raycast(new Ray(near+Vector3.up*2,Vector3.down),out hit,4);
        static bool InsideTile(Vector3 p,float margin,S4WorldResourceDefinition d,JObject surface)
        {
            var o=surface["Origin"];float size=(float)surface["TileMeters"],ox=(float)o["x"],oz=(float)o["y"];
            int x=Mathf.FloorToInt((d.Position.x-ox)/size),z=Mathf.FloorToInt((d.Position.z-oz)/size);
            return p.x>=ox+x*size+margin&&p.x<=ox+(x+1)*size-margin&&p.z>=oz+z*size+margin&&p.z<=oz+(z+1)*size-margin;
        }
        // Только реальные исходные ground meshes: generated terrain/roads и конкретная исходная опора.
        // Roof/fence/decoration solids участвуют в clearance, но не становятся новой землёй.
        static Collider[] GroundSupports(Collider[] solids,Collider original,string tile)
        {
            var pool=new[]{original}.Concat(solids.Where(c=>ColliderId(c)==tile+"/terrain/collider-0"||ColliderId(c)==tile+"/roads/collider-0")).Distinct().ToArray();
            if(pool.GroupBy(ColliderId,StringComparer.Ordinal).Any(g=>g.Count()!=1))throw new InvalidDataException("S4_RESOURCE_AMBIGUOUS_GROUND_COLLIDER:"+tile);
            return pool;
        }
        static RaycastHit[] GroundAt(Collider[] ground,Vector3 near,float halfRange)
        {
            var hits=new List<RaycastHit>();var ray=new Ray(near+Vector3.up*halfRange,Vector3.down);
            foreach(var c in ground)if(c.Raycast(ray,out var h,halfRange*2))hits.Add(h);
            return hits.OrderBy(h=>Mathf.Abs(h.point.y-near.y)).ThenBy(h=>ColliderId(h.collider),StringComparer.Ordinal).ToArray();
        }
        static Placement Plan(Scene scene,S4WorldResourceDefinition d,JObject anchor,JObject surface,Collider[] solids,ClearanceProbes probes,
            IReadOnlyList<S4WorldResourceDefinition> sources,Dictionary<string,Placement> earlier)
        {
            string originalId=(string)anchor["ColliderId"];
            if((string)anchor["CollisionScene"]!=scene.path)throw new InvalidDataException("S4_RESOURCE_SUPPORT_SCENE_CHANGED:"+d.Anchor);
            var support=ExactCollider(solids,originalId);
            if(!Ground(support,d.Position,out var original)||Vector3.Distance(original.point,d.Position)>.25f||Vector3.Angle(original.normal,Vector3.up)>35)
                throw new InvalidDataException("S4_RESOURCE_MEASURED_SUPPORT_CHANGED:"+d.Anchor+":"+originalId);
            var ground=GroundSupports(solids,support,TileId(d,surface));var own=d.Water?OwnWaterObstacles(d,solids):Array.Empty<Collider>();
            var forward=d.Forward;forward.y=0;if(forward.sqrMagnitude<.1f)throw new InvalidDataException("S4_RESOURCE_FORWARD");var rotation=Quaternion.LookRotation(forward,Vector3.up);
            var starts=new List<Vector3>();
            for(int i=0;i<8;i++)
            {
                float angle=i*Mathf.PI/4;var near=d.Position+new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
                foreach(var h in GroundAt(ground,near,.75f))
                    if(InsideTile(h.point,.4f,d,surface)&&Vector3.Angle(h.normal,Vector3.up)<=35&&!probes.Blocked(probes.Person,h.point,Quaternion.identity,solids))
                    {starts.Add(h.point);break;}
            }
            if(starts.Count==0)throw new InvalidDataException("S4_RESOURCE_NO_GROUND_APPROACH_IN_ORIGINAL_ENVIRONMENT:"+d.Anchor);
            // Исходная точка +16 колец x16 направлений, <=16м; только эта незапечённая collision tile.
            int attempts=d.Water?1:257,noSupport=0,noFootprint=0,blockedCrate=0,nearSource=0,noApproach=0;
            for(int i=0;i<attempts;i++)
            {
                var near=d.Position;
                if(i>0){float angle=((i-1)%16)*Mathf.PI/8,radius=1+(i-1)/16;near+=rotation*new Vector3(Mathf.Sin(angle)*radius,0,Mathf.Cos(angle)*radius);}
                if(!InsideTile(near,.75f,d,surface)){noSupport++;continue;}
                var hits=d.Water?new[]{original}:GroundAt(ground,near,16);
                if(hits.Length==0){noSupport++;continue;}
                foreach(var hit in hits)
                {
                    var p=d.Water?d.Position:hit.point;float heightDifference=0,footprintSlope=0,crateDepth=0;
                    if(!d.Water)
                    {
                        if(Vector3.Angle(hit.normal,Vector3.up)>5||!Footprint(hit.collider,p,rotation,out heightDifference,out footprintSlope)){noFootprint++;continue;}
                        if(probes.Blocked(probes.Crate,p,rotation,solids)){blockedCrate++;continue;}
                        crateDepth=probes.MaximumDepth;
                    }
                    if(sources.Any(other=>other.Anchor!=d.Anchor&&Vector3.Distance(p,other.Position)<2)||earlier.Values.Any(other=>Vector3.Distance(p,other.Position)<2)){nearSource++;continue;}
                    if(!Approach(scene,d,surface,ground,starts,p,rotation,own,solids,probes,out var approach,out var approachEvidence)){noApproach++;continue;}
                    var evidence=new JObject{["candidateIndex"]=i,["candidateLimit"]=attempts,["maximumSearchRadiusMeters"]=d.Water?0:16,["displacementMeters"]=Vector3.Distance(p,d.Position),
                        ["originalSupportPoint"]=Point(original.point),["originalSupportSlopeDegrees"]=Vector3.Angle(original.normal,Vector3.up),["eligibleGroundColliderIds"]=new JArray(ground.Select(ColliderId)),["crateChecked"]=!d.Water,
                        ["crateBoxSizeMeters"]=Point(Vector3.one),["crateBoxBottomMeters"]=.04f,["maximumAcceptedPenetrationMeters"]=.003f,
                        ["crateMaximumPenetrationMeters"]=crateDepth,["footprintSamples"]=d.Water?0:9,["footprintMaximumHeightDifferenceMeters"]=heightDifference,["footprintMaximumSlopeDegrees"]=footprintSlope,
                        ["approach"]=approachEvidence};
                    return new Placement{Original=d.Position,OriginalSupport=originalId,Position=p,Approach=approach,Slope=Vector3.Angle(hit.normal,Vector3.up),Support=ColliderId(hit.collider),Obstacles=own.Select(ColliderId).ToArray(),Clearance=evidence};
                }
            }
            throw new InvalidDataException("S4_RESOURCE_NO_CLEAR_PLACEMENT_WITH_APPROACH:"+d.Anchor+":"+originalId+":attempts="+attempts+":maxRadius16m:noSupport="+noSupport+":noFootprint="+noFootprint+":blockedCrate="+blockedCrate+":nearSource="+nearSource+":noApproach="+noApproach);
        }
        static bool Footprint(Collider support,Vector3 p,Quaternion rotation,out float heightDifference,out float slope)
        {
            heightDifference=0;slope=0;
            for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
            {
                if(!Ground(support,p+rotation*new Vector3(x*.45f,0,z*.45f),out var h))return false;
                heightDifference=Mathf.Max(heightDifference,Mathf.Abs(h.point.y-p.y));slope=Mathf.Max(slope,Vector3.Angle(h.normal,Vector3.up));
                if(slope>5||heightDifference>.05f)return false;
            }
            return true;
        }
        static bool Approach(Scene scene,S4WorldResourceDefinition d,JObject surface,Collider[] ground,List<Vector3> starts,Vector3 p,Quaternion rotation,Collider[] own,Collider[] solids,ClearanceProbes probes,out Vector3 approach,out JObject evidence)
        {
            for(int ring=0;ring<2;ring++)for(int i=0;i<8;i++)
            {
                float angle=i*Mathf.PI/4;var near=p+rotation*new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*(1.35f+ring*.5f);
                foreach(var h in GroundAt(ground,near,.75f))
                {
                    if(!InsideTile(near,.4f,d,surface)||Vector3.Angle(h.normal,Vector3.up)>35||probes.Blocked(probes.Person,h.point,Quaternion.identity,solids))continue;
                    float depth=probes.MaximumDepth;var eye=h.point+Vector3.up*1.6f;var delta=p+Vector3.up*.5f-eye;
                    var hits=S4PhysicsQuery.RaycastAll(scene.GetPhysicsScene(),eye,delta.normalized,delta.magnitude,Physics.AllLayers).Where(hit=>hit.collider.gameObject.scene==scene).ToArray();
                    if(hits.Any(hit=>!own.Contains(hit.collider)))continue;
                    foreach(var start in starts.OrderBy(q=>(q-h.point).sqrMagnitude))
                    {
                        if(new Vector2(start.x-p.x,start.z-p.z).sqrMagnitude<.81f)continue;
                        if(!GroundRoute(d,surface,ground,start,h.point,p,solids,probes,out var route,out float maxRise,out float maxSlope,out float maxDepth))continue;
                        approach=h.point;evidence=new JObject{["position"]=Point(approach),["supportSlopeDegrees"]=Vector3.Angle(h.normal,Vector3.up),["capsuleRadiusMeters"]=.35f,["capsuleHeightMeters"]=1.8f,
                            ["capsuleBottomMeters"]=.08f,["maximumPenetrationMeters"]=depth,["eyePosition"]=Point(eye),["lineLengthMeters"]=delta.magnitude,["ownedObstacleHits"]=hits.Length,["otherObstacleHits"]=0,
                            ["groundRouteFromOriginalEnvironment"]=route,["routeSampleSpacingMeters"]=.25f,["routeMaximumAcceptedStepMeters"]=.25f,["routeMaximumStepMeters"]=maxRise,["routeMaximumSlopeDegrees"]=maxSlope,["routeMaximumPenetrationMeters"]=maxDepth};return true;
                    }
                }
            }
            approach=default;evidence=null;return false;
        }
        static bool GroundRoute(S4WorldResourceDefinition d,JObject surface,Collider[] ground,Vector3 start,Vector3 end,Vector3 crate,Collider[] solids,ClearanceProbes probes,
            out JArray route,out float maxRise,out float maxSlope,out float maxDepth)
        {
            route=new JArray{new JObject{["position"]=Point(start),["originalEnvironment"]=true}};maxRise=0;maxSlope=0;maxDepth=0;
            int steps=Mathf.CeilToInt(Vector2.Distance(new Vector2(start.x,start.z),new Vector2(end.x,end.z))/.25f);
            if(steps>80)return false;var previous=start;
            for(int i=1;i<=Mathf.Max(1,steps);i++)
            {
                var near=Vector3.Lerp(start,end,(float)i/Mathf.Max(1,steps));near.y=previous.y;bool found=false;
                foreach(var h in GroundAt(ground,near,.25f))
                {
                    float slope=Vector3.Angle(h.normal,Vector3.up),rise=Mathf.Abs(h.point.y-previous.y);
                    if(slope>35||rise>.25f||!InsideTile(h.point,.4f,d,surface)||
                        new Vector2(h.point.x-crate.x,h.point.z-crate.z).sqrMagnitude<.81f||probes.Blocked(probes.Person,h.point,Quaternion.identity,solids))continue;
                    maxRise=Mathf.Max(maxRise,rise);maxSlope=Mathf.Max(maxSlope,slope);maxDepth=Mathf.Max(maxDepth,probes.MaximumDepth);previous=h.point;route.Add(new JObject{["position"]=Point(previous),["colliderId"]=ColliderId(h.collider),["slopeDegrees"]=slope,["stepMeters"]=rise,["penetrationMeters"]=probes.MaximumDepth});found=true;break;
                }
                if(!found)return false;
            }
            return Vector3.Distance(previous,end)<.05f;
        }
        sealed class ClearanceProbes:IDisposable
        {
            readonly Scene scratch;public readonly BoxCollider Crate;public readonly CapsuleCollider Person;public float MaximumDepth{get;private set;}
            public ClearanceProbes()
            {
                scratch=EditorSceneManager.NewPreviewScene();var a=Probe("S4ResourceCrateClearance");var b=Probe("S4ResourceStandingClearance");
                Crate=a.AddComponent<BoxCollider>();Crate.center=new Vector3(0,.54f,0);Crate.size=new Vector3(1,1,1);
                Person=b.AddComponent<CapsuleCollider>();Person.radius=.35f;Person.height=1.8f;Person.center=new Vector3(0,.98f,0);
            }
            GameObject Probe(string name){var g=new GameObject(name){hideFlags=HideFlags.HideAndDontSave};SceneManager.MoveGameObjectToScene(g,scratch);return g;}
            public bool Blocked(Collider probe,Vector3 position,Quaternion rotation,Collider[] solids)
            {
                var box=probe as BoxCollider;Vector3 center=position+rotation*(box!=null?box.center:Person.center);
                var bounds=new Bounds(center,box!=null?new Vector3(1.42f,1,1.42f):new Vector3(.7f,1.8f,.7f));
                MaximumDepth=0;
                foreach(var other in solids)
                    if(bounds.Intersects(other.bounds)&&Physics.ComputePenetration(probe,position,rotation,other,other.transform.position,other.transform.rotation,out _,out float depth))
                    {MaximumDepth=Mathf.Max(MaximumDepth,depth);if(depth>.003f)return true;}
                return false;
            }
            public void Dispose(){EditorSceneManager.ClosePreviewScene(scratch);}
        }
        static string Hierarchy(Transform t)=>t.parent==null?t.name:Hierarchy(t.parent)+"/"+t.name;
        static void UpdatePin(JArray pins,string path,string role)
        {var p=pins.OfType<JObject>().SingleOrDefault(p=>(string)p["Path"]==path);if(p==null){p=new JObject{["Path"]=path,["Role"]=role??"world-resource-generated-asset",["EngineVersion"]=Application.unityVersion};pins.Add(p);}p["Sha256"]=Hash(path);p["Guid"]=path.EndsWith(".meta")?"":AssetDatabase.AssetPathToGUID(path);}
        static void Write(string path,JObject value)=>File.WriteAllText(Full(path),value.ToString(Newtonsoft.Json.Formatting.Indented)+"\n");
        static Mesh MakeMesh(bool water,int lod)
        {
            var parts=new List<CombineInstance>();var unit=Cube();Action<Vector3,Vector3> box=(p,s)=>parts.Add(new CombineInstance{mesh=unit,transform=Matrix4x4.TRS(p,Quaternion.identity,s)});
            if(water){box(new Vector3(0,.035f,0),new Vector3(.45f,.07f,.45f));box(new Vector3(0,.57f,0),new Vector3(.13f,1.07f,.13f));if(lod<2)box(new Vector3(.15f,.92f,0),new Vector3(.35f,.08f,.1f));if(lod==0)box(new Vector3(-.13f,1.14f,0),new Vector3(.43f,.06f,.07f));}
            else{box(new Vector3(0,.36f,0),new Vector3(.76f,.68f,.64f));if(lod<2){box(new Vector3(0,.72f,0),new Vector3(.80f,.07f,.68f));box(new Vector3(0,.035f,0),new Vector3(.80f,.07f,.68f));}if(lod==0)for(int side=-1;side<=1;side+=2)for(int i=0;i<2;i++)box(new Vector3(side*.405f,.19f+i*.34f,0),new Vector3(.045f,.10f,.68f));}
            var mesh=new Mesh{name=(water?"Pump":"Crate")+"_LOD"+lod};mesh.CombineMeshes(parts.ToArray(),true,true);mesh.RecalculateBounds();Object.DestroyImmediate(unit);AssetDatabase.CreateAsset(mesh,Output+"/"+mesh.name+".asset");return mesh;
        }
        static Mesh Cube()
        {
            var corners=new[]{new Vector3(-.5f,-.5f,-.5f),new Vector3(.5f,-.5f,-.5f),new Vector3(.5f,.5f,-.5f),new Vector3(-.5f,.5f,-.5f),new Vector3(-.5f,-.5f,.5f),new Vector3(.5f,-.5f,.5f),new Vector3(.5f,.5f,.5f),new Vector3(-.5f,.5f,.5f)};
            int[][] faces={new[]{0,3,2,1},new[]{4,5,6,7},new[]{0,4,7,3},new[]{1,2,6,5},new[]{0,1,5,4},new[]{3,7,6,2}};
            var vertices=new List<Vector3>();var uv=new List<Vector2>();var tris=new List<int>();
            foreach(var face in faces){int start=vertices.Count;vertices.AddRange(face.Select(i=>corners[i]));uv.AddRange(new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right});tris.AddRange(new[]{start,start+1,start+2,start,start+2,start+3});}
            var m=new Mesh();m.SetVertices(vertices);m.SetUVs(0,uv);m.SetTriangles(tris,0);m.RecalculateNormals();m.RecalculateBounds();return m;
        }
    }
}
