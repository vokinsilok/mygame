using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using DevGame.VisualSlice.GenericPreview;
using DevGame.VisualSlice.EditorTools;

public static class GenericRecord
{
    public static async Task<object> Main()
    {
        if(!EditorApplication.isPlaying)throw new InvalidOperationException("GENERIC_PLAY_REQUIRED");
        var preview=UnityEngine.Object.FindFirstObjectByType<GenericSamplePreview>();var a=preview.Actor;var camera=preview.SourceCamera;var bones=a.GetComponentsInChildren<Transform>().ToDictionary(t=>t.name,t=>t);
        var position=camera.transform.position;var rotation=camera.transform.rotation;float fov=camera.fieldOfView;bool msaa=camera.allowMSAA,hdr=camera.allowHDR,async=ShaderUtil.allowAsyncCompilation;var path=camera.renderingPath;var previousTarget=camera.targetTexture;var previousActive=RenderTexture.active;
        var d=new RenderTextureDescriptor(720,1000,RenderTextureFormat.ARGB32,24){msaaSamples=4,sRGB=true};if(SystemInfo.GetRenderTextureSupportedMSAASampleCount(d)!=4)throw new InvalidOperationException("GENERIC_MSAA4_REQUIRED");var render=new RenderTexture(d);d.msaaSamples=1;d.depthBufferBits=0;var resolved=new RenderTexture(d);var image=new Texture2D(720,1000,TextureFormat.RGB24,false);var records=new List<object>();
        try
        {
            camera.allowMSAA=true;camera.allowHDR=false;camera.renderingPath=RenderingPath.Forward;camera.fieldOfView=32;ShaderUtil.allowAsyncCompilation=false;
            if(!render.Create()||!resolved.Create())throw new InvalidOperationException("GENERIC_RT_FAILED");
            foreach(string view in new[]{"front","side"})
            {
                typeof(GenericSamplePreview).GetField("start",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(preview,Time.time-2.5f);a.Play("Idle",0,0);a.Update(0);
                string output=OwnerKolyaGenericSample.Output+"/play-"+view;Directory.CreateDirectory(output);float start=Time.time;
                for(int frame=0;frame<85;frame++)
                {
                    await Task.Delay(67);
                    Vector3 offset=view=="side"?new Vector3(3.7f,1.05f,.12f):new Vector3(2.5f,1.2f,4f);
                    camera.transform.position=preview.transform.position+offset;camera.transform.LookAt(preview.transform.position+new Vector3(0,.95f,0));
                    camera.targetTexture=render;camera.Render();render.ResolveAntiAliasedSurface(resolved);RenderTexture.active=resolved;image.ReadPixels(new Rect(0,0,720,1000),0,0);image.Apply();File.WriteAllBytes(output+"/"+frame.ToString("D4")+".png",image.EncodeToPNG());
                    records.Add(new{view,frame,time=Time.time-start,elapsed=preview.Elapsed,preview.Walking,normalized=a.GetCurrentAnimatorStateInfo(0).normalizedTime,clips=a.GetCurrentAnimatorClipInfo(0).Select(c=>new{name=c.clip.name,c.weight}).ToArray(),root=new[]{preview.transform.position.x,preview.transform.position.y,preview.transform.position.z},hips=new[]{bones["jnt_hips"].position.x,bones["jnt_hips"].position.y,bones["jnt_hips"].position.z},feet=new[]{"jnt_l_foot","jnt_r_foot","jnt_l_toe_base","jnt_r_toe_base"}.Select(n=>new{name=n,position=new[]{bones[n].position.x,bones[n].position.y,bones[n].position.z}}).ToArray(),actualRenderer="SkinnedMeshRenderer",skinPolicy=QualitySettings.skinWeights.ToString(),a.applyRootMotion});
                }
            }
        }
        finally{camera.transform.SetPositionAndRotation(position,rotation);camera.fieldOfView=fov;camera.allowMSAA=msaa;camera.allowHDR=hdr;camera.renderingPath=path;camera.targetTexture=previousTarget;RenderTexture.active=previousActive;ShaderUtil.allowAsyncCompilation=async;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(render);UnityEngine.Object.DestroyImmediate(resolved);}
        File.WriteAllText(OwnerKolyaGenericSample.Output+"/play-recording.json",JsonConvert.SerializeObject(records,Formatting.Indented));return new{frames=records.Count,play=EditorApplication.isPlaying};
    }
}
