using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DevGame.S1;
using DevGame.S4.WorldContent;
using DevGame.S4.ContentAuthoring;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
using static DevGame.S4.SceneAuthoring.S4SceneAuthoringShared;

namespace DevGame.S4.SceneAuthoring
{
    public static partial class S4SceneBindingsCreateNew
    {
        const string RuntimeManifest=Root+"/Repairs/special-nav-046/manifest-runtime.json";
        static Dictionary<string,S4WorldSourcePin> evidencePins;
        static readonly string[] DenPlaces={"farm","sawmill","quarry","rail-crossing","pump","warehouses","substation","water-tower","checkpoint","relay","laboratory","camp","chapel","factory","village","ravine"};
        [MenuItem("DevGame/S4/Scene/3 CreateNew derivative scene bindings")]
        public static void CreateNew()
        {
            ContractPins();
            Require(!Directory.Exists(Full(SceneOutput)),"S4_SCENE_OUTPUT_EXISTS");Pin(Full(SourceScene),SourceSha);Pin(Full(SceneTarget),StubSha);
            string manifestSha=Environment.GetEnvironmentVariable("DEVGAME_S4_RUNTIME_MANIFEST_SHA256");Require(manifestSha!=null&&manifestSha.Length==64,"S4_SCENE_EXPLICIT_RUNTIME_SHA_REQUIRED");Pin(Full(RuntimeManifest),manifestSha);
            var manifest=Read(RuntimeManifest);Require(File.Exists(Full(Root+"/manifest-decorated.json")),"S4_SCENE_DECORATION_REQUIRED");
            Require(!string.IsNullOrEmpty(manifest.EvidenceManifest)&&!string.IsNullOrEmpty(manifest.EvidenceManifestSha256),"S4_SCENE_RUNTIME_EVIDENCE_REFERENCE");Pin(Full(manifest.EvidenceManifest),manifest.EvidenceManifestSha256);
            var evidence=Read(manifest.EvidenceManifest);evidencePins=evidence.SourcePins.ToDictionary(p=>p.Path,StringComparer.Ordinal);
            Require(evidence.NavigationSourceCatalog==Root+"/Repairs/special-nav-046/navigation-source-catalog.json","S4_SCENE_NAVIGATION_DECORATION_INPUT");Pin(Full(evidence.NavigationSourceCatalog),evidence.NavigationSourceCatalogSha256);
            var roles=S4ActorVehicleCreateNew.ReadPopulationBindings();var vehicles=S4ActorVehicleCreateNew.ReadVehicleBindings();Require(roles.Length==16&&vehicles.Length==9,"S4_SCENE_BINDER_MATRIX25");
            Require(manifest.BuildScenes.Contains(SceneTarget),"S4_SCENE_MANIFEST_BUILD_SCENE");
            var scratch=Begin(SceneOutput);Scene derivative=default;var receipt=new JObject{{"schema","devgame-s4-scene-bindings-v1"},{"world",S4SceneAuthoringShared.World},{"manifest",RuntimeManifest},{"manifestSha256",manifestSha},{"sourceSceneSha256",SourceSha},{"stubSha256",StubSha},{"binderOutput",S4ActorVehicleCreateNew.Output}};
            string sceneGuid=AssetDatabase.AssetPathToGUID(SceneTarget);
            try
            {
                var entry=SceneManager.GetSceneByPath(SceneTarget);Require(entry.GetRootGameObjects().Length==0,"S4_SCENE_STUB_NOT_EMPTY");
                Mk(SceneOutput+"/Props");Mk(SceneOutput+"/Weather");Mk(SceneOutput+"/Meshes");Mk(SceneOutput+"/Materials");
                derivative=EditorSceneManager.OpenScene(SourceScene,OpenSceneMode.Additive);SceneManager.SetActiveScene(derivative);
                Require(SceneManager.GetActiveScene().handle==derivative.handle,"S4_SCENE_DERIVATIVE_ACTIVE");
                RemoveTransferredStatic(derivative,receipt);
                var game=Components<S1Game>(derivative).Single();var inheritedReferences=GameReferences(game);receipt["inheritedReferences"]=inheritedReferences;
                Require(game.transform.lossyScale==Vector3.one,"S4_SCENE_GAME_ROOT_SCALE");
                var bootstrap=Add<S4WorldBootstrap>(game.gameObject);bootstrap.OriginalManifest=AssetDatabase.LoadAssetAtPath<TextAsset>(RuntimeManifest);Require(bootstrap.OriginalManifest!=null,"S4_SCENE_RUNTIME_TEXTASSET_IMPORT");bootstrap.ExpectedManifestSha256=manifestSha;bootstrap.ExpectedRevision=manifest.Revision;bootstrap.InitialArrivalAnchorId=manifest.Anchors.Single(a=>a.PlaceId=="zastava"&&a.Kind=="player-arrival-candidate"&&a.GeometricallyMeasured).Id;
                Add<S4SurfaceStreaming>(game.gameObject);Add<S4PhysicsSpaces>(game.gameObject);Add<S4WorldServicesContent>(game.gameObject);
                var population=Add<S4PopulationContent>(game.gameObject);population.Roles=roles;population.OpaqueLayers=Physics.DefaultRaycastLayers;population.NavMeshAreaMask=NavMesh.AllAreas;
                population.SeedWorld=S4SceneAuthoringShared.World;population.SeedOperation=Id("population-document-001").ToString();population.Dens=CreateDens(game.transform,manifest,roles,receipt);
                var transport=Add<S4VehicleContent>(game.gameObject);transport.Vehicles=vehicles;transport.Stations=CreateStations(manifest,vehicles,receipt);
                transport.WaterRegions=CreateWaterRegions(manifest,receipt);transport.FoundWorld=S4SceneAuthoringShared.World;transport.FoundOperation=Id("found-vehicle-document-001").ToString();transport.FoundRevision=manifest.Revision;
                transport.FoundVehicles=CreateFound(manifest,vehicles,transport.WaterRegions,receipt);
                var props=Add<S4WorldPropContent>(game.gameObject);props.SeedWorld=S4SceneAuthoringShared.World;props.SeedOperation=Id("world-props-document-001").ToString();props.Props=CreateProps(game.transform,population.Dens,scratch,receipt);
                CreateWeather(game,receipt);
                Require(!Components<Collider>(derivative).Any(c=>c.enabled&&c.gameObject.activeInHierarchy&&!c.isTrigger),"S4_SCENE_BOOTSTRAP_SECOND_COLLISION_OWNER");
                Require(Components<S4WorldBootstrap>(derivative).Count()==1&&Components<S4PopulationContent>(derivative).Count()==1&&Components<S4VehicleContent>(derivative).Count()==1,"S4_SCENE_SINGLE_OWNER");
                Require(JToken.DeepEquals(inheritedReferences,GameReferences(game)),"S4_SCENE_INHERITED_REFERENCES_CHANGED");
                Pin(Full(SourceScene),SourceSha);Pin(Full(SceneTarget),StubSha);
                Require(entry.IsValid()&&entry.isLoaded&&entry.path==SceneTarget&&!entry.isDirty&&entry.GetRootGameObjects().Length==0,"S4_SCENE_EMPTY_ENTRY_CHANGED");
                Require(EditorSceneManager.CloseScene(entry,true),"S4_SCENE_CLOSE_EMPTY_ENTRY");SceneManager.SetActiveScene(derivative);Require(derivative.IsValid()&&derivative.isLoaded&&SceneManager.GetActiveScene().handle==derivative.handle,"S4_SCENE_RESTORE_DERIVATIVE_ACTIVE");
                Require(EditorSceneManager.SaveScene(derivative,SceneTarget,false),"S4_SCENE_SAVE_DERIVATIVE");Require(AssetDatabase.AssetPathToGUID(SceneTarget)==sceneGuid,"S4_SCENE_GUID_CHANGED");Pin(Full(SourceScene),SourceSha);
                receipt["scene"]=SceneTarget;receipt["sceneSha256"]=Hash(Full(SceneTarget));receipt["sceneGuid"]=sceneGuid;receipt["sourceSceneSaved"]=false;receipt["runtimeInitializedInEditor"]=false;receipt["activation"]="explicit admin factories only; commands do not seed DB";receipt["status"]="authored; Unity run and T4 required";
                Json(SceneOutput+"/SCENE_COMPLETE.json",receipt);Json(SceneOutput+"/build-scenes.json",JArray.FromObject(manifest.BuildScenes));AssetDatabase.SaveAssets();AssetDatabase.Refresh();
            }
            catch(Exception ex){receipt["error"]=ex.ToString();receipt["status"]="FAILED; owned partial retained";Json(SceneOutput+"/SCENE_FAILED.json",receipt);throw;}
            finally{if(scratch.isLoaded)EditorSceneManager.CloseScene(scratch,true);}
        }
        static void PinProduced(string asset)
        {
            S4WorldSourcePin pin=null;Require(evidencePins!=null&&evidencePins.TryGetValue(asset,out pin),"S4_SCENE_EVIDENCE_PIN_MISSING:"+asset);Pin(Full(asset),pin.Sha256);
            if(!string.IsNullOrEmpty(pin.Guid))Require(AssetDatabase.AssetPathToGUID(asset)==pin.Guid,"S4_SCENE_EVIDENCE_GUID:"+asset);
            if(evidencePins.TryGetValue(asset+".meta",out var meta))Pin(Full(asset+".meta"),meta.Sha256);
        }
        static JObject GameReferences(S1Game game)
        {
            var result=new JObject();var so=new SerializedObject(game);
            foreach(string name in new[]{"playerPrefab","trader","stash","artifact","mutantSpawn","spawnA","spawnB","mutantVisual","gunPrefab","m700Prefab"})
            {var p=so.FindProperty(name);Require(p!=null&&p.propertyType==SerializedPropertyType.ObjectReference,"S4_SCENE_INHERITED_FIELD:"+name);var value=p.objectReferenceValue;result[name]=value!=null?GlobalObjectId.GetGlobalObjectIdSlow(value).ToString():"null";}
            return result;
        }
        static string RendererHierarchy(Transform t)=>t.parent==null?t.name:RendererHierarchy(t.parent)+"/"+t.name;
        static void RemoveTransferredStatic(Scene source,JObject receipt)
        {
            string path=Path.Combine(Repo,"work/s4-integration/world-inputs/RECEIPT-v4.json");var input=JObject.Parse(File.ReadAllText(path));Require((string)input["sourceBefore"]==SourceSha&&(string)input["sourceAfter"]==SourceSha&&!(bool)input["authoredSceneSaved"],"S4_SCENE_CAPTURE_RECEIPT");
            var ids=new HashSet<string>(((JArray)input["sources"]).Select(j=>(string)j["id"]));Require(ids.Count==334,"S4_SCENE_CAPTURE_COLLIDER_COUNT");int disabled=0;
            foreach(var c in Components<Collider>(source))if(ids.Remove(GlobalObjectId.GetGlobalObjectIdSlow(c).ToString())){Require(c.enabled&&!c.isTrigger&&c.gameObject.activeInHierarchy,"S4_SCENE_CAPTURE_COLLIDER_STATE");c.enabled=false;disabled++;}
            Require(ids.Count==0&&disabled==334,"S4_SCENE_CAPTURE_COLLIDER_MISSING");int rendererCount=0,textCount=0;var rendererIds=new JArray();var rendererPaths=new List<string>();
            foreach(var r in Components<Renderer>(source))
            {
                if(!r.enabled||!r.gameObject.activeInHierarchy||r.GetComponentInParent<NetworkObject>()!=null||r.GetComponentInParent<Rigidbody>()!=null)continue;
                var filter=r.GetComponent<MeshFilter>();
                bool captured=r is SkinnedMeshRenderer sk&&sk.sharedMesh!=null||r is MeshRenderer&&filter!=null&&filter.sharedMesh!=null;
                if(captured){rendererPaths.Add("visual/"+RendererHierarchy(r.transform));rendererIds.Add(GlobalObjectId.GetGlobalObjectIdSlow(r).ToString());r.enabled=false;rendererCount++;}else if(r.GetComponent<TextMesh>()!=null)textCount++;
            }
            var copiedPaths=new[]{"LegacyGround.prefab","LegacyStructures.prefab"}.SelectMany(n=>AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/S4/AuthoringInputs/world-v4/"+n).GetComponentsInChildren<Renderer>(true)).Where(r=>r.name.StartsWith("visual/",StringComparison.Ordinal)).Select(r=>r.name).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
            Require(rendererCount==950&&textCount==21&&rendererCount+textCount==(int)input["staticRenderers"]&&rendererPaths.OrderBy(n=>n,StringComparer.Ordinal).SequenceEqual(copiedPaths),"S4_SCENE_CAPTURE_RENDERER_COVERAGE:"+rendererCount+":"+textCount);
            receipt["transferredRendererCoverage"]="all950disabled renderer paths exactly equal existing world-v4 copies;21TextMesh preserved";
            foreach(var component in Components<MonoBehaviour>(source).Where(c=>c!=null&&(c.GetType().Name=="PrototypeWorldState"||c.GetType().FullName=="DevGame.Prototype.Composition.PrototypeBootstrap")).ToArray())Object.DestroyImmediate(component);
            receipt["disabledTransferredColliders"]=disabled;receipt["disabledTransferredMeshRenderers"]=rendererCount;receipt["disabledTransferredRendererIds"]=rendererIds;receipt["preservedTextMeshes"]=textCount;
        }
        sealed class CollisionLease:IDisposable
        {
            readonly List<Scene> scenes=new List<Scene>();public Collider[] Colliders;
            internal CollisionLease(S4OriginalWorldManifest m,Vector3 position,bool neighbours=true)
            {
                var tile=Tile(m,position);
                try{foreach(var t in m.Surface.Tiles.Where(t=>Mathf.Abs(t.X-tile.X)<=(neighbours?1:0)&&Mathf.Abs(t.Z-tile.Z)<=(neighbours?1:0)))
                {PinProduced(t.CollisionScene);Require(!SceneManager.GetSceneByPath(t.CollisionScene).isLoaded,"S4_SCENE_FOREIGN_COLLISION_SCENE:"+t.Id);scenes.Add(EditorSceneManager.OpenScene(t.CollisionScene,OpenSceneMode.Additive));}
                Physics.SyncTransforms();Colliders=scenes.SelectMany(Solids).ToArray();}catch{Dispose();throw;}
            }
            public void Dispose(){foreach(var s in scenes)if(s.isLoaded)EditorSceneManager.CloseScene(s,true);}
        }
        sealed class NavigationLease:IDisposable
        {
            readonly List<NavMeshDataInstance> handles=new List<NavMeshDataInstance>();
            readonly List<NavMeshData> dataReferences=new List<NavMeshData>();
            internal NavigationLease(S4OriginalWorldManifest m,Vector3 position)
            {
                try
                {
                    GuardNoOtherNavigation();var tile=Tile(m,position);
                    foreach(var t in m.Surface.Tiles.Where(t=>Mathf.Abs(t.X-tile.X)<=1&&Mathf.Abs(t.Z-tile.Z)<=1))
                    {
                        PinProduced(t.CollisionScene);var scene=SceneManager.GetSceneByPath(t.CollisionScene);bool opened=!scene.isLoaded;var active=SceneManager.GetActiveScene();
                        if(opened)scene=EditorSceneManager.OpenScene(t.CollisionScene,OpenSceneMode.Additive);
                        try
                        {
                            Require(!scene.isDirty,"S4_SCENE_DIRTY_NAVIGATION_SOURCE:"+t.Id);var markers=Components<S4SurfaceTileContent>(scene).ToArray();
                            Require(markers.Length==1&&markers[0].TileId==t.Id&&markers[0].Role==S4SurfaceTileRole.Collision,"S4_SCENE_NAVIGATION_MARKER:"+t.Id);
                            var marker=markers[0];var data=marker.Navigation;string path=data==null?null:AssetDatabase.GetAssetPath(data);
                            Require(!string.IsNullOrEmpty(path)&&evidencePins.TryGetValue(path,out var pin)&&pin.Role=="generated-navigation-data","S4_SCENE_SERIALIZED_NAVIGATION_PIN:"+t.Id);
                            PinProduced(path);Require(evidencePins.TryGetValue(path+".meta",out var meta)&&meta.Role=="generated-navigation-data-meta","S4_SCENE_NAVIGATION_META_PIN:"+t.Id);PinProduced(path+".meta");
                            Require(marker.NavigationPosition==Vector3.zero&&Quaternion.Angle(marker.NavigationRotation,Quaternion.identity)<=.001f,"S4_SCENE_NAVIGATION_WORLD_SPACE:"+t.Id);
                            dataReferences.Add(data);var handle=NavMesh.AddNavMeshData(data,marker.NavigationPosition,marker.NavigationRotation);Require(handle.valid,"S4_SCENE_NAV_HANDLE");handles.Add(handle);
                        }
                        finally{if(opened&&scene.isLoaded)EditorSceneManager.CloseScene(scene,true);if(active.IsValid()&&active.isLoaded)SceneManager.SetActiveScene(active);}
                    }
                }
                catch{Dispose();throw;}
            }
            public void Dispose(){foreach(var h in handles)if(h.valid)h.Remove();handles.Clear();dataReferences.Clear();}
        }
        static S4PopulationDenBinding[] CreateDens(Transform game,S4OriginalWorldManifest m,S4PopulationRoleBinding[] roles,JObject receipt)
        {
            var root=Child(game,"S4PopulationDataAnchors",Vector3.zero);var result=new List<S4PopulationDenBinding>();var evidence=new JArray();var arrivals=m.Anchors.Where(a=>a.Kind=="player-arrival-candidate").ToArray();int index=0;
            foreach(var role in roles.OrderBy(r=>r.Profile,StringComparer.Ordinal))
            {
                var place=m.Places.Single(p=>p.Id==DenPlaces[index]);Vector3 chosen=default;Vector3[] route=null;
                using(var nav=new NavigationLease(m,place.GroundAnchor))using(var collision=new CollisionLease(m,place.GroundAnchor))
                {
                    // Try clear, connected 4-point loops. Every Y is NavMesh measured, never a hand-entered elevation.
                    for(int attempt=0;attempt<48&&route==null;attempt++)
                    {
                        float angle=attempt*137.50776f*Mathf.Deg2Rad,radius=45+(attempt%6)*12;var center=place.GroundAnchor+new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius);var points=new List<Vector3>();bool valid=true;
                        foreach(var offset in new[]{Vector3.zero,new Vector3(10,0,0),new Vector3(10,0,10),new Vector3(0,0,10)})
                        {
                            if(!NavMesh.SamplePosition(center+offset,out var hit,5,NavMesh.AllAreas)||arrivals.Any(a=>Vector3.Distance(a.Position,hit.position)<150)){valid=false;break;}
                            // Large profiles also need physical head/body clearance beyond the human baked agent.
                            var capsule=role.Prefab.GetComponentsInChildren<CapsuleCollider>(true).FirstOrDefault(c=>!c.isTrigger);float r=capsule!=null?capsule.radius:.6f,h=capsule!=null?capsule.height:2;
                            if(!CapsuleClear(collision.Colliders,hit.position,r,h)){valid=false;break;}points.Add(hit.position);
                        }
                        if(!valid)continue;
                        for(int n=0;n<points.Count;n++){var path=new NavMeshPath();if(!NavMesh.CalculatePath(points[n],points[(n+1)%points.Count],NavMesh.AllAreas,path)||path.status!=NavMeshPathStatus.PathComplete||path.corners.Length<2){valid=false;break;}}
                        if(valid){chosen=points[0];route=points.ToArray();}
                    }
                }
                Require(route!=null,"S4_SCENE_NO_COMPLETE_CLOSED_DEN_ROUTE:"+role.Profile+":"+place.Id);
                var pivot=Child(root,role.Profile,chosen);var transforms=route.Select((p,n)=>Child(pivot,"Migration_"+n,p)).ToArray();int capacity=role.Profile=="rodent-rat"||role.Profile=="rodent-tushkano"?4:role.Profile=="blind-dog"?3:1;
                result.Add(new S4PopulationDenBinding{AuthoredId=Id("den:"+role.Profile).ToString(),Profile=role.Profile,Origin=pivot,Migration=transforms,Capacity=capacity});evidence.Add(new JObject{{"profile",role.Profile},{"place",place.Id},{"capacity",capacity},{"route",JArray.FromObject(route.Select(p=>new{p.x,p.y,p.z}))},{"closedPathComplete",true}});index++;
            }
            receipt["dens"]=evidence;return result.ToArray();
        }
        static bool CapsuleClear(Collider[] colliders,Vector3 foot,float radius,float height)
        {
            var query=new GameObject("S4OwnedCapsuleClearance");var capsule=query.AddComponent<CapsuleCollider>();capsule.radius=radius;capsule.height=Mathf.Max(height,radius*2);capsule.center=new Vector3(0,capsule.height/2+.04f,0);query.transform.position=foot;
            try{foreach(var c in colliders)if(Physics.ComputePenetration(capsule,foot,Quaternion.identity,c,c.transform.position,c.transform.rotation,out _,out float depth)&&depth>.03f)return false;return true;}finally{Object.DestroyImmediate(query);}
        }
        static bool BoxClear(Collider[] colliders,Vector3 center,Vector3 half,Quaternion rotation)
        {
            var query=new GameObject("S4OwnedVehicleClearance");var box=query.AddComponent<BoxCollider>();box.size=half*2;
            try{foreach(var c in colliders)if(Physics.ComputePenetration(box,center,rotation,c,c.transform.position,c.transform.rotation,out _,out float depth)&&depth>.02f)return false;return true;}finally{Object.DestroyImmediate(query);}
        }
        static S4VehiclePose Pose(Vector3 p,float yaw)=>new S4VehiclePose{X=p.x,Y=p.y,Z=p.z,Yaw=yaw,Pitch=0,Roll=0};
        static Vector3 Position(S4VehiclePose p)=>new Vector3(p.X,p.Y,p.Z);
        static S4VehicleStation[] CreateStations(S4OriginalWorldManifest m,S4VehiclePrefab[] vehicles,JObject receipt)
        {
            var result=new List<S4VehicleStation>();var evidence=new JArray();var groundCategories=new[]{S4VehicleCategory.Car,S4VehicleCategory.OffRoad,S4VehicleCategory.Truck,S4VehicleCategory.Bus,S4VehicleCategory.Motorcycle,S4VehicleCategory.Quad,S4VehicleCategory.Bicycle};
            foreach(string place in new[]{"zastava","depot","station"})foreach(bool garage in new[]{true,false})
            {
                var anchor=m.Anchors.Single(a=>a.PlaceId==place&&a.Kind==(garage?"garage-entry":"service-workshop")&&a.GeometricallyMeasured);var categories=new List<S4VehicleCategory>();var witnesses=new JArray();
                using(var collision=new CollisionLease(m,anchor.Position))foreach(var category in groundCategories)
                {
                    // Only advertise the category if its actual issue hull fits on measured ground within the issue reservation radius (GarageMeters=20). WorkshopMeters=2 applies to the actor at the service desk.
                    var definition=vehicles.Single(v=>Category(v)==category);if(TryGroundPose(collision.Colliders,anchor.Position,definition,12,out var witness)){categories.Add(category);witnesses.Add(new JObject{{"category",category.ToString()},{"clearMeasuredIssuePose",JObject.FromObject(witness)},{"issueHalfExtents",JObject.FromObject(new{x=definition.IssueHalfExtents.x,y=definition.IssueHalfExtents.y,z=definition.IssueHalfExtents.z})}});}
                }
                Require(categories.Count>0,"S4_SCENE_STATION_NO_CLEAR_CATEGORY:"+anchor.Id);
                var station=new S4VehicleStation{Id="s4/"+place+"/"+(garage?"garage":"workshop"),Garage=garage,Workshop=!garage,Position=Pose(anchor.Position,Quaternion.LookRotation(anchor.Forward.sqrMagnitude>.1f?anchor.Forward:Vector3.forward).eulerAngles.y),Categories=categories};result.Add(station);var stationEvidence=JObject.FromObject(station);stationEvidence["clearanceWitnesses"]=witnesses;evidence.Add(stationEvidence);
            }
            result.AddRange(ReadSpecialStations(m,evidence));
            Require(Enum.GetValues(typeof(S4VehicleCategory)).Cast<S4VehicleCategory>().All(category=>result.Any(st=>st.Categories.Contains(category))),"S4_SERVICES_ALL9_CATEGORIES");
            receipt["vehicleStations"]=evidence;return result.ToArray();
        }
        static S4VehicleCategory Category(S4VehiclePrefab definition)
        {
            var settings=S4VehicleSettings.Initial(Guid.Parse(S4SceneAuthoringShared.World));return settings.Models.Single(m=>m.Id==definition.ModelId).Category;
        }
        static bool TryGroundPose(Collider[] colliders,Vector3 around,S4VehiclePrefab definition,float radius,out S4VehiclePose pose)
        {
            for(int attempt=0;attempt<80;attempt++)
            {
                float a=attempt*137.50776f*Mathf.Deg2Rad,r=attempt==0?0:Mathf.Sqrt(attempt/79f)*radius;Vector3 point=around+new Vector3(Mathf.Cos(a)*r,0,Mathf.Sin(a)*r);RaycastHit hit;
                try{hit=Ground(colliders,point,.99f);}catch(InvalidDataException){continue;}
                float yaw=(attempt%4)*90;Quaternion rotation=Quaternion.Euler(0,yaw,0);var half=definition.IssueHalfExtents;
                // Bottom of the exact binder issue envelope is supported by measured ground; all corners must agree within suspension-scale .18m.
                float min=float.MaxValue,max=float.MinValue;bool supported=true;
                foreach(float x in new[]{-half.x,half.x})foreach(float z in new[]{-half.z,half.z})try{var h=Ground(colliders,hit.point+rotation*new Vector3(x,0,z),.97f);min=Mathf.Min(min,h.point.y);max=Mathf.Max(max,h.point.y);}catch(InvalidDataException){supported=false;}
                if(!supported||max-min>.18f)continue;Vector3 root=new Vector3(hit.point.x,max+half.y-definition.IssueCenterY+.025f,hit.point.z);
                if(BoxClear(colliders,root+Vector3.up*definition.IssueCenterY,half+new Vector3(.12f,.01f,.12f),rotation)){pose=Pose(root,yaw);return true;}
            }
            pose=null;return false;
        }
        static S4FoundVehicleDefinition[] CreateFound(S4OriginalWorldManifest m,S4VehiclePrefab[] vehicles,S4VehicleWaterRegion[] water,JObject receipt)
        {
            var result=new List<S4FoundVehicleDefinition>();var evidence=new JArray();int i=0,groundIndex=0;
            foreach(var definition in vehicles.OrderBy(v=>v.ModelId,StringComparer.Ordinal))
            {
                S4VehiclePose pose=null;var category=Category(definition);string place=category==S4VehicleCategory.Helicopter?"helipad":category==S4VehicleCategory.Boat?"measured-water-triangle":new[]{"farm","sawmill","warehouses","gas-station","village","factory","rail-crossing"}[groundIndex++%7];
                if(category==S4VehicleCategory.Boat)
                {
                    foreach(var region in water.Where(w=>w.HasWater))
                    {
                        if(pose!=null)break;for(int triangle=0;triangle<region.SurfaceTriangles.Length&&pose==null;triangle+=3)
                        {
                            Vector2 a=region.SurfaceXZ[region.SurfaceTriangles[triangle]],b=region.SurfaceXZ[region.SurfaceTriangles[triangle+1]],c=region.SurfaceXZ[region.SurfaceTriangles[triangle+2]],center=(a+b+c)/3;
                            Vector3 point=new Vector3(center.x,region.SurfaceY,center.y);if(!region.Covers(point)||!region.WetAt(point))continue;
                            bool hullWet=true;foreach(float x in new[]{-definition.IssueHalfExtents.x,definition.IssueHalfExtents.x})foreach(float z in new[]{-definition.IssueHalfExtents.z,definition.IssueHalfExtents.z}){Vector3 corner=point+new Vector3(x,0,z);var owner=water.SingleOrDefault(w=>w.Covers(corner));if(owner==null||!owner.WetAt(corner)||Mathf.Abs(owner.SurfaceY-region.SurfaceY)>.01f)hullWet=false;}if(!hullWet)continue;
                            using(var collision=new CollisionLease(m,point))
                            {
                                var bed=Ground(collision.Colliders,point,.05f);if(region.SurfaceY-bed.point.y<definition.DraftMetres+.65f)continue;
                                Vector3 root=point-Vector3.up*definition.DraftMetres;if(BoxClear(collision.Colliders,root+Vector3.up*definition.IssueCenterY,definition.IssueHalfExtents,Quaternion.identity))pose=Pose(root,0);
                            }
                        }
                    }
                    place="measured-water-triangle";
                }
                else
                {var p=m.Places.Single(p=>p.Id==place);using(var collision=new CollisionLease(m,p.GroundAnchor))TryGroundPose(collision.Colliders,p.GroundAnchor,definition,category==S4VehicleCategory.Helicopter?25:90,out pose);}
                Require(pose!=null,"S4_SCENE_FOUND_NO_MEASURED_CLEAR_POSE:"+definition.ModelId);
                var model=S4VehicleSettings.Initial(Guid.Parse(S4SceneAuthoringShared.World)).Models.Single(x=>x.Id==definition.ModelId);var parts=definition.ReadInitialParts(model).Select(p=>new S4VehicleInitialPart{SlotId=p.SlotId,FluidFamily=p.FluidFamily,DryGrams=p.DryGrams,CapacityMl=p.CapacityMl,FillMl=p.CapacityMl>0?p.CapacityMl/2:0,FluidGramsPerLitre=p.FluidGramsPerLitre,Health=72,Maximum=100}).ToArray();
                var found=new S4FoundVehicleDefinition{AuthoredId=Id("found:"+definition.ModelId).ToString(),ModelId=definition.ModelId,Pose=pose,Parts=parts};result.Add(found);evidence.Add(new JObject{{"model",definition.ModelId},{"category",category.ToString()},{"place",place},{"pose",JObject.FromObject(pose)},{"condition",72},{"tankFillFraction",.5},{"activation","explicit admin operation; never boot spawn"}});i++;
            }
            receipt["foundVehicles"]=evidence;return result.ToArray();
        }
        static S4VehicleWaterRegion[] CreateWaterRegions(S4OriginalWorldManifest m,JObject receipt)
        {
            var result=new List<S4VehicleWaterRegion>();int wet=0;
            foreach(var tile in m.Surface.Tiles.OrderBy(t=>t.Z).ThenBy(t=>t.X))
            {
                float size=m.Surface.TileMeters;var min=new Vector3(m.Surface.Origin.x+tile.X*size,-100000,m.Surface.Origin.y+tile.Z*size);
                var region=new S4VehicleWaterRegion{Coverage=new Bounds(min+new Vector3(size/2,100000,size/2),new Vector3(size,200000,size)),HasWater=false,SurfaceXZ=Array.Empty<Vector2>(),SurfaceTriangles=Array.Empty<int>()};
                var water=m.Water.Where(w=>w.ScenePath==tile.VisualScene||w.Id.StartsWith(tile.Id+"/",StringComparison.Ordinal)).ToArray();Require(water.Length<=1,"S4_SCENE_MULTIPLE_WATER_LEVELS_IN_TILE");
                if(water.Length==1)
                {
                    var w=water[0];PinProduced(w.ScenePath);PinProduced(w.SurfaceMeshPath);Require(!w.SolidSurface,"S4_SCENE_WATER_NOT_SOLID");var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(w.SurfaceMeshPath);Require(mesh!=null&&mesh.triangles.Length>=3,"S4_SCENE_WATER_MESH");
                    var scene=EditorSceneManager.OpenScene(w.ScenePath,OpenSceneMode.Additive);
                    try
                    {
                        var node=Components<MeshFilter>(scene).Single(f=>f.sharedMesh==mesh);var vertices=mesh.vertices.Select(node.transform.TransformPoint).ToArray();Require(vertices.All(v=>Mathf.Abs(v.y-w.SurfaceY)<.005f),"S4_SCENE_WATER_PLANAR");
                        region.SurfaceXZ=vertices.Select(v=>new Vector2(v.x,v.z)).ToArray();region.SurfaceTriangles=mesh.triangles;region.SurfaceY=w.SurfaceY;region.HasWater=true;region.FlowMetresPerSecond=Vector3.zero;wet++;
                    }
                    finally{EditorSceneManager.CloseScene(scene,true);}
                }
                result.Add(region);
            }
            Require(result.Count==1024&&wet==m.Water.Length,"S4_SCENE_WATER_MATRIX");receipt["waterRegions"]=new JObject{{"count",result.Count},{"wet",wet},{"ownership","half-open XZ; full-height disjoint tile cells"},{"wetCoverage","actual world transformed water triangles"},{"flow","explicit zero until measured flow authoring"}};return result.ToArray();
        }
    }
}
