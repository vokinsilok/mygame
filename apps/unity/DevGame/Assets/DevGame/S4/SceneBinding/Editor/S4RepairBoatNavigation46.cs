using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DevGame.S1;
using DevGame.S4.WorldContent;
using DevGame.S4.ContentAuthoring;
using Newtonsoft.Json.Linq;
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
        const string Repair46=Root+"/Repairs/special-nav-046",Tile46="surface-21-26";
        const string Input46=Root+"/manifest-navigable.json",InputSha46="7627228898124c0d6978d1b68f3d9d15db0ed2aeff347e284392a2910c681626";
        const string DiagnosticSha46="7da4f097d2e6c16151541a49070fa60de4e9054935c678f5aabee0aac613dc57";
        const string Wall46="surface-21-26/canal/lock-wall-east/canal/lock-wall-east/mass-36/collider-0";
        [Serializable]sealed class RepairBundle46{public S4WorldNavSource[] Sources;}
        sealed class WallPiece46{public string Name;public Vector3 Position,Size;public BoxCollider Collider;}
        static JObject Point46(Vector3 p)=>new JObject{{"x",p.x},{"y",p.y},{"z",p.z}};
        static string Hierarchy46(Transform t)=>t.parent==null?t.name:Hierarchy46(t.parent)+"/"+t.name;
        static string Collider46(Collider c)=>Hierarchy46(c.transform)+"/collider-"+Array.IndexOf(c.GetComponents<Collider>(),c);
        static Vector3 Vector46(JToken p)=>new Vector3((float)p["x"],(float)p["y"],(float)p["z"]);
        static void Observed46(JObject diagnostic,bool after,string collision,string visual)
        {
            foreach(var pin in (JArray)diagnostic["protectedAndObservedFiles"])
            {string path=(string)pin["path"];if(after&&(path==collision||path==visual))continue;Pin(Full(path),(string)pin["beforeAndAfterSha256"]);}
        }
        [MenuItem("DevGame/S4/Scene/Repair46 measured dock wall opening and local navigation")]
        public static void RepairBoatNavigation46()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode,"S4_REPAIR46_EDITOR_ONLY");
            for(int i=0;i<SceneManager.sceneCount;i++)Require(!SceneManager.GetSceneAt(i).isDirty,"S4_REPAIR46_DIRTY_SCENE");
            Require(!Directory.Exists(Full(Repair46))&&!Directory.Exists(Path.Combine(Repo,"work/s4-integration/special-nav-fix46/production-preimages")),"S4_REPAIR46_OUTPUT_EXISTS");ContractPins();Pin(Full(Input46),InputSha46);Pin(Full(SourceScene),SourceSha);Pin(Full(SceneTarget),StubSha);GuardNoOtherNavigation();
            string diagnosticPath=Path.Combine(Repo,"work/s4-integration/special-nav-fix45/diagnostic-45.json");Pin(diagnosticPath,DiagnosticSha46);
            var diagnostic=JObject.Parse(File.ReadAllText(diagnosticPath));var document=JObject.Parse(File.ReadAllText(Full(Input46)));var m=Read(Input46);var savedPins=evidencePins;
            evidencePins=m.SourcePins.ToDictionary(p=>p.Path,StringComparer.Ordinal);var tile=m.Surface.Tiles.Single(t=>t.Id==Tile46);Observed46(diagnostic,false,tile.CollisionScene,tile.VisualScene);
            Require(!m.Anchors.Any(a=>a.ColliderId==Wall46),"S4_REPAIR46_REFERENCED_WALL_SUPPORT");
            PinProduced(SpecialServices+"/service-bindings.json");var bindings=JObject.Parse(File.ReadAllText(Full(SpecialServices+"/service-bindings.json")));var boatEntry=((JArray)bindings["stations"]).OfType<JObject>().Single(s=>(string)s["category"]=="Boat");
            var station=Position(boatEntry["station"].ToObject<S4VehiclePose>());var issue=boatEntry["issue"].ToObject<S4VehiclePose>();Require(Tile(m,station).Id==Tile46,"S4_REPAIR46_OWNER_TILE");
            var boat=S4ActorVehicleCreateNew.ReadVehicleBindings().Single(d=>Category(d)==S4VehicleCategory.Boat);Pin(Full(m.NavigationSourceCatalog),m.NavigationSourceCatalogSha256);
            var catalog=JObject.Parse(File.ReadAllText(Full(m.NavigationSourceCatalog)));Require((string)catalog["Schema"]=="devgame-s4-navigation-catalog-v1"&&((JArray)catalog["Tiles"]).Count==1024,"S4_REPAIR46_CATALOG1024");var sourceRow=(JObject)((JArray)catalog["Tiles"]).Single(t=>(string)t["Id"]==Tile46);string sourcePath=(string)sourceRow["SourcePath"];PinProduced(sourcePath);Pin(Full(sourcePath),(string)sourceRow["Sha256"]);
            var bundle=JObject.Parse(File.ReadAllText(Full(sourcePath)));var oldSource=((JArray)bundle["Sources"]).OfType<JObject>().Single(s=>(string)s["Id"]==Wall46);var receipt=new JObject{{"schema","devgame-s4-local-navigation-repair-v1"},{"input",Input46},{"inputSha256",InputSha46},{"diagnosticSha256",DiagnosticSha46},{"tile",Tile46},{"status","IN_MEMORY_PREFLIGHT"}};
            EditorSceneManager.OpenScene(SceneTarget,OpenSceneMode.Single);NavMeshData rebuilt=null;Scene visual=default;bool writing=false;
            try
            {
                using(var lease=new CollisionLease(m,station))
                {
                    var collision=SceneManager.GetSceneByPath(tile.CollisionScene);SceneManager.SetActiveScene(collision);PinProduced(tile.VisualScene);visual=EditorSceneManager.OpenScene(tile.VisualScene,OpenSceneMode.Additive);SceneManager.SetActiveScene(collision);
                    var wall=lease.Colliders.OfType<BoxCollider>().Single(c=>c.gameObject.scene==collision&&Collider46(c)==Wall46);
                    Require(wall.center==Vector3.zero&&(wall.size-new Vector3(2,4,65)).sqrMagnitude<.000001f&&(wall.transform.position-new Vector3(3608,72.423691f,6812)).sqrMagnitude<.00001f&&Quaternion.Angle(wall.transform.rotation,Quaternion.identity)<=.001f&&wall.transform.lossyScale==Vector3.one&&wall.attachedRigidbody==null,"S4_REPAIR46_EXACT_WALL_BOX");
                    Require(wall.GetComponents<Component>().All(c=>c is Transform||c is BoxCollider||c is S2BallisticSurface),"S4_REPAIR46_WALL_COMPONENTS");
                    var deck=lease.Colliders.OfType<BoxCollider>().Single(c=>c.gameObject.scene==collision&&c.name=="DockDeck"&&c.GetComponentInParent<S4ShelterStructure>()?.StructureId=="s4-special-service:"+Tile46);
                    var navigation=Components<S4SurfaceTileContent>(collision).Single();string retiredData=AssetDatabase.GetAssetPath(navigation.Navigation);PinProduced(retiredData);PinProduced(retiredData+".meta");
                    Require(navigation.TileId==Tile46&&navigation.NavigationPosition==Vector3.zero&&Quaternion.Angle(navigation.NavigationRotation,Quaternion.identity)<=.001f,"S4_REPAIR46_NAVIGATION_BINDING");
                    receipt["retiredNavigation"]=new JObject{{"path",retiredData},{"sha256",Hash(Full(retiredData))},{"metaSha256",Hash(Full(retiredData+".meta"))},{"preservedOnDisk",true}};
                    var originalResourceMarkers=Components<S4WorldResourceMarker>(collision).Select(marker=>EditorJsonUtility.ToJson(marker)).ToArray();
                    Require(BoxClear(lease.Colliders,Position(issue)+Vector3.up*boat.IssueCenterY,boat.IssueHalfExtents,Quaternion.Euler(0,issue.Yaw,0)),"S4_REPAIR46_BOAT_ISSUE_BEFORE");
                    var pieces=Opening46(wall,deck,tile,receipt);ValidateVisual46(visual,wall);
                    // Пока только память: исходный Collider остаётся sill с прежним fileID; края получают новые sibling boxes.
                    wall.transform.position=pieces[0].Position;wall.size=pieces[0].Size;pieces[0].Collider=wall;
                    for(int i=1;i<pieces.Length;i++)
                    {
                        var go=new GameObject(pieces[i].Name){layer=wall.gameObject.layer};go.transform.SetParent(wall.transform.parent,false);go.transform.SetPositionAndRotation(pieces[i].Position,wall.transform.rotation);GameObjectUtility.SetStaticEditorFlags(go,GameObjectUtility.GetStaticEditorFlags(wall.gameObject));
                        var box=go.AddComponent<BoxCollider>();box.sharedMaterial=wall.sharedMaterial;box.contactOffset=wall.contactOffset;box.enabled=wall.enabled;box.isTrigger=wall.isTrigger;box.center=Vector3.zero;box.size=pieces[i].Size;var originalSurface=wall.GetComponent<S2BallisticSurface>();var surface=go.AddComponent<S2BallisticSurface>();surface.Kind=originalSurface.Kind;surface.ThicknessMetres=originalSurface.ThicknessMetres;pieces[i].Collider=box;
                    }
                    Physics.SyncTransforms();var after=lease.Colliders.Concat(pieces.Skip(1).Select(p=>p.Collider)).ToArray();
                    Require(BoxClear(after,Position(issue)+Vector3.up*boat.IssueCenterY,boat.IssueHalfExtents,Quaternion.Euler(0,issue.Yaw,0)),"S4_REPAIR46_BOAT_ISSUE_AFTER");
                    receipt["boatIssue"]=new JObject{{"position",Point46(Position(issue))},{"yaw",issue.Yaw},{"halfExtents",Point46(boat.IssueHalfExtents)},{"centerY",boat.IssueCenterY},{"beforeClear",true},{"afterClear",true}};
                    receipt["groundCapsuleCorridor"]=PhysicalRoute46(boatEntry,deck,after);
                    var sources=(JArray)bundle["Sources"];oldSource.Remove();foreach(var piece in pieces)sources.Add(JObject.Parse(JsonUtility.ToJson(new S4WorldNavSource{Id=Collider46(piece.Collider),ScenePath=tile.CollisionScene,Shape="Box",Position=piece.Position,Rotation=Quaternion.identity,Scale=Vector3.one,Center=Vector3.zero,Size=piece.Size,WorldBounds=piece.Collider.bounds,Area=0})));
                    receipt["sourceRowsBefore"]=sources.Count-2;receipt["sourceRowsAfter"]=sources.Count;rebuilt=Bake46(m,tile,catalog,bundle,receipt);receipt["strictNavigationProof"]=NavigationProof46(m,diagnostic,rebuilt);
                    // Ни сцены, ни assets не записываются, пока реальные physics/nav proof не прошли.
                    PreserveScenes46(tile,receipt);Mk(Repair46);writing=true;Mk(Repair46+"/Meshes");Mk(Repair46+"/NavigationSources");Mk(Repair46+"/NavigationData");
                    receipt["wallPieces"]=new JArray(pieces.Select(p=>new JObject{{"name",p.Name},{"colliderId",Collider46(p.Collider)},{"position",Point46(p.Position)},{"size",Point46(p.Size)}}));
                    ApplyVisual46(visual,wall,pieces);string dataPath=Repair46+"/NavigationData/"+Tile46+".asset";rebuilt.name=Tile46+"-navigation-repair46";AssetDatabase.CreateAsset(rebuilt,dataPath);navigation.Navigation=rebuilt;
                    Require(originalResourceMarkers.SequenceEqual(Components<S4WorldResourceMarker>(collision).Select(marker=>EditorJsonUtility.ToJson(marker))),"S4_REPAIR46_RESOURCE_MARKER_CHANGED");
                    Save(collision);Save(visual);string newBundle=Repair46+"/NavigationSources/"+Tile46+".json";Json(newBundle,bundle);sourceRow["SourcePath"]=newBundle;sourceRow["Sha256"]=Hash(Full(newBundle));sourceRow["Count"]=sources.Count;
                    string newCatalog=Repair46+"/navigation-source-catalog.json";Json(newCatalog,catalog);receipt["status"]="PHYSICAL_AND_STRICT_IN_MEMORY_NAV_PROVED_PENDING_SCENE_GAME";Json(Repair46+"/MEASUREMENTS.json",receipt);AssetDatabase.SaveAssets();AssetDatabase.Refresh();
                    var pins=m.SourcePins.ToList();pins.RemoveAll(p=>p.Path==retiredData||p.Path==retiredData+".meta");PinAsset(pins,tile.CollisionScene,"generated-collision-scene");PinAsset(pins,tile.VisualScene,"generated-visual-scene");
                    PinAsset(pins,dataPath,"generated-navigation-data");PinAsset(pins,dataPath+".meta","generated-navigation-data-meta");
                    foreach(string path in new[]{newBundle,newCatalog,Repair46+"/MEASUREMENTS.json"}.Concat(Directory.GetFiles(Full(Repair46+"/Meshes")).Where(p=>p.EndsWith(".asset")).Select(p=>Repair46+"/Meshes/"+Path.GetFileName(p))))
                    {PinAsset(pins,path,"special-navigation-repair-asset");PinAsset(pins,path+".meta","special-navigation-repair-meta");}
                    Require(pins.Count(p=>p.Role=="generated-navigation-data")==1024&&pins.Count(p=>p.Role=="generated-navigation-data-meta")==1024&&pins.Count(p=>p.Role=="generated-collision-scene")==1024,"S4_REPAIR46_ACTIVE_CENSUS1024");
                    document["SourcePins"]=JArray.Parse("["+string.Join(",",pins.OrderBy(p=>p.Path,StringComparer.Ordinal).Select(p=>JsonUtility.ToJson(p)))+"]");document["NavigationSourceCatalog"]=newCatalog;document["NavigationSourceCatalogSha256"]=Hash(Full(newCatalog));
                    document["NavigationRepair"]=new JObject{{"id","special-nav-046"},{"input",Input46},{"inputSha256",InputSha46},{"measurements",Repair46+"/MEASUREMENTS.json"},{"changedTiles",new JArray(Tile46)},{"unchangedActiveNavigationDatasets",1023},{"runtimeGameVerified",false}};
                    Observed46(diagnostic,true,tile.CollisionScene,tile.VisualScene);Pin(diagnosticPath,DiagnosticSha46);Pin(Full(retiredData),(string)receipt["retiredNavigation"]["sha256"]);Pin(Full(retiredData+".meta"),(string)receipt["retiredNavigation"]["metaSha256"]);
                    string fullPath=Repair46+"/manifest-navigable.json";Json(fullPath,document);var final=(JObject)receipt.DeepClone();final["fullManifest"]=fullPath;final["fullSha256"]=Hash(Full(fullPath));final["runtimeManifestPendingRootCompactBuilder"]=Repair46+"/manifest-runtime.json";Json(Repair46+"/RECEIPT.json",final);AssetDatabase.Refresh();
                    Debug.Log("S4_SPECIAL_NAV_REPAIR46_WRITTEN:owner=1;activeNav1024;unchanged1023;compact/scene/game pending");
                }
            }
            catch(Exception e){if(writing){receipt["status"]="FAILED_OWNED_PARTIAL_RETAINED";receipt["error"]=e.ToString();Json(Repair46+"/FAILED.json",receipt);}throw;}
            finally{if(visual.IsValid()&&visual.isLoaded)EditorSceneManager.CloseScene(visual,true);evidencePins=savedPins;if(rebuilt!=null&&!AssetDatabase.Contains(rebuilt))Object.DestroyImmediate(rebuilt);}
        }
        static void PreserveScenes46(S4SurfaceTile tile,JObject receipt)
        {
            string relative="work/s4-integration/special-nav-fix46/production-preimages",folder=Path.Combine(Repo,relative);Require(!Directory.Exists(folder),"S4_REPAIR46_PREIMAGES_EXIST");Directory.CreateDirectory(folder);var rows=new JArray();
            foreach(string path in new[]{tile.CollisionScene,tile.CollisionScene+".meta",tile.VisualScene,tile.VisualScene+".meta"})
            {string target=relative+"/"+Path.GetFileName(path);File.Copy(Full(path),Path.Combine(Repo,target));string hash=Hash(Full(path));Pin(Path.Combine(Repo,target),hash);rows.Add(new JObject{{"original",path},{"preimage",target},{"sha256",hash}});}
            receipt["scenePreimagesOutsideAssets"]=rows;
        }
        static WallPiece46[] Opening46(BoxCollider wall,BoxCollider deck,S4SurfaceTile tile,JObject receipt)
        {
            var polygon=new List<Vector2>();foreach(var corner in new[]{new Vector2(-1,-1),new Vector2(1,-1),new Vector2(1,1),new Vector2(-1,1)})
            {var p=wall.transform.InverseTransformPoint(deck.transform.TransformPoint(deck.center+new Vector3(corner.x*deck.size.x/2,deck.size.y/2,corner.y*deck.size.z/2)));polygon.Add(new Vector2(p.x,p.z));}
            polygon=Clip46(Clip46(polygon,-wall.size.x/2,true),wall.size.x/2,false);Require(polygon.Count>=3,"S4_REPAIR46_DECK_WALL_INTERSECTION");
            float lo=Mathf.Floor((polygon.Min(p=>p.y)-.75f)/.25f)*.25f,hi=Mathf.Ceil((polygon.Max(p=>p.y)+.75f)/.25f)*.25f,half=wall.size.z/2;
            Require(lo>-half+.5f&&hi<half-.5f&&hi-lo<12,"S4_REPAIR46_BOUNDED_OPENING");float bottom=wall.transform.position.y-wall.size.y/2,top=deck.bounds.min.y,sill=top-bottom;
            Require(sill>.1f&&sill<wall.size.y,"S4_REPAIR46_SILL_HEIGHT");var center=wall.transform.position;
            var pieces=new[]{new WallPiece46{Name=wall.name,Position=new Vector3(center.x,bottom+sill/2,center.z),Size=new Vector3(wall.size.x,sill,hi-lo)},
                new WallPiece46{Name=wall.name+"__repair46_south",Position=center+Vector3.forward*((-half+lo)/2),Size=new Vector3(wall.size.x,wall.size.y,lo+half)},
                new WallPiece46{Name=wall.name+"__repair46_north",Position=center+Vector3.forward*((hi+half)/2),Size=new Vector3(wall.size.x,wall.size.y,half-hi)}};
            pieces[0].Position=new Vector3(center.x,bottom+sill/2,center.z+(lo+hi)/2);
            var changed=new Bounds(center+Vector3.forward*((lo+hi)/2),new Vector3(wall.size.x,wall.size.y,hi-lo));changed.Expand(64);
            float minX=-10240+tile.X*640,minZ=-10240+tile.Z*640;Require(changed.min.x>minX&&changed.max.x<minX+640&&changed.min.z>minZ&&changed.max.z<minZ+640,"S4_REPAIR46_NEIGHBOUR_BAKE_REQUIRED");
            receipt["opening"]=new JObject{{"wallId",Wall46},{"deckProjectionInWallXZ",new JArray(polygon.Select(p=>new JObject{{"x",p.x},{"z",p.y}}))},{"actorRadius",.5f},{"voxelMargin",.25f},{"worldMinimumZ",center.z+lo},{"worldMaximumZ",center.z+hi},{"sillTopY",top},{"preservedWallBottomY",bottom},{"affectedBakeBoundsCount",1},{"ownerBoundaryGuardMarginMeters",32}};return pieces;
        }
        static List<Vector2> Clip46(List<Vector2> input,float edge,bool keepGreater)
        {
            var output=new List<Vector2>();if(input.Count==0)return output;var previous=input[input.Count-1];bool was=keepGreater?previous.x>=edge:previous.x<=edge;
            foreach(var p in input){bool inside=keepGreater?p.x>=edge:p.x<=edge;if(inside!=was){float t=(edge-previous.x)/(p.x-previous.x);output.Add(Vector2.Lerp(previous,p,t));}if(inside)output.Add(p);previous=p;was=inside;}return output;
        }
        static void ValidateVisual46(Scene visual,BoxCollider wall)
        {
            var filters=Components<MeshFilter>(visual).Where(f=>f.name=="canal/lock-wall-east/mass-36/lod0"||f.name=="canal/lock-wall-east/mass-36/lod1").ToArray();
            Require(filters.Length==2&&filters.Select(f=>f.transform.parent).Distinct().Count()==1,"S4_REPAIR46_VISUAL_LOD2");
            foreach(var f in filters)Require((f.transform.position-wall.transform.position).sqrMagnitude<.00001f&&Quaternion.Angle(f.transform.rotation,wall.transform.rotation)<=.001f&&f.transform.lossyScale==Vector3.one&&Vector3.Distance(f.sharedMesh.bounds.size,wall.size)<.002f&&f.sharedMesh.bounds.center.sqrMagnitude<.000001f&&f.GetComponents<Component>().All(c=>c is Transform||c is MeshFilter||c is MeshRenderer),"S4_REPAIR46_VISUAL_EXACT_BOX");
            var lod=filters[0].transform.parent.GetComponent<LODGroup>();var levels=lod.GetLODs();Require(levels.Length==2&&levels.All(l=>l.renderers.Length==1)&&levels.SelectMany(l=>l.renderers).All(r=>filters.Any(f=>f.gameObject==r.gameObject)),"S4_REPAIR46_LOD_MEMBERSHIP");
        }
        static void ApplyVisual46(Scene visual,BoxCollider wall,WallPiece46[] pieces)
        {
            var filters=Components<MeshFilter>(visual).Where(f=>f.name=="canal/lock-wall-east/mass-36/lod0"||f.name=="canal/lock-wall-east/mass-36/lod1").OrderBy(f=>f.name,StringComparer.Ordinal).ToArray();var lod=filters[0].transform.parent.GetComponent<LODGroup>();var levels=lod.GetLODs();var meshes=pieces.Select((p,i)=>BoxMesh(p.Size,Repair46+"/Meshes/wall-segment-"+i+".asset")).ToArray();
            for(int i=0;i<filters.Length;i++)
            {
                var source=filters[i];var renderers=new List<Renderer>{source.GetComponent<Renderer>()};
                for(int n=1;n<pieces.Length;n++){var go=Object.Instantiate(source.gameObject,source.transform.parent);go.name=source.name+"__repair46_"+n;go.transform.position=pieces[n].Position;go.GetComponent<MeshFilter>().sharedMesh=meshes[n];renderers.Add(go.GetComponent<Renderer>());}
                source.transform.position=pieces[0].Position;source.sharedMesh=meshes[0];levels[i].renderers=renderers.ToArray();
            }
            lod.SetLODs(levels);lod.RecalculateBounds();
        }
        static JArray PhysicalRoute46(JObject entry,BoxCollider deck,Collider[] colliders)
        {
            var shore=Vector46(entry["shore"]);var station=Position(entry["station"].ToObject<S4VehiclePose>());var top=deck.transform.TransformPoint(deck.center+Vector3.up*deck.size.y/2);var join=deck.transform.TransformPoint(deck.center+new Vector3(0,deck.size.y/2,-deck.size.z/2+.5f));var points=new[]{shore,join,top,station};var evidence=new JArray();Vector3 previous=shore;
            for(int segment=0;segment<3;segment++)
            {
                int count=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(points[segment],points[segment+1])/.25f));Require(count<=128,"S4_REPAIR46_PHYSICAL_ROUTE_BUDGET");
                for(int i=0;i<=count;i++){var expected=Vector3.Lerp(points[segment],points[segment+1],(float)i/count);var hit=Ground(colliders,expected,.9f);Require(Mathf.Abs(hit.point.y-expected.y)<=.2f&&Mathf.Abs(hit.point.y-previous.y)<=.75f&&CapsuleClear(colliders,hit.point,.5f,2),"S4_REPAIR46_GROUND_CAPSULE_ROUTE:"+segment+":"+i);evidence.Add(new JObject{{"segment",segment},{"sample",i},{"point",Point46(hit.point)},{"colliderId",Collider46(hit.collider)},{"slopeDegrees",Vector3.Angle(hit.normal,Vector3.up)},{"capsuleRadius",.5f},{"capsuleHeight",2}});previous=hit.point;}
            }
            return evidence;
        }
        static NavMeshData Bake46(S4OriginalWorldManifest m,S4SurfaceTile tile,JObject catalog,JObject replacement,JObject receipt)
        {
            var sources=new List<NavMeshBuildSource>();
            foreach(var t in m.Surface.Tiles.Where(t=>Mathf.Abs(t.X-tile.X)<=1&&Mathf.Abs(t.Z-tile.Z)<=1).OrderBy(t=>t.Id,StringComparer.Ordinal))
            {
                var row=((JArray)catalog["Tiles"]).Single(r=>(string)r["Id"]==t.Id);string path=(string)row["SourcePath"];JObject bundle;
                if(t.Id==Tile46)bundle=replacement;else{Require(path.StartsWith(Root+"/",StringComparison.Ordinal),"S4_REPAIR46_LOCAL_NAVIGATION_SOURCE");if(evidencePins.ContainsKey(path))PinProduced(path);Pin(Full(path),(string)row["Sha256"]);bundle=JObject.Parse(File.ReadAllText(Full(path)));}
                foreach(var s in JsonUtility.FromJson<RepairBundle46>(bundle.ToString()).Sources)
                {
                    var source=new NavMeshBuildSource{area=s.Area,transform=Matrix4x4.TRS(s.Position,s.Rotation,s.Scale)};
                    if(s.Shape=="Box"){source.shape=NavMeshBuildSourceShape.Box;source.size=s.Size;source.transform*=Matrix4x4.Translate(s.Center);}
                    else{Require(s.Shape=="Mesh","S4_REPAIR46_NAV_SOURCE_SHAPE");PinProduced(s.MeshAssetPath);source.shape=NavMeshBuildSourceShape.Mesh;source.sourceObject=AssetDatabase.LoadAssetAtPath<Mesh>(s.MeshAssetPath);Require(source.sourceObject!=null,"S4_REPAIR46_SOURCE_MESH");}sources.Add(source);
                }
            }
            var settings=NavMesh.GetSettingsByID(0);Require(settings.agentTypeID==0,"S4_REPAIR46_AGENT0");settings.agentRadius=.5f;settings.agentHeight=2;settings.agentClimb=.75f;settings.agentSlope=45;settings.overrideVoxelSize=true;settings.voxelSize=.25f;settings.overrideTileSize=true;settings.tileSize=128;settings.maxJobWorkers=2;settings.minRegionArea=1;settings.buildHeightMesh=false;
            var bounds=new Bounds(new Vector3(-10240+tile.X*640+320,(tile.MinimumY+tile.MaximumY)/2,-10240+tile.Z*640+320),new Vector3(640,tile.MaximumY-tile.MinimumY,640));receipt["bake"]=new JObject{{"sourceCount",sources.Count},{"boundsCenter",Point46(bounds.center)},{"boundsSize",Point46(bounds.size)},{"agentRadius",.5f},{"agentHeight",2},{"agentClimb",.75f},{"agentSlope",45},{"voxelSize",.25f},{"tileSize",128},{"minRegionArea",1},{"buildHeightMesh",false},{"unchangedCatalogRows",1023}};var data=NavMeshBuilder.BuildNavMeshData(settings,sources,bounds,Vector3.zero,Quaternion.identity);Require(data!=null,"S4_REPAIR46_BUILD_NAVIGATION");return data;
        }
        static JArray NavigationProof46(S4OriginalWorldManifest m,JObject diagnostic,NavMeshData replacement)
        {
            var proof=new JArray();
            foreach(JObject service in (JArray)diagnostic["services"])
            {
                GuardNoOtherNavigation();var handles=new List<NavMeshDataInstance>();var refs=new List<NavMeshData>();
                try
                {
                    Require(((JArray)service["registeredNavigation"]).Count==9&&service["registeredNavigation"].Select(n=>(string)n["tile"]).Distinct(StringComparer.Ordinal).Count()==9,"S4_REPAIR46_PROOF_9_TILE_SCOPE");
                    foreach(var nav in (JArray)service["registeredNavigation"]){string path=(string)nav["path"];PinProduced(path);var data=(string)nav["tile"]==Tile46?replacement:AssetDatabase.LoadAssetAtPath<NavMeshData>(path);Require(data!=null,"S4_REPAIR46_PROOF_NAV_DATA");refs.Add(data);var h=NavMesh.AddNavMeshData(data,Vector3.zero,Quaternion.identity);Require(h.valid,"S4_REPAIR46_PROOF_NAV_HANDLE");handles.Add(h);}
                    var entry=(JObject)service["binding"];var from=Vector46(entry["shore"]);var to=Position(entry["station"].ToObject<S4VehiclePose>());var forward=Path46(from,to,1,.5f);var reverse=Path46(to,from,.5f,1);proof.Add(new JObject{{"id",entry["id"]},{"forward",forward},{"reverse",reverse}});
                }
                finally{foreach(var h in handles)if(h.valid)h.Remove();refs.Clear();}
            }
            return proof;
        }
        static JObject Path46(Vector3 from,Vector3 to,float a,float b)
        {
            bool startFound=NavMesh.SamplePosition(from,out var start,a,NavMesh.AllAreas),endFound=NavMesh.SamplePosition(to,out var end,b,NavMesh.AllAreas);
            Require(startFound&&endFound,"S4_REPAIR46_SAMPLE_POSITION:"+from+":"+to);
            Require(Vector3.Distance(start.position,from)<=a&&Vector3.Distance(end.position,to)<=b,"S4_REPAIR46_SAMPLE_DISTANCE");
            var path=new NavMeshPath();bool calculated=NavMesh.CalculatePath(start.position,end.position,NavMesh.AllAreas,path);
            var filter=new NavMeshQueryFilter{agentTypeID=0,areaMask=NavMesh.AllAreas};var explicitPath=new NavMeshPath();bool explicitCalculated=NavMesh.CalculatePath(start.position,end.position,filter,explicitPath);
            var result=new JObject{{"sampledFrom",Point46(start.position)},{"sampledTo",Point46(end.position)},{"status",path.status.ToString()},{"calculated",calculated},{"corners",new JArray(path.corners.Select(Point46))},{"explicitAgent0Status",explicitPath.status.ToString()}};
            Require(calculated&&path.status==NavMeshPathStatus.PathComplete&&explicitCalculated&&explicitPath.status==NavMeshPathStatus.PathComplete,"S4_REPAIR46_PATH_COMPLETE:"+result.ToString());return result;
        }
    }
}
