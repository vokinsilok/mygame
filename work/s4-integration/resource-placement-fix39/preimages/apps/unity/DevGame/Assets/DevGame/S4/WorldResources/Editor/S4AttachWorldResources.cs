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
            // Вся проверка Navigation/pins/наличия опоры выполняется до первой записи ресурсов/сцен.
            foreach(var group in grouped)
            {
                var tile=(JObject)tiles.Single(t=>(string)t["Id"]==group.Key);string collision=(string)tile["CollisionScene"],visual=(string)tile["VisualScene"];
                PinScene(pins,collision,true);PinScene(pins,visual,false);
                var c=EditorSceneManager.OpenScene(collision,OpenSceneMode.Additive);
                try{CheckNavigationAbsent(c);Physics.SyncTransforms();foreach(var d in group){CheckNoMarker(c,d);Support(c,d);}}
                finally{SceneManager.SetActiveScene(entry);EditorSceneManager.CloseScene(c,true);}
                var v=EditorSceneManager.OpenScene(visual,OpenSceneMode.Additive);
                try{foreach(var d in group)if(v.GetRootGameObjects().Any(g=>g.name==Name(d)))throw new InvalidOperationException("S4_RESOURCE_VISUAL_ALREADY_EXISTS:"+d.Anchor);}
                finally{SceneManager.SetActiveScene(entry);EditorSceneManager.CloseScene(v,true);}
            }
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
                    var c=EditorSceneManager.OpenScene(collision,OpenSceneMode.Additive);
                    try
                    {
                        CheckNavigationAbsent(c);SceneManager.SetActiveScene(c);
                        foreach(var d in group)
                        {
                            CheckNoMarker(c,d);var g=new GameObject(Name(d));g.transform.position=d.Position;g.layer=2;
                            var shape=g.AddComponent<BoxCollider>();shape.isTrigger=true;shape.center=new Vector3(0,.45f,0);shape.size=new Vector3(.9f,.9f,.9f);
                            var marker=g.AddComponent<S4WorldResourceMarker>();marker.Anchor=d.Anchor;marker.ContentSignature=catalog.Signature;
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
                            if(d.Water)reuse=v.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Where(t=>t.name=="PotableWaterHandPump"&&new Vector2(t.position.x-d.Position.x,t.position.z-d.Position.z).sqrMagnitude<.01f&&t.GetComponentsInChildren<Renderer>().Length>0).Select(t=>t.gameObject).SingleOrDefault();
                            string path;
                            if(reuse!=null)path=Hierarchy(reuse.transform);
                            else
                            {
                                var g=new GameObject(Name(d));g.transform.position=d.Position;var forward=d.Forward;forward.y=0;if(forward.sqrMagnitude<.1f)throw new InvalidDataException("S4_RESOURCE_FORWARD");g.transform.rotation=Quaternion.LookRotation(forward,Vector3.up);g.isStatic=true;
                                var lods=new LOD[3];for(int i=0;i<3;i++){var child=new GameObject("LOD"+i);child.transform.SetParent(g.transform,false);child.isStatic=true;child.AddComponent<MeshFilter>().sharedMesh=d.Water?pumps[i]:crates[i];var renderer=child.AddComponent<MeshRenderer>();renderer.sharedMaterial=d.Water?metal:wood;lods[i]=new LOD(i==0?.55f:i==1?.18f:.035f,new Renderer[]{renderer});}
                                var lod=g.AddComponent<LODGroup>();lod.SetLODs(lods);lod.RecalculateBounds();path=Hierarchy(g.transform);dirty=true;
                            }
                            rows.Add(new JObject{["anchor"]=d.Anchor,["tile"]=group.Key,["collisionScene"]=collision,["marker"]=Name(d),["visualScene"]=visual,["visualObject"]=path,["reusedExistingVisual"]=reuse!=null});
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
        static void Support(Scene scene,S4WorldResourceDefinition d)
        {var hit=S4PhysicsQuery.RaycastAll(scene.GetPhysicsScene(),d.Position+Vector3.up*2,Vector3.down,4,Physics.DefaultRaycastLayers).Where(h=>h.collider.gameObject.scene==scene).OrderBy(h=>h.distance).FirstOrDefault();if(hit.collider==null||Vector3.Distance(hit.point,d.Position)>.25f||Vector3.Angle(hit.normal,Vector3.up)>35)throw new InvalidDataException("S4_RESOURCE_MEASURED_SUPPORT_CHANGED:"+d.Anchor);}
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
