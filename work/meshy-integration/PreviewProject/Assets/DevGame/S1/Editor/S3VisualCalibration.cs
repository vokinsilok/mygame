using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor {
 public static class S3VisualCalibration {
 const string Project="/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject";
 const string Output="/Users/vokinsilok/DevGame/work/s3-visual-calibration-20261112";
 const string ScenePath="Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
 static void Guard(){if(Path.GetFullPath(Application.dataPath+"/..")!=Project||EditorApplication.isPlayingOrWillChangePlaymode||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)throw new InvalidOperationException("ISOLATED_GRAPHICS_EDIT_MODE_REQUIRED");Directory.CreateDirectory(Output);}
 public static void All(){Environment();Fp();}
 public static void Environment(){
  Guard();for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("UNSAVED_SCENE");
  var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
  var cameraObject=new GameObject("Temporary visual diagnostic camera");var camera=cameraObject.AddComponent<Camera>();
  camera.transform.position=new Vector3(-.073527f,1.83f,3.568094f);camera.transform.rotation=Quaternion.Euler(4,165,0);camera.fieldOfView=60;camera.nearClipPlane=.1f;camera.farClipPlane=2000;camera.clearFlags=CameraClearFlags.Skybox;camera.allowHDR=true;
  var originals=new Dictionary<Renderer,Material[]>();var diagnostics=new List<Material>();
  try {
   File.WriteAllLines(Output+"/material-dump.txt",scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Renderer>(true)).SelectMany(r=>r.sharedMaterials.Where(m=>m!=null).Select(m=>m.name+" | "+AssetDatabase.GetAssetPath(m)+" | "+m.shader.name+" | "+(m.HasProperty("_Color")?m.GetColor("_Color").ToString():""))).Distinct().OrderBy(x=>x));
   Capture(camera,"environment-A-original");
   var sky=RenderSettings.skybox;var testSky=new Material(sky);testSky.SetTexture("_MainTex",AssetDatabase.LoadAssetAtPath<Texture2D>("Packages/com.devgame.realism-sample/Content/Textures/hdr_3fbd33f279f2_kloofendal_48d_partly_cloudy_2k.hdr"));RenderSettings.skybox=testSky;Capture(camera,"environment-D-sky2k");RenderSettings.skybox=sky;UnityEngine.Object.DestroyImmediate(testSky);var seamShader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/DevGame/S1/Editor/S3PanoramaSeam.shader");var seamSky=new Material(sky);seamSky.shader=seamShader;seamSky.SetFloat("_SeamTexels",8);RenderSettings.skybox=seamSky;Capture(camera,"environment-E-seam-sampler");RenderSettings.skybox=sky;UnityEngine.Object.DestroyImmediate(seamSky);
   var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/DevGame/S1/Editor/S3CalibrationAlbedo.shader");if(shader==null)throw new Exception("DIAGNOSTIC_SHADER_MISSING");
   int changed=0;
   foreach(var renderer in scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Renderer>(true))){
    var materials=renderer.sharedMaterials;if(!materials.Any(m=>m!=null&&m.name.StartsWith("Leaf",StringComparison.Ordinal)))continue;
    originals.Add(renderer,materials);var replacement=(Material[])materials.Clone();
    for(int i=0;i<replacement.Length;i++)if(replacement[i]!=null&&replacement[i].name.StartsWith("Leaf",StringComparison.Ordinal)){
     var source=replacement[i];var material=new Material(shader);if(source.GetTexture("_MainTex")!=null)material.SetTexture("_MainTex",source.GetTexture("_MainTex"));material.SetTextureScale("_MainTex",source.GetTextureScale("_MainTex"));material.SetTextureOffset("_MainTex",source.GetTextureOffset("_MainTex"));material.SetColor("_Color",source.GetColor("_Color"));material.SetFloat("_Cutoff",source.GetFloat("_Cutoff"));diagnostics.Add(material);replacement[i]=material;changed++;
    }renderer.sharedMaterials=replacement;
   }
   Capture(camera,"environment-B-albedo-only");
   foreach(var pair in originals)pair.Key.sharedMaterials=pair.Value;
   camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.25f,.35f,.45f);Capture(camera,"environment-C-no-sky");
   File.WriteAllText(Output+"/environment-note.txt","Editor-only static diagnostic, not running game. Same camera/cutoff/geometry; B replaces lighting only; C restores original foliage and replaces sky. Material slots changed="+changed+" GPU="+SystemInfo.graphicsDeviceType+"\n");
  }finally{foreach(var pair in originals)if(pair.Key!=null)pair.Key.sharedMaterials=pair.Value;foreach(var m in diagnostics)UnityEngine.Object.DestroyImmediate(m);UnityEngine.Object.DestroyImmediate(cameraObject);}
 }
 public static void Fp(){
  Guard();var scene=EditorSceneManager.NewPreviewScene();
  try {
   var go=new GameObject("FP calibration camera");SceneManager.MoveGameObjectToScene(go,scene);var camera=go.AddComponent<Camera>();camera.scene=scene;camera.nearClipPlane=.1f;camera.farClipPlane=20;camera.fieldOfView=60;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.22f,.25f,.27f);
   var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/S3/Content/Meshy/ak74m-v1/Generated/Prefabs/RifleGameplay.prefab");var rifle=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);rifle.transform.SetParent(camera.transform,false);rifle.transform.localPosition=new Vector3(.22f,-.25f,.5f);
   for(int i=0;i<3;i++){var lo=new GameObject("Inspection light");SceneManager.MoveGameObjectToScene(lo,scene);var light=lo.AddComponent<Light>();light.type=LightType.Directional;light.intensity=i==0?1.5f:.7f;light.shadows=LightShadows.None;light.transform.rotation=Quaternion.Euler(i==0?new Vector3(35,-25,0):i==1?new Vector3(10,120,0):new Vector3(0,180,0));}
   var skins=rifle.GetComponentsInChildren<SkinnedMeshRenderer>(true);var baked=new Dictionary<SkinnedMeshRenderer,Mesh>();foreach(var skin in skins){var child=new GameObject("Baked diagnostic skin");child.transform.SetParent(skin.transform,false);var mesh=new Mesh();child.AddComponent<MeshFilter>().sharedMesh=mesh;child.AddComponent<MeshRenderer>().sharedMaterials=skin.sharedMaterials;skin.enabled=false;baked.Add(skin,mesh);}Action bake=()=>{foreach(var pair in baked)pair.Key.BakeMesh(pair.Value);};
   var fingers=rifle.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("jnt_r_hand_",StringComparison.Ordinal)&&(t.name.Contains("middle")||t.name.Contains("ring")||t.name.Contains("pinky"))&&(t.name.EndsWith("_01")||t.name.EndsWith("_02")||t.name.EndsWith("_03"))).ToArray();var original=fingers.Select(t=>t.localRotation).ToArray();bake();Capture(camera,"fp-A-original");
   for(int variant=0;variant<4;variant++){var axis=variant<2?Vector3.right:Vector3.forward;float angle=variant%2==0?35:-35;for(int i=0;i<fingers.Length;i++)fingers[i].localRotation=original[i]*Quaternion.AngleAxis(angle,axis);bake();Capture(camera,"fp-B"+variant+"-finger-axis");for(int i=0;i<fingers.Length;i++)fingers[i].localRotation=original[i];}
   var bones=rifle.GetComponentsInChildren<Transform>(true);var reset=bones.ToDictionary(t=>t,t=>t.localRotation);var hand=bones.Single(t=>t.name=="jnt_r_hand");var fore=bones.Single(t=>t.name=="jnt_r_fore_arm");var arm=bones.Single(t=>t.name=="jnt_r_arm");
   for(int v=0;v<3;v++){foreach(var pair in reset)pair.Key.localRotation=pair.Value;var rotation=hand.rotation;var start=arm.position;var target=hand.position+Vector3.up*(.04f+v*.02f);float upper=Vector3.Distance(start,fore.position),lower=Vector3.Distance(fore.position,hand.position);var direction=(target-start).normalized;float distance=Mathf.Clamp(Vector3.Distance(start,target),Mathf.Abs(upper-lower)+.0001f,upper+lower-.0001f);float along=(upper*upper-lower*lower+distance*distance)/(2*distance);float height=Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));var bend=Vector3.ProjectOnPlane(new Vector3(.45f,-.55f,.6f)-start,direction).normalized;var elbow=start+direction*along+bend*height;arm.rotation=Quaternion.FromToRotation(fore.position-start,elbow-start)*arm.rotation;fore.rotation=Quaternion.FromToRotation(hand.position-fore.position,target-fore.position)*fore.rotation;hand.rotation=rotation;for(int n=0;n<fingers.Length;n++)fingers[n].localRotation=original[n]*Quaternion.AngleAxis(-25,Vector3.forward);if(v==1){var names=new HashSet<string>(fingers.Select(t=>t.name)){"jnt_r_arm","jnt_r_fore_arm","jnt_r_hand"};File.WriteAllLines(Output+"/fp-C1-rotations.txt",bones.Where(t=>names.Contains(t.name)).Select(t=>t.name+"|"+JsonUtility.ToJson(t.localRotation)));File.WriteAllText(Output+"/fp-C1-contact.txt","wrist target residual metres="+Vector3.Distance(target,hand.position)+"; shift +worldY .06; finger localZ -25; bone lengths unchanged; Editor only");}bake();Capture(camera,"fp-C"+v+"-wrist-lift");}
   File.WriteAllText(Output+"/fp-note.txt","Editor-only pose calibration, not game/animation acceptance. No saved prefab changes. Middle/ring/pinky joints="+fingers.Length+"; variants local X+35/X-35/Z+35/Z-35.\n");
  }finally{EditorSceneManager.ClosePreviewScene(scene);}
 }
 static void Capture(Camera camera,string name){var old=RenderTexture.active;var oldTarget=camera.targetTexture;var target=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32){antiAliasing=4};Texture2D pixels=null;try{target.Create();camera.targetTexture=target;camera.aspect=1600f/900;camera.Render();RenderTexture.active=target;pixels=new Texture2D(1600,900,TextureFormat.RGBA32,false);pixels.ReadPixels(new Rect(0,0,1600,900),0,0);pixels.Apply();File.WriteAllBytes(Output+"/"+name+".png",pixels.EncodeToPNG());}finally{camera.targetTexture=oldTarget;RenderTexture.active=old;if(pixels!=null)UnityEngine.Object.DestroyImmediate(pixels);target.Release();UnityEngine.Object.DestroyImmediate(target);}}
 }
}
