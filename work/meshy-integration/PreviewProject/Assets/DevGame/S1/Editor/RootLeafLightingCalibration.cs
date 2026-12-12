using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
namespace DevGame.S1.Editor
{
 public static class RootLeafLightingCalibration
 {
  const string Project="/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject";
  const string Output="/Users/vokinsilok/DevGame/work/s3-leaf-lighting-20261112/r5";
  public static void Run()
  {
   if(Path.GetFullPath(Application.dataPath+"/..")!=Project||EditorApplication.isPlayingOrWillChangePlaymode||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)throw new InvalidOperationException("ROOT_ISOLATED_METAL_REQUIRED");
   for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("UNSAVED_SCENE");
   var scene=EditorSceneManager.OpenScene("Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity",OpenSceneMode.Single);
   var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/DevGame/S1/Editor/RootThinLeafLit.shader");
   if(shader==null||ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException("ROOT_LEAF_SHADER_COMPILE_FAILED");
   var go=new GameObject("Root temporary leaf comparison camera");var camera=go.AddComponent<Camera>();
   camera.transform.position=new Vector3(-.073527f,1.83f,3.568094f);camera.transform.rotation=Quaternion.Euler(4,165,0);
   camera.fieldOfView=60;camera.nearClipPlane=.1f;camera.farClipPlane=2000;camera.clearFlags=CameraClearFlags.Skybox;camera.allowHDR=true;
   var originals=new Dictionary<Renderer,Material[]>();var clones=new List<Material>();int changed=0;
   try{
    Capture(camera,"original");
    foreach(var renderer in scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Renderer>(true))){
     var materials=renderer.sharedMaterials;var replacement=(Material[])materials.Clone();bool touched=false;
     for(int i=0;i<materials.Length;i++){
      var source=materials[i];if(source==null||!new[]{"LeafBirch","LeafLight","LeafShrub"}.Contains(source.name))continue;
      if(!AssetDatabase.GetAssetPath(source).StartsWith("Assets/DevGame/S1/Content/Generated/Materials/",StringComparison.Ordinal))throw new InvalidOperationException("UNKNOWN_LEAF_MATERIAL");
      var material=new Material(source);material.SetFloat("_Mode",1);material.SetOverrideTag("RenderType","TransparentCutout");material.EnableKeyword("_ALPHATEST_ON");material.DisableKeyword("_ALPHABLEND_ON");material.DisableKeyword("_ALPHAPREMULTIPLY_ON");material.SetFloat("_SrcBlend",1);material.SetFloat("_DstBlend",0);material.SetFloat("_ZWrite",1);material.renderQueue=2450;clones.Add(material);replacement[i]=material;touched=true;changed++;
     }
     if(touched){originals.Add(renderer,materials);renderer.sharedMaterials=replacement;}
    }
    if(changed!=230)throw new InvalidOperationException("EXPECTED230_LEAF_SLOTS");
    Capture(camera,"standard-cutout");
    File.WriteAllText(Output+"/lighting-diagnostic.txt","path="+camera.actualRenderingPath+" sky="+RenderSettings.ambientSkyColor+" equator="+RenderSettings.ambientEquatorColor+" sourceMode="+originals.First().Value.First(m=>m!=null&&m.name.StartsWith("Leaf")).GetFloat("_Mode")+" shaderSupported="+clones[0].shader.isSupported+" cutout="+clones[0].IsKeywordEnabled("_ALPHATEST_ON")+" lights="+string.Join(";",UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Select(l=>l.name+":"+l.enabled+":"+l.intensity)));
    File.WriteAllText(Output+"/editor-result.json",JsonUtility.ToJson(new Result{graphics=SystemInfo.graphicsDeviceType.ToString(),changedSlots=changed,shaderErrors=ShaderUtil.ShaderHasError(shader),sceneSaved=false,activeWrites=false,gameVerified=false},true));
   }finally{foreach(var pair in originals)if(pair.Key!=null)pair.Key.sharedMaterials=pair.Value;foreach(var material in clones)UnityEngine.Object.DestroyImmediate(material);UnityEngine.Object.DestroyImmediate(go);}
  }
  static void Capture(Camera camera,string name)
  {
   string path=Output+"/"+name+".png";if(File.Exists(path))throw new InvalidOperationException("ROOT_CAPTURE_ALREADY_EXISTS");
   var target=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32);target.Create();var old=RenderTexture.active;
   var image=new Texture2D(1600,900,TextureFormat.RGB24,false);
   try{camera.targetTexture=target;camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());}
   finally{camera.targetTexture=null;RenderTexture.active=old;target.Release();UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(image);}
  }
  [Serializable] class Result{public string graphics;public int changedSlots;public bool shaderErrors,sceneSaved,activeWrites,gameVerified;}
 }
}
