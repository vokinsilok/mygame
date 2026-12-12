using UnityEngine;
using System;
using System.Linq;
using System.Threading.Tasks;
public static class LockerCapture{public static async Task<object> Main(){
if(UnityEditor.EditorApplication.isPlaying||UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path!=DevGame.LockerPort.EditorTools.LockerPort.Scene)throw new System.Exception("LOCKER_CAPTURE_SCENE_REQUIRED");
var roots=UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().GetRootGameObjects();var closed=roots.Single(g=>g.name=="LockerClosed");var open=roots.Single(g=>g.name=="LockerOpen");var character=roots.FirstOrDefault(g=>g.name.StartsWith("ScaleReference"));
var group=closed.GetComponent<UnityEngine.LODGroup>();var pivot=closed.GetComponentsInChildren<UnityEngine.Transform>().Single(t=>t.name=="Door_Pivot");var pr=pivot.rotation;var lp=closed.transform.position;
var camera=UnityEngine.Object.FindFirstObjectByType<UnityEngine.Camera>();var cp=camera.transform.position;var cr=camera.transform.rotation;float cf=camera.fieldOfView;bool msaa=camera.allowMSAA,hdr=camera.allowHDR,async=UnityEditor.ShaderUtil.allowAsyncCompilation;var path=camera.renderingPath;var ct=camera.targetTexture;var active=UnityEngine.RenderTexture.active;
var records=new System.Collections.Generic.List<object>();string output=DevGame.LockerPort.EditorTools.LockerPort.Output;System.IO.Directory.CreateDirectory(output+"/frames");
System.Func<string,UnityEngine.Vector3,UnityEngine.Vector3,int,int,float,System.Threading.Tasks.Task> capture=async(name,pos,target,width,height,fov)=>{
 camera.transform.position=pos;camera.transform.LookAt(target);camera.fieldOfView=fov;UnityEditor.EditorApplication.QueuePlayerLoopUpdate();await System.Threading.Tasks.Task.Delay(160);
 var d=new UnityEngine.RenderTextureDescriptor(width,height,UnityEngine.RenderTextureFormat.ARGB32,24){msaaSamples=4,sRGB=true};if(UnityEngine.SystemInfo.GetRenderTextureSupportedMSAASampleCount(d)!=4)throw new System.Exception("LOCKER_MSAA4_REQUIRED");
 var render=new UnityEngine.RenderTexture(d);d.msaaSamples=1;d.depthBufferBits=0;var resolved=new UnityEngine.RenderTexture(d);var image=new UnityEngine.Texture2D(width,height,UnityEngine.TextureFormat.RGB24,false);
 try{if(!render.Create()||!resolved.Create())throw new System.Exception("LOCKER_RT_FAILED");camera.targetTexture=render;camera.Render();render.ResolveAntiAliasedSurface(resolved);UnityEngine.RenderTexture.active=resolved;image.ReadPixels(new UnityEngine.Rect(0,0,width,height),0,0);image.Apply();System.IO.File.WriteAllBytes(output+"/frames/"+name+".png",image.EncodeToPNG());records.Add(new{name,width,height,distance=UnityEngine.Vector3.Distance(pos,target),fov,unityStatsBatches=UnityEditor.UnityStats.batches,unityStatsSetPass=UnityEditor.UnityStats.setPassCalls,note="UnityStats общие Editor counters, не изолированные draw calls камеры"});}
 finally{camera.targetTexture=null;UnityEngine.RenderTexture.active=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(render);UnityEngine.Object.DestroyImmediate(resolved);}
};
try{
 camera.allowMSAA=true;camera.allowHDR=false;camera.renderingPath=UnityEngine.RenderingPath.Forward;UnityEditor.ShaderUtil.allowAsyncCompilation=false;
 await capture("overview",new UnityEngine.Vector3(4,2.2f,6),new UnityEngine.Vector3(.65f,.95f,0),1600,1200,35);
 open.SetActive(false);if(character!=null)character.SetActive(false);closed.transform.position=UnityEngine.Vector3.zero;
 var target=new UnityEngine.Vector3(0,.95f,0);var direction=new UnityEngine.Vector3(1.6f,.65f,3.2f).normalized;
 foreach(string state in new[]{"closed","open"}){
  pivot.rotation=UnityEngine.Quaternion.AngleAxis(state=="open"?105:0,UnityEngine.Vector3.up)*pr;
  for(int level=0;level<3;level++){
   group.ForceLOD(level);await capture(state+"-lod"+level+"-near",target+direction*3.4f,target,1200,1400,35);
   float distance=new[]{3.4f,16f,40f}[level];
   await capture(state+"-forced"+level+"-distance",target+direction*distance,target,1200,1400,35);
   group.ForceLOD(-1);await capture(state+"-auto"+level+"-distance",target+direction*distance,target,1200,1400,35);
   if(level>0){group.ForceLOD(0);await capture(state+"-reference0-at"+distance,target+direction*distance,target,1200,1400,35);}
  }
 }
 group.ForceLOD(0);
 for(int angle=0;angle<=105;angle+=15){pivot.rotation=UnityEngine.Quaternion.AngleAxis(angle,UnityEngine.Vector3.up)*pr;await capture("door-"+angle.ToString("D3"),target+direction*3.4f,target,720,900,35);}
}finally{pivot.rotation=pr;group.ForceLOD(-1);closed.transform.position=lp;open.SetActive(true);if(character!=null)character.SetActive(true);camera.transform.SetPositionAndRotation(cp,cr);camera.fieldOfView=cf;camera.allowMSAA=msaa;camera.allowHDR=hdr;camera.renderingPath=path;camera.targetTexture=ct;UnityEngine.RenderTexture.active=active;UnityEditor.ShaderUtil.allowAsyncCompilation=async;}
System.IO.File.WriteAllText(output+"/capture.json",Newtonsoft.Json.JsonConvert.SerializeObject(records,Newtonsoft.Json.Formatting.Indented));return new{frames=records.Count};

}}
