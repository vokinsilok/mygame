using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;
using UnityEditor;
using DevGame.VisualSlice.GenericPreview;
using DevGame.VisualSlice.EditorTools;
public static class GenericDetails
{
 public static async Task<object> Main(){
 if(!EditorApplication.isPlaying)throw new InvalidOperationException("GENERIC_PLAY_REQUIRED");var preview=UnityEngine.Object.FindFirstObjectByType<GenericSamplePreview>();var a=preview.Actor;var camera=preview.SourceCamera;var bones=a.GetComponentsInChildren<Transform>().ToDictionary(t=>t.name,t=>t);var cp=camera.transform.position;var cr=camera.transform.rotation;float cf=camera.fieldOfView;var target=camera.targetTexture;var active=RenderTexture.active;bool async=ShaderUtil.allowAsyncCompilation,msaa=camera.allowMSAA,hdr=camera.allowHDR;var path=camera.renderingPath;
 var records=new List<object>();Directory.CreateDirectory(OwnerKolyaGenericSample.Output+"/details");
 Func<string,Vector3,Vector3,int,int,float,Task> capture=async(name,position,look,width,height,fov)=>{
 await Task.Delay(160);camera.transform.position=position;camera.transform.LookAt(look);camera.fieldOfView=fov;var d=new RenderTextureDescriptor(width,height,RenderTextureFormat.ARGB32,24){msaaSamples=4,sRGB=true};var rt=new RenderTexture(d);d.msaaSamples=1;d.depthBufferBits=0;var resolved=new RenderTexture(d);var image=new Texture2D(width,height,TextureFormat.RGB24,false);
 try{rt.Create();resolved.Create();camera.targetTexture=rt;camera.Render();rt.ResolveAntiAliasedSurface(resolved);RenderTexture.active=resolved;image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();File.WriteAllBytes(OwnerKolyaGenericSample.Output+"/details/"+name+".png",image.EncodeToPNG());records.Add(new{name,time=Time.time,normalized=a.enabled?a.GetCurrentAnimatorStateInfo(0).normalizedTime:0,clips=a.enabled?a.GetCurrentAnimatorClipInfo(0).Select(c=>new{c.clip.name,c.weight}).ToArray():null});}
 finally{camera.targetTexture=null;RenderTexture.active=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(resolved);}};
 try{ShaderUtil.allowAsyncCompilation=false;camera.allowMSAA=true;camera.allowHDR=false;camera.renderingPath=RenderingPath.Forward;
 foreach(string state in new[]{"bind","idle","walk"}){
 if(state=="bind")preview.RestoreBindPose();else{a.enabled=true;typeof(GenericSamplePreview).GetField("start",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(preview,Time.time-(state=="walk"?4:0));a.Play(state=="walk"?"Walk":"Idle",0,.15f);a.Update(0);}
 await Task.Delay(200);var hand=(bones["jnt_r_hand_middle_01"].position+bones["jnt_r_hand_middle_03"].position)*.5f;await capture(state+"-hand",hand+new Vector3(.42f,.15f,.35f),hand,1000,900,30);
 if(state!="bind"){var feet=(bones["jnt_l_foot"].position+bones["jnt_r_foot"].position)*.5f;await capture(state+"-feet",feet+new Vector3(1.1f,.45f,.65f),feet+Vector3.up*.10f,1100,800,35);}
 }
 var look=preview.transform.position+Vector3.up*1.1f;await capture("walk-back",preview.transform.position+new Vector3(-2.3f,1.4f,-3.4f),look,1100,1400,33);
 }finally{a.enabled=true;camera.transform.SetPositionAndRotation(cp,cr);camera.fieldOfView=cf;camera.targetTexture=target;RenderTexture.active=active;ShaderUtil.allowAsyncCompilation=async;camera.allowMSAA=msaa;camera.allowHDR=hdr;camera.renderingPath=path;}
 File.WriteAllText(OwnerKolyaGenericSample.Output+"/details.json",JsonConvert.SerializeObject(records,Formatting.Indented));return new{frames=records.Count};
 }
}
