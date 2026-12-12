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
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
using static DevGame.S4.SceneAuthoring.S4SceneAuthoringShared;

namespace DevGame.S4.SceneAuthoring
{
    public static partial class S4SceneBindingsCreateNew
    {
        internal const string SpecialServices=Root+"/Decorations/special-services-002";
        static JArray dockSurvey;
        sealed class ServicePlan
        {
            internal string Id,Place,Category,WaterMesh,SupportCollider;internal int Triangle=-1;
            internal Bounds MeasuredBounds;internal Vector3 Station,Issue,Shore,DeckCenter,Forward;internal float SurfaceY,DeckTop,DeckLength;internal Quaternion Rotation;
        }
        [MenuItem("DevGame/S4/Scene/2 CreateNew boat and flight services")]
        public static void CreateSpecialServicesNew()
        {
            ContractPins();Require(!Directory.Exists(Full(SpecialServices))&&!File.Exists(Full(Root+"/manifest-services.json")),"S4_SPECIAL_SERVICES_EXISTS");Require(!Directory.Exists(Full(Root+"/NavigationData")),"S4_SPECIAL_SERVICES_BEFORE_NAVIGATION");
            Pin(Full(Root+"/manifest-decorated.json"),"0d6c21e472e377b73afc2bfd1be623890f010647b40ad2d94b9aaf474aff5f75");
            var m=Read(Root+"/manifest-decorated.json");evidencePins=m.SourcePins.ToDictionary(p=>p.Path,StringComparer.Ordinal);var definitions=S4ActorVehicleCreateNew.ReadVehicleBindings();Require(definitions.Length==9,"S4_SPECIAL_SERVICES_BINDER9");
            var scratch=Begin(SpecialServices);var receipt=new JObject{{"schema","devgame-s4-special-services-v1"},{"sourceManifestSha256",Hash(Full(Root+"/manifest-decorated.json"))}};var mutations=new JArray();
            try
            {
                Mk(SpecialServices+"/Meshes");Mk(SpecialServices+"/Materials");Mk(SpecialServices+"/NavigationSources");
                var regions=CreateWaterRegions(m,receipt);var boat=definitions.Single(d=>Category(d)==S4VehicleCategory.Boat);var heli=definitions.Single(d=>Category(d)==S4VehicleCategory.Helicopter);
                var dock=MeasureDock(m,regions,boat);receipt["dockMeasurementSurvey"]=dockSurvey;var landing=MeasureLanding(m,heli);var plans=new[]{dock,landing};var catalog=JObject.Parse(File.ReadAllText(Full(m.NavigationSourceCatalog)));var pins=m.SourcePins.ToList();
                var concrete=Material(SpecialServices+"/Materials/service-concrete.mat",new Color(.29f,.31f,.29f),0,.1f);var iron=Material(SpecialServices+"/Materials/painted-steel.mat",new Color(.15f,.22f,.22f),.65f,.22f);var safety=Material(SpecialServices+"/Materials/safety-yellow.mat",new Color(.68f,.5f,.08f),.15f,.16f);
                foreach(var group in plans.GroupBy(p=>Tile(m,p.DeckCenter).Id))
                {
                    var tile=m.Surface.Tiles.Single(t=>t.Id==group.Key);string beforeCollision=Hash(Full(tile.CollisionScene)),beforeVisual=Hash(Full(tile.VisualScene));var collision=EditorSceneManager.OpenScene(tile.CollisionScene,OpenSceneMode.Additive);var visual=EditorSceneManager.OpenScene(tile.VisualScene,OpenSceneMode.Additive);
                    try
                    {
                        var cg=new GameObject("S4SpecialVehicleServices");cg.AddComponent<S4ShelterStructure>().StructureId="s4-special-service:"+tile.Id;SceneManager.MoveGameObjectToScene(cg,collision);var vg=new GameObject("S4SpecialVehicleServices");SceneManager.MoveGameObjectToScene(vg,visual);var sources=new List<S4WorldNavSource>();var ground=Solids(collision);
                        foreach(var p in group)
                        {
                            var pivot=Child(vg.transform,p.Id,p.DeckCenter);pivot.rotation=p.Rotation;
                            if(p.Category=="Boat")
                            {
                                Piece(cg.transform,pivot,sources,tile,"DockDeck",new Vector3(0,p.DeckTop-.14f-p.DeckCenter.y,0),new Vector3(3,.28f,p.DeckLength),concrete);
                                // Four measured piles extend from actual bed/ground to the deck underside.
                                foreach(float x in new[]{-1.12f,1.12f})foreach(float z in new[]{-p.DeckLength*.38f,p.DeckLength*.38f})
                                {Vector3 world=p.DeckCenter+p.Rotation*new Vector3(x,0,z);var bed=Ground(ground,new Vector3(world.x,p.SurfaceY-2,world.z),.1f);float height=p.DeckTop-.25f-bed.point.y;Require(height>.1f&&height<12,"S4_DOCK_PILE_SUPPORT_RANGE");Piece(cg.transform,pivot,sources,tile,"MeasuredPile",pivot.InverseTransformPoint(new Vector3(world.x,bed.point.y+height/2,world.z)),new Vector3(.22f,height,.22f),iron);}
                                // Walkable ramp starts at an actual dry shore hit, ends on the new deck.
                                var join=p.DeckCenter-p.Forward*(p.DeckLength/2-.5f);join.y=p.DeckTop;Vector3 shore=p.Shore;AddRamp(cg.transform,vg.transform,sources,tile,p.Id+"_shore_ramp",shore,join,2.2f,concrete);
                                // Rails on shore side leave the berth face open for actual boat boarding.
                                Piece(cg.transform,pivot,sources,tile,"SafetyRail",new Vector3(-1.35f,p.DeckTop+.65f-p.DeckCenter.y,0),new Vector3(.08f,.08f,p.DeckLength*.8f),safety);
                            }
                            else
                            {
                                Piece(cg.transform,pivot,sources,tile,"MeasuredHelipad",new Vector3(0,p.DeckTop-.12f-p.DeckCenter.y,0),new Vector3(22,.24f,22),concrete);
                                foreach(float x in new[]{-9f,9f})foreach(float z in new[]{-9f,9f}){var hit=Ground(ground,p.DeckCenter+new Vector3(x,0,z),.9f);float h=Mathf.Max(.12f,p.DeckTop-.18f-hit.point.y);Piece(cg.transform,pivot,sources,tile,"MeasuredFoundation",pivot.InverseTransformPoint(hit.point+Vector3.up*h/2),new Vector3(.7f,h,.7f),concrete);}
                                foreach(float side in new[]{-1f,1f})Piece(null,pivot,sources,tile,"HMark",new Vector3(side*1.7f,p.DeckTop+.008f-p.DeckCenter.y,0),new Vector3(.3f,.012f,5),safety);
                                Piece(null,pivot,sources,tile,"HMarkBar",new Vector3(0,p.DeckTop+.008f-p.DeckCenter.y,0),new Vector3(3.5f,.012f,.35f),safety);
                                AddRamp(cg.transform,vg.transform,sources,tile,p.Id+"_pedestrian_ramp",p.Shore,new Vector3(p.Shore.x,p.DeckTop,p.Shore.z)+p.Forward*3,3,concrete);
                            }
                            var desk=Child(vg.transform,p.Id+"_ServiceDesk",p.Station);desk.rotation=p.Rotation;Piece(cg.transform,desk,sources,tile,"ToolCabinet",new Vector3(-.9f,.5f,0),new Vector3(.65f,1,.45f),iron);Piece(null,desk,sources,tile,"ServiceSign",new Vector3(0,1.9f,0),new Vector3(2,.5f,.05f),safety);
                            var label=new GameObject("ServiceLabel");label.transform.SetParent(desk,false);label.transform.localPosition=new Vector3(0,1.9f,.032f);var tm=label.AddComponent<TextMesh>();tm.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");tm.GetComponent<MeshRenderer>().sharedMaterial=tm.font.material;tm.anchor=TextAnchor.MiddleCenter;tm.fontSize=64;tm.characterSize=.055f;tm.color=Color.black;tm.text=p.Category=="Boat"?"ПРИЧАЛ / РЕМОНТ":"АВИАСЕРВИС / РЕМОНТ";
                            // Visible service crane/gantry: grounded beams, no fake NPC or dynamic physics owner.
                            Piece(cg.transform,desk,sources,tile,"ServiceUpright",new Vector3(1.1f,1.5f,0),new Vector3(.16f,3,.16f),iron);Piece(cg.transform,desk,sources,tile,"ServiceHoist",new Vector3(.45f,3,0),new Vector3(1.5f,.16f,.16f),iron);
                        }
                        Physics.SyncTransforms();var actualBounds=Solids(collision).Where(c=>c.transform.IsChildOf(cg.transform)).Select(c=>c.bounds).Aggregate((a,b)=>{a.Encapsulate(b);return a;});foreach(var plan in group)plan.MeasuredBounds=actualBounds;Save(collision);Save(visual);var row=((JArray)catalog["Tiles"]).Cast<JObject>().Single(r=>(string)r["Id"]==tile.Id);Pin(Full((string)row["SourcePath"]),(string)row["Sha256"]);var bundle=JObject.Parse(File.ReadAllText(Full((string)row["SourcePath"])));foreach(var source in Sources(sources))((JArray)bundle["Sources"]).Add(source);string bundlePath=SpecialServices+"/NavigationSources/"+tile.Id+".json";Json(bundlePath,bundle);row["SourcePath"]=bundlePath;row["Sha256"]=Hash(Full(bundlePath));row["Count"]=((JArray)bundle["Sources"]).Count;
                        PinAsset(pins,tile.CollisionScene,"generated-collision-scene");PinAsset(pins,tile.VisualScene,"generated-visual-scene");mutations.Add(new JObject{{"tile",tile.Id},{"collisionBefore",beforeCollision},{"collisionAfter",Hash(Full(tile.CollisionScene))},{"visualBefore",beforeVisual},{"visualAfter",Hash(Full(tile.VisualScene))},{"newNavigationSources",sources.Count}});
                    }
                    finally{EditorSceneManager.CloseScene(visual,true);EditorSceneManager.CloseScene(collision,true);}
                }
                // Check the actual berth/landing envelope against the produced service collision, not only pre-pass geometry.
                evidencePins=pins.ToDictionary(p=>p.Path,StringComparer.Ordinal);
                foreach(var plan in plans)using(var c=new CollisionLease(m,plan.Issue))
                {var definition=plan.Category=="Boat"?boat:heli;Require(BoxClear(c.Colliders,plan.Issue+Vector3.up*definition.IssueCenterY,definition.IssueHalfExtents,Quaternion.Euler(0,plan.Category=="Boat"?Quaternion.LookRotation(Vector3.Cross(plan.Forward,Vector3.up)).eulerAngles.y:plan.Rotation.eulerAngles.y,0)),"S4_SPECIAL_SERVICE_ISSUE_CLEARANCE_AFTER:"+plan.Id);}
                string catalogPath=SpecialServices+"/navigation-source-catalog.json";Json(catalogPath,catalog);Require((string)catalog["Schema"]=="devgame-s4-navigation-catalog-v1"&&((JArray)catalog["Tiles"]).Count==1024,"S4_SPECIAL_CATALOG1024");
                var bindings=new JArray(plans.Select(p=>new JObject{{"id",p.Id},{"place",p.Place},{"category",p.Category},{"station",JObject.FromObject(Pose(p.Station,p.Rotation.eulerAngles.y))},{"issue",JObject.FromObject(Pose(p.Issue,p.Category=="Boat"?Quaternion.LookRotation(Vector3.Cross(p.Forward,Vector3.up)).eulerAngles.y:p.Rotation.eulerAngles.y))},{"shore",JObject.FromObject(new{x=p.Shore.x,y=p.Shore.y,z=p.Shore.z})},{"waterMesh",p.WaterMesh},{"waterTriangle",p.Triangle},{"measuredSupport",p.SupportCollider},{"clearanceAfter",true}}));Json(SpecialServices+"/service-bindings.json",new JObject{{"world",S4SceneAuthoringShared.World},{"revision",m.Revision},{"stations",bindings}});
                receipt["tiles"]=mutations;receipt["services"]=bindings;receipt["status"]="authored; navigation/access/game proof still required";Json(SpecialServices+"/RECEIPT.json",receipt);AssetDatabase.SaveAssets();AssetDatabase.Refresh();
                foreach(string path in Directory.GetFiles(Full(SpecialServices),"*",SearchOption.AllDirectories).Where(f=>!f.EndsWith(".meta")&&!f.EndsWith("AuthoringScratch.unity")))
                {string asset="Assets"+path.Substring(Application.dataPath.Length);PinAsset(pins,asset,"generated-special-services");if(File.Exists(path+".meta"))PinAsset(pins,asset+".meta","generated-special-services-meta");}
                // Role is an input contract of Root's nav producer. Metadata normalization preserves every existing tile/ID/file.
                foreach(var tile in m.Surface.Tiles){var pin=pins.Single(p=>p.Path==tile.CollisionScene);pin.Role="generated-collision-scene";}
                Require(pins.Count(p=>p.Role=="generated-collision-scene")==1024,"S4_SPECIAL_COLLISION_PINS1024");
                var doc=JObject.Parse(File.ReadAllText(Full(Root+"/manifest-decorated.json")));doc["NavigationSourceCatalog"]=catalogPath;doc["NavigationSourceCatalogSha256"]=Hash(Full(catalogPath));doc["SourcePins"]=JArray.Parse("["+string.Join(",",pins.Select(p=>JsonUtility.ToJson(p)))+"]");doc["SpecialServicesRevision"]="special-services-002";doc["SpecialServicesSourceManifestSha256"]=receipt["sourceManifestSha256"];
                foreach(var p in plans){var place=m.Places.Single(v=>v.Id==p.Place);var bounds=place.PhysicalBounds;bounds.Encapsulate(p.MeasuredBounds);bounds.Encapsulate(p.Shore);var row=((JArray)doc["Places"]).Cast<JObject>().Single(v=>(string)v["Id"]==p.Place);row["PhysicalBounds"]=BoundsJson(bounds);((JArray)row["AnchorIds"]).Add(p.Id+"/service");}
                var anchors=(JArray)doc["Anchors"];foreach(var p in plans)anchors.Add(JObject.Parse(JsonUtility.ToJson(new S4WorldAnchor{Id=p.Id+"/service",PlaceId=p.Place,Kind=p.Category=="Boat"?"vehicle-dock-service":"flight-service",Position=p.Station,Forward=p.Forward,ColliderId=p.Id+"/owned-service-deck",CollisionScene=Tile(m,p.DeckCenter).CollisionScene,GeometricallyMeasured=true,SupportSlopeDegrees=0})));
                Pin(Full(SourceScene),SourceSha);Json(Root+"/manifest-services.json",doc);AssetDatabase.Refresh();
            }
            catch(Exception ex){receipt["error"]=ex.ToString();receipt["dockMeasurementSurvey"]=dockSurvey;receipt["completedMutations"]=mutations;Json(SpecialServices+"/FAILED.json",receipt);throw;}
            finally{if(scratch.isLoaded)EditorSceneManager.CloseScene(scratch,true);}
        }
        static S4VehicleStation[] ReadSpecialStations(S4OriginalWorldManifest m,JArray evidence)
        {
            string path=SpecialServices+"/service-bindings.json";PinProduced(path);var doc=JObject.Parse(File.ReadAllText(Full(path)));Require((string)doc["world"]==S4SceneAuthoringShared.World&&(string)doc["revision"]==m.Revision,"S4_SPECIAL_SERVICES_SCOPE");var result=new List<S4VehicleStation>();
            foreach(JObject entry in (JArray)doc["stations"])
            {
                var pose=entry["station"].ToObject<S4VehiclePose>();var shore=entry["shore"];var from=new Vector3((float)shore["x"],(float)shore["y"],(float)shore["z"]);var point=Position(pose);
                using(var navigation=new NavigationLease(m,point))
                {Require(UnityEngine.AI.NavMesh.SamplePosition(point,out var to,.5f,UnityEngine.AI.NavMesh.AllAreas)&&Vector3.Distance(point,to.position)<=.5f,"S4_SPECIAL_STATION_NAV_POINT:"+entry["id"]);Require(UnityEngine.AI.NavMesh.SamplePosition(from,out var start,1,UnityEngine.AI.NavMesh.AllAreas),"S4_SPECIAL_SHORE_NAV_POINT");var route=new UnityEngine.AI.NavMeshPath();Require(UnityEngine.AI.NavMesh.CalculatePath(start.position,to.position,UnityEngine.AI.NavMesh.AllAreas,route)&&route.status==UnityEngine.AI.NavMeshPathStatus.PathComplete,"S4_SPECIAL_PEDESTRIAN_ACCESS_PATH_COMPLETE");}
                var category=(S4VehicleCategory)Enum.Parse(typeof(S4VehicleCategory),(string)entry["category"]);var station=new S4VehicleStation{Id=(string)entry["id"],Position=pose,Garage=true,Workshop=true,Categories=new List<S4VehicleCategory>{category}};result.Add(station);var proof=(JObject)entry.DeepClone();proof["pedestrianAccessPathComplete"]=true;evidence.Add(proof);
            }
            Require(result.Count==2&&result.SelectMany(s=>s.Categories).Contains(S4VehicleCategory.Boat)&&result.SelectMany(s=>s.Categories).Contains(S4VehicleCategory.Helicopter),"S4_SPECIAL_SERVICES_BOAT_HELI");return result.ToArray();
        }
        static ServicePlan MeasureDock(S4OriginalWorldManifest m,S4VehicleWaterRegion[] regions,S4VehiclePrefab boat)
        {
            dockSurvey=new JArray();double deadline=EditorApplication.timeSinceStartup+240;var preferred=m.Places.Where(p=>p.Id=="canal"||p.Id=="river-bridge").ToArray();
            foreach(var region in regions.Where(r=>r.HasWater).OrderBy(r=>preferred.Min(p=>Vector3.Distance(r.Coverage.center,new Vector3(p.GroundAnchor.x,0,p.GroundAnchor.z)))))
            {
                var audit=new JObject{{"tile",Tile(m,region.Coverage.center).Id},{"surfaceY",region.SurfaceY},{"trianglesChecked",0},{"wetEnvelopePassed",0},{"bedClearancePassed",0},{"dryShoreHits",0}};dockSurvey.Add(audit);
                using(var c=new CollisionLease(m,new Vector3(region.Coverage.center.x,region.SurfaceY,region.Coverage.center.z)))
                {
                    int stride=Mathf.Max(1,region.SurfaceTriangles.Length/3/24)*3;
                    for(int tri=0;tri<region.SurfaceTriangles.Length;tri+=stride)
                    {
                        Require(EditorApplication.timeSinceStartup<deadline,"S4_DOCK_MEASUREMENT_DEADLINE_240S");audit["trianglesChecked"]=(int)audit["trianglesChecked"]+1;Vector2 q=(region.SurfaceXZ[region.SurfaceTriangles[tri]]+region.SurfaceXZ[region.SurfaceTriangles[tri+1]]+region.SurfaceXZ[region.SurfaceTriangles[tri+2]])/3;Vector3 berth=new Vector3(q.x,region.SurfaceY,q.y);
                        if(!WetEnvelope(regions,berth,boat.IssueHalfExtents,Quaternion.identity))continue;audit["wetEnvelopePassed"]=(int)audit["wetEnvelopePassed"]+1;RaycastHit bed;try{bed=Ground(c.Colliders,berth,.1f);}catch(InvalidDataException){continue;}if(region.SurfaceY-bed.point.y<boat.DraftMetres+.5f)continue;audit["bedClearancePassed"]=(int)audit["bedClearancePassed"]+1;
                        for(int direction=0;direction<8;direction++)for(int distance=8;distance<=28;distance+=4)
                        {
                            Vector3 towardShore=Quaternion.Euler(0,direction*45,0)*Vector3.forward;Vector3 candidate=berth+towardShore*distance;var owner=regions.SingleOrDefault(r=>r.Covers(candidate));if(owner!=null&&owner.WetAt(candidate))continue;RaycastHit shore;
                            try{shore=Ground(c.Colliders,candidate,.94f);}catch(InvalidDataException){continue;}audit["dryShoreHits"]=(int)audit["dryShoreHits"]+1;float above=shore.point.y-region.SurfaceY;audit["minimumShoreAboveWater"]=Mathf.Min((float?)audit["minimumShoreAboveWater"]??float.MaxValue,above);audit["maximumShoreAboveWater"]=Mathf.Max((float?)audit["maximumShoreAboveWater"]??float.MinValue,above);audit["lastMeasuredShore"]=JObject.FromObject(new{x=shore.point.x,y=shore.point.y,z=shore.point.z});if(shore.point.y<region.SurfaceY+.15f||shore.point.y>region.SurfaceY+1.3f)continue;
                            Vector3 fromShore=-towardShore,quay=berth+towardShore*(boat.IssueHalfExtents.x+2.2f);float length=Vector3.Distance(new Vector3(shore.point.x,0,shore.point.z),new Vector3(quay.x,0,quay.z))+2;float top=region.SurfaceY+.5f;Vector3 center=(new Vector3(shore.point.x,0,shore.point.z)+new Vector3(quay.x,0,quay.z))/2;center.y=top;Vector3 station=quay;station.y=top;
                            Vector3 issue=berth-Vector3.up*boat.DraftMetres;Quaternion boatRotation=Quaternion.LookRotation(Vector3.Cross(fromShore,Vector3.up));if(!WetEnvelope(regions,berth,boat.IssueHalfExtents,boatRotation))continue;if(!BoxClear(c.Colliders,issue+Vector3.up*boat.IssueCenterY,boat.IssueHalfExtents,boatRotation))continue;
                            var tile=Tile(m,center);if(new[]{shore.point,quay,station,center+fromShore*length/2,center-fromShore*length/2}.Any(p=>Tile(m,p).Id!=tile.Id))continue;
                            // Выбор берега учитывает каждую реальную опору до создания геометрии.
                            // Прибрежная свая может стоять выше воды; плита должна лежать над её основанием.
                            var supports=new List<RaycastHit>();bool supported=true;var rotation=Quaternion.LookRotation(fromShore);
                            foreach(float x in new[]{-1.12f,1.12f})foreach(float z in new[]{-length*.38f,length*.38f})
                            {Vector3 at=center+rotation*new Vector3(x,0,z);try{supports.Add(Ground(c.Colliders,new Vector3(at.x,region.SurfaceY-2,at.z),.1f));}catch(InvalidDataException){supported=false;}}
                            if(!supported||supports.Count!=4)continue;
                            top=Mathf.Max(top,supports.Max(h=>h.point.y)+.38f);
                            if(top>region.SurfaceY+1.3f||supports.Any(h=>top-.25f-h.point.y<=.1f||top-.25f-h.point.y>=12))continue;
                            center.y=top;station.y=top;
                            RaycastHit approach;try{approach=Ground(c.Colliders,shore.point+towardShore*3,.94f);}catch(InvalidDataException){continue;}if(Mathf.Abs(approach.point.y-top)> .8f)continue;
                            audit["selectedDeckTop"]=top;audit["selectedPileBeds"]=new JArray(supports.Select(h=>new JObject{{"x",h.point.x},{"y",h.point.y},{"z",h.point.z},{"height",top-.25f-h.point.y}}));
                            var near=preferred.OrderBy(p=>Vector3.Distance(p.GroundAnchor,shore.point)).First();return new ServicePlan{Id="s4-boat-dock",Place=near.Id,Category="Boat",Station=station,Issue=issue,Shore=approach.point,DeckCenter=center,Forward=fromShore,Rotation=Quaternion.LookRotation(fromShore),DeckTop=top,DeckLength=length,SurfaceY=region.SurfaceY,WaterMesh=m.Water.First(w=>w.Id.StartsWith(Tile(m,berth).Id+"/",StringComparison.Ordinal)).SurfaceMeshPath,Triangle=tri/3,SupportCollider=GlobalObjectId.GetGlobalObjectIdSlow(shore.collider).ToString()};
                        }
                    }
                }
            }
            throw new InvalidDataException("S4_DOCK_NO_MEASURED_SITE: need boat wet hull + bed depth>draft+.5; dry shore within8..28m, Y=water+.15..1.3, normalY>=.94, one-tile walk deck, actual issue clearance. Source water meshes in manifest; no unsupported category advertised.");
        }
        static bool WetEnvelope(S4VehicleWaterRegion[] regions,Vector3 p,Vector3 half,Quaternion rotation)
        {foreach(float x in new[]{-half.x,0,half.x})foreach(float z in new[]{-half.z,0,half.z}){var q=p+rotation*new Vector3(x,0,z);var r=regions.SingleOrDefault(r=>r.Covers(q));if(r==null||!r.WetAt(q)||Mathf.Abs(r.SurfaceY-p.y)>.01f)return false;}return true;}
        static ServicePlan MeasureLanding(S4OriginalWorldManifest m,S4VehiclePrefab heli)
        {
            var place=m.Places.Single(p=>p.Id=="helipad");using(var c=new CollisionLease(m,place.GroundAnchor))
            {var heights=new List<float>();RaycastHit center=Ground(c.Colliders,place.GroundAnchor,.98f);foreach(float x in new[]{-11f,0,11f})foreach(float z in new[]{-11f,0,11f})heights.Add(Ground(c.Colliders,center.point+new Vector3(x,0,z),.97f).point.y);Require(heights.Max()-heights.Min()<.65f,"S4_FLIGHT_PAD_MEASURED_SUPPORT_SPREAD:"+string.Join(",",heights.Select(h=>h.ToString("R",System.Globalization.CultureInfo.InvariantCulture))));float top=heights.Max()+.12f;Vector3 pad=new Vector3(center.point.x,top,center.point.z),issue=pad+Vector3.up*(heli.IssueHalfExtents.y-heli.IssueCenterY+.025f);Require(BoxClear(c.Colliders,issue+Vector3.up*heli.IssueCenterY,heli.IssueHalfExtents,Quaternion.identity),"S4_FLIGHT_PAD_CLEARANCE");var shore=Ground(c.Colliders,center.point+new Vector3(0,0,-13),.97f).point;return new ServicePlan{Id="s4-flight-service",Place="helipad",Category="Helicopter",Station=pad+new Vector3(9,0,0),Issue=issue,Shore=shore,DeckCenter=pad,Forward=Vector3.forward,Rotation=Quaternion.identity,DeckTop=top,DeckLength=22,SupportCollider=GlobalObjectId.GetGlobalObjectIdSlow(center.collider).ToString()};}
        }
        static void Piece(Transform collision,Transform visual,List<S4WorldNavSource> sources,S4SurfaceTile tile,string name,Vector3 local,Vector3 size,Material material)
        {
            string path=SpecialServices+"/Meshes/"+name+"_"+sources.Count+"_"+visual.name.Replace('/','-')+".asset";int suffix=0;while(File.Exists(Full(path)))path=SpecialServices+"/Meshes/"+name+"_"+sources.Count+"_"+(++suffix)+".asset";
            var mesh=BoxMesh(size,path);var go=Visual(visual,name,mesh,material,local);if(collision==null)return;var c=new GameObject(name);c.transform.SetParent(collision,false);c.transform.position=go.transform.position;c.transform.rotation=go.transform.rotation;var box=c.AddComponent<BoxCollider>();box.size=size;var surface=c.AddComponent<S2BallisticSurface>();surface.Kind=material.name.IndexOf("steel",StringComparison.OrdinalIgnoreCase)>=0||material.name.IndexOf("yellow",StringComparison.OrdinalIgnoreCase)>=0?S2SurfaceKind.Metal:S2SurfaceKind.Stone;surface.ThicknessMetres=Mathf.Clamp(Mathf.Min(size.x,Mathf.Min(size.y,size.z)),.001f,2);Physics.SyncTransforms();sources.Add(new S4WorldNavSource{Id="special/"+tile.Id+"/"+sources.Count,ScenePath=tile.CollisionScene,Shape="Box",Position=c.transform.position,Rotation=c.transform.rotation,Scale=Vector3.one,Size=size,WorldBounds=box.bounds,Area=0});
        }
        static void AddRamp(Transform collision,Transform visual,List<S4WorldNavSource> sources,S4SurfaceTile tile,string id,Vector3 from,Vector3 to,float width,Material material)
        {Vector3 d=to-from;Require(d.magnitude>.5f&&Mathf.Abs(d.y)/new Vector2(d.x,d.z).magnitude<.35f,"S4_SPECIAL_PEDESTRIAN_RAMP_SLOPE");var pivot=Child(visual,id,(from+to)/2-Vector3.up*.08f);pivot.rotation=Quaternion.LookRotation(d.normalized,Vector3.up);Piece(collision,pivot,sources,tile,"WalkRamp",Vector3.zero,new Vector3(width,.16f,d.magnitude+.3f),material);}
    }
}
