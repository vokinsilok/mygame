using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
namespace DevGame.S1.Editor
{
 public static class RootTreeVisualReplacement
 {
  const string Output="/Users/vokinsilok/DevGame/work/s3-tree-root-replacement-20261112";
  const string Project="/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject";
  public static void Query()
  {
   if(Path.GetFullPath(Application.dataPath+"/..")!=Project||EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("ISOLATED_EDIT_REQUIRED");
   var scene=EditorSceneManager.OpenScene("Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity",OpenSceneMode.Single);
   var leaves=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Renderer>(true)).Where(r=>r.sharedMaterials.Any(m=>m!=null&&(m.name=="LeafBirch"||m.name=="LeafLight"))).ToArray();
   var samples=leaves.Take(3).Select(r=>new Sample{renderer=r.name,chain=Ancestors(r.transform).Take(6).Select(t=>new Node{name=t.name,directColliders=t.GetComponents<Collider>().Length,totalColliders=t.GetComponentsInChildren<Collider>(true).Length,renderers=t.GetComponentsInChildren<Renderer>(true).Length,lod=t.GetComponent<LODGroup>()!=null}).ToArray()}).ToArray();
   var yard=AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.devgame.realism-sample/Ready/Prefabs/Yard.prefab");
   if(yard==null)throw new InvalidOperationException("EXISTING_LICENSED_YARD_REQUIRED");
   var templates=yard.GetComponentsInChildren<LODGroup>(true).Where(g=>g.GetLODs().SelectMany(l=>l.renderers).Where(r=>r!=null).Any(r=>r.sharedMaterials.Any(m=>m!=null&&m.name=="TreeV3_Foliage"))).Select(g=>new Template{name=g.name,path=PathOf(g.transform),renderers=g.GetComponentsInChildren<Renderer>(true).Length,colliders=g.GetComponentsInChildren<Collider>(true).Length,position=g.transform.position,rotation=g.transform.rotation,scale=g.transform.lossyScale}).ToArray();
   File.WriteAllText(Output+"/query-r3.json",JsonUtility.ToJson(new QueryResult{leaves=leaves.Length,samples=samples,nonLodSamples=leaves.Where(r=>r.GetComponentInParent<LODGroup>()==null).Take(8).Select(r=>new Sample{renderer=r.name,chain=Ancestors(r.transform).Take(6).Select(t=>new Node{name=t.name,directColliders=t.GetComponents<Collider>().Length,totalColliders=t.GetComponentsInChildren<Collider>(true).Length,renderers=t.GetComponentsInChildren<Renderer>(true).Length,lod=t.GetComponent<LODGroup>()!=null}).ToArray()}).ToArray(),templates=templates,groups=leaves.Select(r=>r.GetComponentInParent<LODGroup>()).Distinct().Select(g=>new Node{name=g==null?"NULL":g.name,directColliders=g==null?-1:g.GetComponents<Collider>().Length,totalColliders=g==null?-1:g.GetComponentsInChildren<Collider>(true).Length,renderers=g==null?-1:g.GetComponentsInChildren<Renderer>(true).Length,lod=g!=null}).ToArray()},true));
  }
  public static void ApplyAndRender()
  {
   if(Path.GetFullPath(Application.dataPath+"/..")!=Project||EditorApplication.isPlayingOrWillChangePlaymode||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)throw new InvalidOperationException("ISOLATED_METAL_REQUIRED");
   var scene=EditorSceneManager.OpenScene("Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity",OpenSceneMode.Single);
   var beforePhysics=PhysicsMap(scene);
   var leaves=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Renderer>(true)).Where(r=>r.gameObject.activeInHierarchy&&r.sharedMaterials.Any(m=>m!=null&&(m.name=="LeafBirch"||m.name=="LeafLight"))).ToArray();
   var oldGroups=leaves.Select(r=>r.GetComponentInParent<LODGroup>()).Distinct().ToArray();
   if(oldGroups.Length!=13||oldGroups.Any(g=>g==null||g.name!="birch_young"||g.GetComponentsInChildren<Collider>(true).Length!=0))throw new InvalidOperationException("EXPECTED13_ACTIVE_VISUAL_BIRCH_GROUPS");
   var yard=AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.devgame.realism-sample/Ready/Prefabs/Yard.prefab");
   var template=yard.GetComponentsInChildren<LODGroup>(true).Single(g=>g.name=="Photo fir 0");
   if(template.GetComponentsInChildren<Collider>(true).Length!=0||template.GetComponentsInChildren<MonoBehaviour>(true).Length!=0)throw new InvalidOperationException("RENDER_ONLY_TEMPLATE_REQUIRED");
   var cameraObject=new GameObject("Root visual trees camera");var camera=cameraObject.AddComponent<Camera>();
   camera.transform.position=new Vector3(-.073527f,1.83f,3.568094f);camera.transform.rotation=Quaternion.Euler(4,165,0);camera.fieldOfView=60;camera.nearClipPlane=.1f;camera.farClipPlane=2000;camera.clearFlags=CameraClearFlags.Skybox;camera.allowHDR=true;
   Capture(camera,"before");var rows=new System.Collections.Generic.List<TreeChange>();
   foreach(var old in oldGroups){
    var renderers=old.GetComponentsInChildren<Renderer>(true);var bounds=BoundsOf(renderers);
    var clone=UnityEngine.Object.Instantiate(template.gameObject);clone.name="S3 existing licensed fir visual";clone.transform.SetParent(old.transform,false);clone.transform.localPosition=Vector3.zero;clone.transform.localRotation=Quaternion.identity;clone.transform.localScale=template.transform.lossyScale;
    var newRenderers=clone.GetComponentsInChildren<Renderer>(true);var initial=BoundsOf(newRenderers);float ratio=bounds.size.y/initial.size.y;
    if(!float.IsFinite(ratio)||ratio<.35f||ratio>8)throw new InvalidOperationException("TREE_METRIC_RATIO");
    clone.transform.localScale*=ratio;var scaled=BoundsOf(newRenderers);clone.transform.position+=Vector3.up*(bounds.min.y-scaled.min.y);
    foreach(var renderer in renderers)renderer.enabled=false;old.enabled=false;
    clone.GetComponent<LODGroup>().RecalculateBounds();var final=BoundsOf(newRenderers);
    if(Mathf.Abs(final.size.y-bounds.size.y)>.005f||Mathf.Abs(final.min.y-bounds.min.y)>.005f)throw new InvalidOperationException("TREE_BASE_HEIGHT_DRIFT");
    rows.Add(new TreeChange{parent=PathOf(old.transform),beforeCenter=bounds.center,beforeSize=bounds.size,afterCenter=final.center,afterSize=final.size,originalTransformPosition=old.transform.position});
   }
   if(PhysicsMap(scene)!=beforePhysics)throw new InvalidOperationException("PHYSICS_CHANGED");
   Capture(camera,"after");UnityEngine.Object.DestroyImmediate(cameraObject);
   File.WriteAllText(Output+"/physical-before.json",beforePhysics);
   File.WriteAllText(Output+"/physical-after.json",PhysicsMap(scene));
   string proposed="Assets/DevGame/S3/Scenes/RootTreeReplacement63.unity";
   if(File.Exists(proposed))throw new InvalidOperationException("PROPOSED_SCENE_EXISTS");
   if(!EditorSceneManager.SaveScene(scene,proposed,true))throw new InvalidOperationException("PROPOSED_SCENE_SAVE_FAILED");
   File.WriteAllText(Output+"/result.json",JsonUtility.ToJson(new ChangeResult{graphics=SystemInfo.graphicsDeviceType.ToString(),replaced=rows.Count,physicsExact=true,activeWrites=false,gameVerified=false,trees=rows.ToArray()},true));
  }
  static Bounds BoundsOf(Renderer[] renderers){if(renderers.Length==0)throw new InvalidOperationException("NO_TREE_RENDERERS");var b=renderers[0].bounds;foreach(var r in renderers.Skip(1))b.Encapsulate(r.bounds);return b;}
  static string PhysicsMap(UnityEngine.SceneManagement.Scene scene)=>string.Join("\n",scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Collider>(true)).Select(c=>GlobalObjectId.GetGlobalObjectIdSlow(c).ToString()+"|"+c.GetType().Name+"|"+c.enabled+"|"+c.gameObject.activeInHierarchy+"|"+c.isTrigger+"|"+c.transform.localToWorldMatrix.ToString("R")+"|"+EditorJsonUtility.ToJson(c)).OrderBy(x=>x));
  static void Capture(Camera camera,string name){string path=Output+"/"+name+".png";if(File.Exists(path))throw new InvalidOperationException("EXISTING_CAPTURE");var target=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32);target.Create();var previous=RenderTexture.active;var image=new Texture2D(1600,900,TextureFormat.RGB24,false);try{camera.targetTexture=target;camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());}finally{camera.targetTexture=null;RenderTexture.active=previous;target.Release();UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(image);}}
  [Serializable] class ChangeResult{public string graphics;public int replaced;public bool physicsExact,activeWrites,gameVerified;public TreeChange[] trees;}
  [Serializable] class TreeChange{public string parent;public Vector3 beforeCenter,beforeSize,afterCenter,afterSize,originalTransformPosition;}
  static System.Collections.Generic.IEnumerable<Transform> Ancestors(Transform t){for(;t!=null;t=t.parent)yield return t;}
  static string PathOf(Transform t)=>string.Join("/",Ancestors(t).Reverse().Select(x=>x.name));
  [Serializable] class QueryResult{public int leaves;public Sample[] samples,nonLodSamples;public Template[] templates;public Node[] groups;}
  [Serializable] class Sample{public string renderer;public Node[] chain;}
  [Serializable] class Node{public string name;public int directColliders,totalColliders,renderers;public bool lod;}
  [Serializable] class Template{public string name,path;public int renderers,colliders;public Vector3 position,scale;public Quaternion rotation;}
 }
}
