using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DevGame.S1;
using DevGame.S4.WorldContent;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
using static DevGame.S4.SceneAuthoring.S4SceneAuthoringShared;

namespace DevGame.S4.SceneAuthoring
{
    public static class S4HubDecorationCreateNew
    {
        const string Profile="Assets/DevGame/S3/Content/Meshy/S3B/Characters/FirstServerMaleMeshyS3B.asset";
        static readonly string[] Inputs={"LegacyGround","LegacyStructures","Rock","Fir"};
        static readonly string[] InputSha={"7a34465f5092ef705d00765f3a314dd5ca5ff869c8d49e0c9ac9c6568a86c4b7","746612a063d741af9a2512b234d33e057710c711b3648fc713165976dbf28f5c","4d23f6d51a665ed8e3cb529d68393ea0e265d752bdf87d0ab470eefced05acc8","20ac4e92951f4881bbe6813cf5cf4c02b21f8a45adcc5b7fa6d3b2ab8e96a0d7"};
        static readonly Dictionary<string,Material> materialClones=new Dictionary<string,Material>();
        static readonly JArray materialEvidence=new JArray();
        [MenuItem("DevGame/S4/Scene/1 CreateNew hub decoration")]
        public static void CreateNew()
        {
            ContractPins();
            Require(!Directory.Exists(Full(Decor))&&!File.Exists(Full(Root+"/manifest-decorated.json")),"S4_DECOR_OUTPUT_EXISTS");
            Pin(Full(Root+"/manifest.json"),GeometrySha);Pin(Full(SourceScene),SourceSha);
            Require(!Directory.Exists(Full(Root+"/NavigationData")),"S4_DECOR_MUST_PRECEDE_NAVIGATION");
            var m=Read(Root+"/manifest.json");materialClones.Clear();materialEvidence.Clear();
            Pin(Full(Profile),"2c6ca103362963ee72ceac0def6d91886cd62486228b66181358dd3a3208b97d");
            Pin(Full("Assets/DevGame/S3/Content/Meshy/S3B/Characters/DerivedRunSampleMeshyS3B.prefab"),"e4c95f8a171afaef517241deaa7762b206ccbee1a738eaa9daec9d0585e9c130");
            Pin(Full("Assets/DevGame/V01/CharacterNetworkSlice/ContinuousForwardR3.controller"),"2ed28978c9abe94a0cfd8bdfece845d7fc29546b828cc0b87a68c8fb181706af");
            AuditMaterials();var scratch=Begin(Decor);var changes=new JArray();
            try
            {
                Mk(Decor+"/Meshes");Mk(Decor+"/Materials");Mk(Decor+"/NavigationSources");
                var npc=CreatePosedHuman(scratch);
                var iron=Material(Decor+"/Materials/painted-iron.mat",new Color(.15f,.23f,.19f),.65f,.23f);
                var wood=Material(Decor+"/Materials/counter-wood.mat",new Color(.24f,.17f,.1f),0,.16f);
                var concrete=Material(Decor+"/Materials/pump-base.mat",new Color(.35f,.34f,.3f),0,.11f);
                var counter=BoxMesh(new Vector3(1.5f,.95f,.65f),Decor+"/Meshes/service-counter.asset");
                var baseMesh=BoxMesh(new Vector3(.8f,.25f,.8f),Decor+"/Meshes/water-base.asset");
                var sign=BoxMesh(new Vector3(1.65f,.42f,.06f),Decor+"/Meshes/service-sign.asset");
                var catalog=JObject.Parse(File.ReadAllText(Full(m.NavigationSourceCatalog)));
                var pins=m.SourcePins.ToList();var humanDependencies=new JArray();
                foreach(string dependency in AssetDatabase.GetDependencies(Profile,true).Where(p=>File.Exists(Full(p)))){PinAsset(pins,dependency,"licensed-human-source-retained");humanDependencies.Add(new JObject{{"path",dependency},{"guid",AssetDatabase.AssetPathToGUID(dependency)},{"sha256",Hash(Full(dependency))}});}
                var touched=new HashSet<string>();
                foreach(string place in new[]{"depot","station"})
                {
                    var services=m.Anchors.Where(a=>a.PlaceId==place&&a.Kind.StartsWith("service-",StringComparison.Ordinal)).OrderBy(a=>a.Id).ToArray();
                    Require(services.Length==6&&services.All(a=>a.GeometricallyMeasured),"S4_DECOR_SERVICE_ANCHORS:"+place);
                    var tile=Tile(m,services[0].Position);Require(services.All(a=>Tile(m,a.Position).Id==tile.Id),"S4_DECOR_CROSS_TILE");
                    Require(touched.Add(tile.Id),"S4_DECOR_TILE_DUPLICATE");
                    string collisionBefore=Hash(Full(tile.CollisionScene)),visualBefore=Hash(Full(tile.VisualScene));
                    var collision=EditorSceneManager.OpenScene(tile.CollisionScene,OpenSceneMode.Additive);
                    var visual=EditorSceneManager.OpenScene(tile.VisualScene,OpenSceneMode.Additive);
                    try
                    {
                        Require(Components<S4SurfaceTileContent>(collision).Single().Navigation==null,"S4_DECOR_ALREADY_BAKED");
                        var ground=Solids(collision);var nav=new List<S4WorldNavSource>();
                        var visualRoot=new GameObject("S4OwnedHubDecoration_"+place);SceneManager.MoveGameObjectToScene(visualRoot,visual);
                        var collisionRoot=new GameObject("S4OwnedHubDecoration_"+place);SceneManager.MoveGameObjectToScene(collisionRoot,collision);
                        foreach(var a in services)
                        {
                            var hit=Ground(ground,a.Position);Require(Mathf.Abs(hit.point.y-a.Position.y)<.5f,"S4_DECOR_ANCHOR_SUPPORT:"+a.Id);
                            Vector3 forward=Vector3.ProjectOnPlane(a.Forward,Vector3.up).normalized;if(forward.sqrMagnitude<.5f)forward=Vector3.forward;
                            var pivot=Child(visualRoot.transform,a.Id.Replace('/','-'),hit.point);pivot.rotation=Quaternion.LookRotation(forward);
                            var actor=(GameObject)PrefabUtility.InstantiatePrefab(npc,visual);actor.name="ServiceNpc_"+a.Kind;actor.transform.SetParent(pivot,false);
                            Visual(pivot,"Counter",counter,wood,new Vector3(0,.475f,.85f));
                            Visual(pivot,"SignBacking",sign,iron,new Vector3(0,2.15f,.45f));
                            var text=new GameObject("ServiceLabel");text.transform.SetParent(pivot,false);text.transform.localPosition=new Vector3(0,2.15f,.485f);
                            var tm=text.AddComponent<TextMesh>();tm.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");tm.GetComponent<MeshRenderer>().sharedMaterial=tm.font.material;tm.anchor=TextAnchor.MiddleCenter;tm.alignment=TextAlignment.Center;tm.fontSize=64;tm.characterSize=.065f;tm.color=new Color(.86f,.85f,.68f);tm.text=Label(a.Kind);
                            AddBox(collisionRoot.transform,nav,a.Id+"/counter",pivot.TransformPoint(new Vector3(0,.475f,.85f)),pivot.rotation,new Vector3(1.5f,.95f,.65f),tile.CollisionScene);
                            // Upright NPC collision is an explicit coarse box; posed render skin is never a MeshCollider.
                            AddBox(collisionRoot.transform,nav,a.Id+"/npc",hit.point+Vector3.up*.86f,pivot.rotation,new Vector3(.48f,1.72f,.4f),tile.CollisionScene);
                        }
                        var water=m.Anchors.Single(a=>a.PlaceId==place&&a.Kind=="water-service");var waterHit=Ground(ground,water.Position);
                        var pump=Child(visualRoot.transform,"PotableWaterHandPump",waterHit.point);Visual(pump,"ConcreteFoot",baseMesh,concrete,new Vector3(0,.125f,0));
                        Primitive(pump,"PumpColumn",PrimitiveType.Cylinder,new Vector3(0,.76f,0),new Vector3(.18f,.65f,.18f),iron);
                        var spout=Primitive(pump,"Spout",PrimitiveType.Cylinder,new Vector3(0,1.15f,.24f),new Vector3(.07f,.25f,.07f),iron);spout.transform.localRotation=Quaternion.Euler(90,0,0);
                        var lever=Primitive(pump,"HandLever",PrimitiveType.Cylinder,new Vector3(.2f,1.35f,-.2f),new Vector3(.045f,.38f,.045f),iron);lever.transform.localRotation=Quaternion.Euler(25,0,30);
                        AddBox(collisionRoot.transform,nav,water.Id+"/pump",waterHit.point+Vector3.up*.7f,Quaternion.identity,new Vector3(.75f,1.4f,.85f),tile.CollisionScene);
                        Save(collision);Save(visual);
                        var entry=((JArray)catalog["Tiles"]).Cast<JObject>().Single(j=>(string)j["Id"]==tile.Id);
                        string originalBundle=(string)entry["SourcePath"];Pin(Full(originalBundle),(string)entry["Sha256"]);
                        var bundle=JObject.Parse(File.ReadAllText(Full(originalBundle)));var combined=(JArray)bundle["Sources"];
                        foreach(var source in Sources(nav))combined.Add(source);string newBundle=Decor+"/NavigationSources/"+tile.Id+".json";Json(newBundle,bundle);
                        entry["SourcePath"]=newBundle;entry["Sha256"]=Hash(Full(newBundle));entry["Count"]=combined.Count;
                        changes.Add(new JObject{{"place",place},{"tile",tile.Id},{"collision",tile.CollisionScene},{"collisionBefore",collisionBefore},{"collisionAfter",Hash(Full(tile.CollisionScene))},{"visual",tile.VisualScene},{"visualBefore",visualBefore},{"visualAfter",Hash(Full(tile.VisualScene))},{"addedNavigationSources",nav.Count},{"sourceBundleBefore",originalBundle},{"sourceBundleAfter",newBundle}});
                        PinAsset(pins,tile.CollisionScene,"decorated-collision-scene");PinAsset(pins,tile.VisualScene,"decorated-visual-scene");
                    }
                    finally{EditorSceneManager.CloseScene(visual,true);EditorSceneManager.CloseScene(collision,true);}
                }
                string catalogPath=Decor+"/navigation-source-catalog.json";Json(catalogPath,catalog);AssetDatabase.SaveAssets();AssetDatabase.Refresh();
                foreach(string f in Directory.GetFiles(Full(Decor),"*",SearchOption.AllDirectories).Where(p=>!p.EndsWith(".meta")&&!p.EndsWith("AuthoringScratch.unity")))
                {string asset="Assets"+f.Substring(Application.dataPath.Length);PinAsset(pins,asset,"owned-hub-decoration");if(File.Exists(f+".meta"))PinAsset(pins,asset+".meta","owned-hub-decoration-meta");}
                var doc=JObject.Parse(File.ReadAllText(Full(Root+"/manifest.json")));doc["NavigationSourceCatalog"]=catalogPath;doc["NavigationSourceCatalogSha256"]=Hash(Full(catalogPath));doc["SourcePins"]=JArray.Parse("["+string.Join(",",pins.Select(p=>JsonUtility.ToJson(p)))+"]");
                doc["DecorationRevision"]="hubs-001";doc["DecorationBaseManifestSha256"]=GeometrySha;
                var receipt=new JObject{{"schema","devgame-s4-hub-decoration-v1"},{"baseManifestSha256",GeometrySha},{"sourceSceneSha256",SourceSha},{"tiles",changes},{"sourceMaterialBindings",materialEvidence},{"embeddedMaterialCollisionCount",0},{"sourceSceneSaved",false},{"humanSourceProfile",Profile},{"humanDependencies",humanDependencies},{"humanIdlePose","OwnerKolya_Idle_v1 sampled at 28%"},{"provenance","Existing licensed Meshy S3B body/jacket/trousers; materials cloned by GUID+localID; own counters and pump geometry; no source edits"},{"status","authored; no T4/game/art PASS"}};
                Json(Decor+"/RECEIPT.json",receipt);PinAsset(pins,Decor+"/RECEIPT.json","decoration-receipt");doc["SourcePins"]=JArray.Parse("["+string.Join(",",pins.Select(p=>JsonUtility.ToJson(p)))+"]");
                Pin(Full(SourceScene),SourceSha);Json(Root+"/manifest-decorated.json",doc);AssetDatabase.Refresh();
            }
            catch(Exception ex){Json(Decor+"/FAILED.json",new JObject{{"error",ex.ToString()},{"completedTileMutations",changes},{"rerun","blocked; inspect owned partials, do not overwrite"}});throw;}
            finally{if(scratch.isLoaded)EditorSceneManager.CloseScene(scratch,true);}
        }
        static void AuditMaterials()
        {
            var ids=new Dictionary<string,HashSet<long>>();
            for(int i=0;i<Inputs.Length;i++)
            {
                string path="Assets/DevGame/S4/AuthoringInputs/world-v4/"+Inputs[i]+".prefab";Pin(Full(path),InputSha[i]);
                foreach(var material in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<Renderer>(true).SelectMany(r=>r.sharedMaterials).Where(m=>m!=null))
                {Require(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(material,out string guid,out long local),"S4_DECOR_MATERIAL_PERSISTENCE");if(!ids.TryGetValue(guid,out var set))ids.Add(guid,set=new HashSet<long>());set.Add(local);}
            }
            Require(ids.Values.All(v=>v.Count==1),"S4_DECOR_NEW_EMBEDDED_MATERIAL_COLLISION_REQUIRES_EXPLICIT_OWNED_TILE_REPAIR");
        }
        static Material CloneExact(Material source)
        {
            string guid="";long local=0;Require(source!=null&&AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out guid,out local),"S4_DECOR_HUMAN_MATERIAL");string key=guid+"_"+local;
            if(materialClones.TryGetValue(key,out var cached))return cached;
            var clone=new Material(source);string path=Decor+"/Materials/source-"+key+".mat";AssetDatabase.CreateAsset(clone,path);materialClones.Add(key,clone);materialEvidence.Add(new JObject{{"guid",guid},{"localId",local},{"source",AssetDatabase.GetAssetPath(source)},{"clone",path}});return clone;
        }
        static GameObject CreatePosedHuman(Scene scratch)
        {
            var asset=AssetDatabase.LoadMainAssetAtPath(Profile);Require(asset!=null,"S4_DECOR_HUMAN_PROFILE");var so=new SerializedObject(asset);
            var model=so.FindProperty("modelPrefab")?.objectReferenceValue as GameObject;var controller=so.FindProperty("animatorController")?.objectReferenceValue as RuntimeAnimatorController;
            // Profile field is 'controller' in older authored revisions; inspect both, never invent a dummy rig.
            if(controller==null)controller=so.FindProperty("controller")?.objectReferenceValue as RuntimeAnimatorController;
            Require(model!=null&&controller!=null,"S4_DECOR_HUMAN_MODEL_CONTROLLER");var idle=controller.animationClips.FirstOrDefault(c=>c.name.IndexOf("idle",StringComparison.OrdinalIgnoreCase)>=0);Require(idle!=null,"S4_DECOR_REAL_IDLE_CLIP");
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(model,scratch);var root=new GameObject("S4ServiceHumanPosed");SceneManager.MoveGameObjectToScene(root,scratch);
            try
            {
                idle.SampleAnimation(instance,idle.length*.28f);int count=0;
                foreach(var skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh=new Mesh();skin.BakeMesh(mesh);var matrix=skin.transform.localToWorldMatrix;
                    mesh.vertices=mesh.vertices.Select(matrix.MultiplyPoint3x4).ToArray();mesh.normals=mesh.normals.Select(n=>matrix.inverse.transpose.MultiplyVector(n).normalized).ToArray();mesh.RecalculateBounds();
                    string path=Decor+"/Meshes/human-posed-"+count+".asset";AssetDatabase.CreateAsset(mesh,path);var part=Visual(root.transform,"Posed_"+skin.name,mesh,null,Vector3.zero);part.GetComponent<MeshRenderer>().sharedMaterials=skin.sharedMaterials.Select(CloneExact).ToArray();count++;
                }
                Require(count>=3,"S4_DECOR_HUMAN_BODY_CLOTHES_MISSING");
                var bounds=root.GetComponentsInChildren<Renderer>().Select(r=>r.bounds).Aggregate((a,b)=>{a.Encapsulate(b);return a;});Require(bounds.size.y>1.4f&&bounds.size.y<2.2f,"S4_DECOR_HUMAN_SCALE");
                Vector3 align=new Vector3(-bounds.center.x,-bounds.min.y,-bounds.center.z);foreach(Transform child in root.transform)child.localPosition+=align;
                return PrefabUtility.SaveAsPrefabAsset(root,Decor+"/ServiceHumanPosed.prefab");
            }
            finally{Object.DestroyImmediate(instance);Object.DestroyImmediate(root);}
        }
        static string Label(string kind){switch(kind){case "service-trader":return "ТОРГОВЕЦ";case "service-registrar":return "РЕГИСТРАТОР";case "service-storage":return "ХРАНЕНИЕ";case "service-guide":return "ПРОВОДНИК";case "service-auction":return "АУКЦИОН";case "service-workshop":return "МАСТЕРСКАЯ";default:throw new InvalidDataException(kind);}}
        static GameObject Primitive(Transform parent,string name,PrimitiveType type,Vector3 position,Vector3 scale,Material material)
        {
            var go=GameObject.CreatePrimitive(type);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=position;go.transform.localScale=scale;Object.DestroyImmediate(go.GetComponent<Collider>());go.GetComponent<Renderer>().sharedMaterial=material;return go;
        }
        static void AddBox(Transform parent,List<S4WorldNavSource> sources,string id,Vector3 center,Quaternion rotation,Vector3 size,string scene)
        {
            var go=new GameObject(id.Replace('/','-'));go.transform.SetParent(parent,false);go.transform.position=center;go.transform.rotation=rotation;var box=go.AddComponent<BoxCollider>();box.size=size;
            sources.Add(new S4WorldNavSource{Id="decoration/"+id,ScenePath=scene,Shape="Box",Position=center,Rotation=rotation,Scale=Vector3.one,Size=size,Center=Vector3.zero,Area=0,WorldBounds=box.bounds});
        }
    }
}
