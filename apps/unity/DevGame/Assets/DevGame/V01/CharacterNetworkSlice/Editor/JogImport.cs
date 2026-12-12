using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using DevGame.VisualSlice.JogAuthoring;
namespace DevGame.V01.CharacterNetworkSlice.EditorTools
{
 public static class JogImport
 {
  private static string Output=>Path.GetFullPath("../../../work/v01/character-presentation/r1/jog-import");
  public static void InspectAndBuild()
  {
   if(EditorApplication.isPlaying)throw new InvalidOperationException("JOG_IMPORT_EDIT_ONLY");
   const string model="Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaGenericV1/OwnerKolyaGeneric.fbx";
   var importer=(ModelImporter)AssetImporter.GetAtPath(model);if(importer.animationType!=ModelImporterAnimationType.Generic)throw new Exception("JOG_GENERIC_REQUIRED");
   var actor=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(model));
   try
   {
    var defaultRootScale=actor.transform.localScale.ToString("F8");var defaultRootRotation=actor.transform.localRotation.ToString("F8");var defaultBounds=actor.GetComponentInChildren<SkinnedMeshRenderer>().bounds.size.ToString("F8");
    var animator=actor.GetComponent<Animator>();if(animator!=null)animator.enabled=false;actor.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);actor.transform.localScale=Vector3.one;
    var skin=actor.GetComponentInChildren<SkinnedMeshRenderer>();var mesh=new Mesh();Vector3[] vertices;
    try{skin.BakeMesh(mesh);vertices=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();}finally{UnityEngine.Object.DestroyImmediate(mesh);}
    float height=vertices.Max(v=>v.y)-vertices.Min(v=>v.y);
    var nodes=actor.GetComponentsInChildren<Transform>();
    File.WriteAllText(Output+"/rig-preflight.json",JsonConvert.SerializeObject(new {model,defaultRootScale,defaultRootRotation,defaultBounds,rendererBounds=skin.bounds.size.ToString("F8"),rendererScale=skin.transform.lossyScale.ToString("F8"),localMeshBounds=skin.sharedMesh.bounds.size.ToString("F8"),hips=nodes.Single(t=>t.name=="jnt_hips").position.ToString("F8"),generic=importer.animationType.ToString(),rootScale=actor.transform.lossyScale.ToString("F8"),rootRotation=actor.transform.rotation.ToString("F8"),height,vertexCount=skin.sharedMesh.vertexCount,bones=skin.bones.Length,joints=nodes.Count(t=>t.name.StartsWith("jnt_")),leftFoot=nodes.Single(t=>t.name=="jnt_l_foot").position.ToString("F8"),rightFoot=nodes.Single(t=>t.name=="jnt_r_foot").position.ToString("F8")},Formatting.Indented));
    if(Mathf.Abs(height-1.84881783f)>.02f)throw new InvalidOperationException("JOG_BIND_HEIGHT_REQUIRED actual="+height+" expected=1.84881783 identityRoot=true");
    var positions=nodes.Select(t=>t.localPosition).ToArray();var rotations=nodes.Select(t=>t.localRotation).ToArray();
    AnimationClip clip=null;
    try
    {
     clip=OwnerKolyaJogAuthoring.Build(actor,Path.GetFullPath("../../../assets-source/visual-slice/animations/owner-kolya-jog-v1/Jog-targets.json"));
     float maxPosition=nodes.Select((t,i)=>Vector3.Distance(t.localPosition,positions[i])).Max();float maxAngle=nodes.Select((t,i)=>Quaternion.Angle(t.localRotation,rotations[i])).Max();
     if(maxPosition>.000001f||maxAngle>.01f)throw new Exception("JOG_BIND_RESTORE_FAILED");
     string path="Assets/DevGame/V01/CharacterNetworkSlice/Content/OwnerKolyaJogV1/Jog.anim";if(File.Exists(path))throw new Exception("JOG_IMPORT_OUTPUT_EXISTS");AssetDatabase.CreateAsset(clip,path);AssetDatabase.SaveAssets();
     File.WriteAllText(Output+"/clip-import.json",JsonConvert.SerializeObject(new {length=clip.length,clip.frameRate,clip.legacy,bindings=AnimationUtility.GetCurveBindings(clip).Length,maxPosition,maxAngle},Formatting.Indented));
    }
    catch(Exception error){File.WriteAllText(Output+"/import-error.txt",error.ToString());if(clip!=null&&!EditorUtility.IsPersistent(clip))UnityEngine.Object.DestroyImmediate(clip);throw;}
   }
   catch(Exception error){File.WriteAllText(Output+"/preflight-or-build-error.txt",error.ToString());throw;}
   finally{UnityEngine.Object.DestroyImmediate(actor);}
  }
 }
}
