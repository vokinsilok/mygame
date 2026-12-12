using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using DevGame.S1;
using DevGame.S4.WorldContent;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace DevGame.S4.SceneAuthoring
{
    internal static class S4SceneAuthoringShared
    {
        internal const string World="627b1fae-7420-4177-9128-3ad5e7bab657";
        internal const string Root="Assets/DevGame/S4/OriginalWorld/original-002";
        internal const string SceneTarget="Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity";
        internal const string SourceScene="Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
        internal const string SourceSha="f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4";
        internal const string StubSha="2dab5017419a2ee28505c5594da8f22a492895f3ae30dd8afc70a6a0c52ddc1a";
        internal const string GeometrySha="f5e0233e92907f2ce4e18ee2fdaac4ea834ca091dcec8e46f61a0806266bd623";
        internal const string Decor=Root+"/Decorations/hubs-001";
        internal const string SceneOutput="Assets/DevGame/S4/SceneBindings/world-004";
        internal static string Repo=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
        internal static string Full(string asset)=>Path.GetFullPath(Path.Combine(Application.dataPath,"..",asset));
        internal static string Hash(string path){using(var sha=SHA256.Create())using(var stream=File.OpenRead(path))return string.Concat(sha.ComputeHash(stream).Select(b=>b.ToString("x2")));}
        internal static void Require(bool value,string reason){if(!value)throw new InvalidDataException(reason);}
        internal static void ContractPins()
        {
            var pins=JObject.Parse(File.ReadAllText(Full("Assets/DevGame/S4/SceneBinding/Editor/ContractPins.json")));
            foreach(var entry in (JArray)pins["inputs"])Pin(Full((string)entry["asset"]),(string)entry["sha256"]);
        }
        internal static void Pin(string path,string expected)=>Require(File.Exists(path)&&Hash(path)==expected,"S4_SCENE_PIN:"+path);
        internal static void Mk(string asset)=>Directory.CreateDirectory(Full(asset));
        internal static void Json(string path,JToken value){File.WriteAllText(Full(path),value.ToString(Newtonsoft.Json.Formatting.Indented),new UTF8Encoding(false));}
        internal static S4OriginalWorldManifest Read(string path)
        {
            var m=JsonUtility.FromJson<S4OriginalWorldManifest>(File.ReadAllText(Full(path)));
            Require(m!=null&&m.Schema=="devgame-original-world-v1"&&m.Revision=="original-002"&&m.Surface?.WorldId==World&&m.Surface.Tiles?.Length==1024,"S4_SCENE_MANIFEST");return m;
        }
        internal static IEnumerable<T> Components<T>(Scene scene)where T:Component=>scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<T>(true));
        internal static Transform Child(Transform parent,string name,Vector3 position){var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.position=position;return go.transform;}
        internal static T Add<T>(GameObject go)where T:Component=>go.GetComponent<T>()??go.AddComponent<T>();
        internal static Scene Begin(string output)
        {
            // Saved entry first: Unity forbids additive NewScene from untitled startup.
            Require(!EditorApplication.isPlayingOrWillChangePlaymode,"S4_SCENE_EDITOR_ONLY");
            for(int i=0;i<SceneManager.sceneCount;i++)Require(!SceneManager.GetSceneAt(i).isDirty,"S4_SCENE_UNSAVED_USER_SCENE");
            Pin(Full(SourceScene),SourceSha);
            EditorSceneManager.OpenScene(SceneTarget,OpenSceneMode.Single);
            Mk(output);
            var scratch=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            Require(EditorSceneManager.SaveScene(scratch,output+"/AuthoringScratch.unity"),"S4_SCENE_SAVE_SCRATCH");
            SceneManager.SetActiveScene(scratch);
            Require(scratch.isLoaded&&SceneManager.GetActiveScene().handle==scratch.handle,"S4_SCENE_ACTIVE_SCRATCH");return scratch;
        }
        internal static S4SurfaceTile Tile(S4OriginalWorldManifest m,Vector3 p)
        {
            int x=Mathf.FloorToInt((p.x-m.Surface.Origin.x)/m.Surface.TileMeters),z=Mathf.FloorToInt((p.z-m.Surface.Origin.y)/m.Surface.TileMeters);
            return m.Surface.Tiles.Single(t=>t.X==x&&t.Z==z);
        }
        internal static Collider[] Solids(Scene scene)=>Components<Collider>(scene).Where(c=>c.enabled&&c.gameObject.activeInHierarchy&&!c.isTrigger).ToArray();
        internal static RaycastHit Ground(Collider[] colliders,Vector3 candidate,float minimumNormal=.8f)
        {
            Ray ray=new Ray(candidate+Vector3.up*256,Vector3.down);RaycastHit best=default;float score=float.MaxValue;
            foreach(var c in colliders)if(c.Raycast(ray,out var hit,512)&&hit.normal.y>=minimumNormal&&Mathf.Abs(hit.point.y-candidate.y)<score){score=Mathf.Abs(hit.point.y-candidate.y);best=hit;}
            Require(score<float.MaxValue,"S4_SCENE_NO_MEASURED_GROUND:"+candidate);return best;
        }
        internal static Guid Id(string tag)=>S1InventoryCatalog.DeterministicId(Guid.Parse(World),"s4-authoring-v1:"+tag);
        internal static Material Material(string path,Color color,float metallic,float smooth)
        {
            var shader=Shader.Find("Standard");Require(shader!=null,"S4_SCENE_STANDARD_SHADER");var m=new Material(shader){name=Path.GetFileNameWithoutExtension(path),color=color};m.SetFloat("_Metallic",metallic);m.SetFloat("_Glossiness",smooth);AssetDatabase.CreateAsset(m,path);return m;
        }
        internal static Mesh BoxMesh(Vector3 size,string path)
        {
            // Independent, editable mesh asset, not a shared built-in cube or a dynamic/static mesh alias.
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);var mesh=Object.Instantiate(go.GetComponent<MeshFilter>().sharedMesh);Object.DestroyImmediate(go);
            mesh.name=Path.GetFileNameWithoutExtension(path);mesh.vertices=mesh.vertices.Select(v=>Vector3.Scale(v,size)).ToArray();mesh.RecalculateBounds();mesh.RecalculateNormals();AssetDatabase.CreateAsset(mesh,path);return mesh;
        }
        internal static GameObject Visual(Transform parent,string name,Mesh mesh,Material material,Vector3 local)
        {
            var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.localPosition=local;go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;return go;
        }
        internal static void Save(Scene scene){Require(EditorSceneManager.SaveScene(scene),"S4_SCENE_SAVE:"+scene.path);}
        internal static void PinAsset(List<S4WorldSourcePin> pins,string path,string role)
        {
            pins.RemoveAll(p=>p.Path==path);pins.Add(new S4WorldSourcePin{Path=path,Sha256=Hash(Full(path)),Guid=AssetDatabase.AssetPathToGUID(path),Role=role,EngineVersion=Application.unityVersion});
        }
        internal static JArray Sources(IEnumerable<S4WorldNavSource> sources)=>JArray.Parse("["+string.Join(",",sources.Select(s=>JsonUtility.ToJson(s)))+"]");
        internal static JObject BoundsJson(Bounds b)=>JObject.Parse(JsonUtility.ToJson(new BoundsHolder{Bounds=b}))["Bounds"] as JObject;
        [Serializable]sealed class BoundsHolder{public Bounds Bounds;}
        internal static void GuardNoOtherNavigation()=>Require(!UnityEngine.AI.NavMesh.CalculateTriangulation().vertices.Any(),"S4_SCENE_PREEXISTING_NAVIGATION");
    }
}
