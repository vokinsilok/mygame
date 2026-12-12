using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Newtonsoft.Json;
using DevGame.VisualSlice.EditorTools;

public static class CalibrationSmoke
{
    public static async Task<object> Main()
    {
        if(EditorApplication.isPlaying||UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path!=OwnerKolyaCalibration.Scene)throw new InvalidOperationException("CALIBRATION_SCENE_REQUIRED");
        var target=UnityEngine.Object.FindFirstObjectByType<Animator>();var targetRoot=target.transform.parent.gameObject;
        var old=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(OwnerKolyaRigValidation.Root+"/OwnerKolyaRigV1.prefab"));old.name="Before / временный контроль";old.SetActive(false);
        var camera=UnityEngine.Object.FindFirstObjectByType<Camera>();var cp=camera.transform.position;var cr=camera.transform.rotation;float cf=camera.fieldOfView;
        bool msaa=camera.allowMSAA,hdr=camera.allowHDR,async=ShaderUtil.allowAsyncCompilation;var rp=camera.renderingPath;var ct=camera.targetTexture;var active=RenderTexture.active;
        var transforms=target.GetComponentsInChildren<Transform>();var positions=transforms.Select(t=>t.localPosition).ToArray();var rotations=transforms.Select(t=>t.localRotation).ToArray();var scales=transforms.Select(t=>t.localScale).ToArray();
        Action restore=()=>{for(int i=0;i<transforms.Length;i++){transforms[i].localPosition=positions[i];transforms[i].localRotation=rotations[i];transforms[i].localScale=scales[i];}};
        var skin=target.GetComponentInChildren<SkinnedMeshRenderer>();bool offscreen=skin.updateWhenOffscreen;var oldSkin=old.GetComponentInChildren<SkinnedMeshRenderer>();bool oldOffscreen=oldSkin.updateWhenOffscreen;
        var records=new List<object>();var handler=new HumanPoseHandler(target.avatar,target.transform);var source=old.GetComponentInChildren<Animator>();var sourceHandler=new HumanPoseHandler(source.avatar,source.transform);
        Directory.CreateDirectory(OwnerKolyaCalibration.Output+"/frames");
        Func<string,Vector3,Vector3,int,int,float,Task> capture=async(name,pos,look,width,height,fov)=>{
            camera.transform.position=pos;camera.transform.LookAt(look);camera.fieldOfView=fov;EditorApplication.QueuePlayerLoopUpdate();SceneView.RepaintAll();await Task.Delay(200);
            var d=new RenderTextureDescriptor(width,height,RenderTextureFormat.ARGB32,24){msaaSamples=4,sRGB=true};if(SystemInfo.GetRenderTextureSupportedMSAASampleCount(d)!=4)throw new InvalidOperationException("CALIBRATION_MSAA4_REQUIRED");
            var render=new RenderTexture(d);d.msaaSamples=1;d.depthBufferBits=0;var resolved=new RenderTexture(d);var image=new Texture2D(width,height,TextureFormat.RGB24,false);
            try{if(!render.Create()||!resolved.Create())throw new InvalidOperationException("CALIBRATION_RT_FAILED");camera.targetTexture=render;camera.Render();render.ResolveAntiAliasedSurface(resolved);RenderTexture.active=resolved;image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();File.WriteAllBytes(OwnerKolyaCalibration.Output+"/frames/"+name+".png",image.EncodeToPNG());}
            finally{camera.targetTexture=null;RenderTexture.active=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(render);UnityEngine.Object.DestroyImmediate(resolved);}
        };
        try
        {
            camera.allowMSAA=true;camera.allowHDR=false;camera.renderingPath=RenderingPath.Forward;ShaderUtil.allowAsyncCompilation=false;skin.updateWhenOffscreen=true;oldSkin.updateWhenOffscreen=true;
            foreach(string state in new[]{"bind","before-roundtrip","after-roundtrip","retarget-hand","retarget-elbow","retarget-crouch"})
            {
                restore();bool before=state=="before-roundtrip";targetRoot.SetActive(!before);old.SetActive(before);
                if(before){var p=new HumanPose();sourceHandler.GetHumanPose(ref p);sourceHandler.SetHumanPose(ref p);}
                else if(state=="after-roundtrip"){var p=new HumanPose();handler.GetHumanPose(ref p);handler.SetHumanPose(ref p);}
                else if(state.StartsWith("retarget"))
                {
                    // Малый fixture HumanPose, а не игровой AnimationClip или авторский locomotion.
                    var fixture=new HumanPose();sourceHandler.GetHumanPose(ref fixture);fixture.muscles=new float[HumanTrait.MuscleCount];
                    Action<string,float> set=(n,v)=>fixture.muscles[Array.IndexOf(HumanTrait.MuscleName,n)]=v;
                    foreach(string side in new[]{"Left","Right"})
                    {
                        set(side+" Arm Down-Up",-.2f);set(side+" Forearm Stretch",.7f);set(side+" Lower Leg Stretch",.9f);
                        if(state=="retarget-hand")for(int i=55;i<fixture.muscles.Length;i++)if(HumanTrait.MuscleName[i].Contains("Stretched"))fixture.muscles[i]=-.6f;
                        if(state=="retarget-elbow"){set(side+" Forearm Stretch",-.5f);set(side+" Arm Front-Back",.3f);}
                        if(state=="retarget-crouch"){set(side+" Upper Leg Front-Back",.7f);set(side+" Lower Leg Stretch",-.7f);set(side+" Foot Up-Down",.1f);}
                    }
                    sourceHandler.SetHumanPose(ref fixture);var transfer=new HumanPose();sourceHandler.GetHumanPose(ref transfer);handler.SetHumanPose(ref transfer);var readback=new HumanPose();handler.GetHumanPose(ref readback);
                    records.Add(new{state,source=source.avatar.name,target=target.avatar.name,sourceAvatarValid=source.avatar.isValid,targetAvatarValid=target.avatar.isValid,allMusclesPresent=transfer.muscles.Length==95,finite=readback.muscles.All(float.IsFinite),maxMuscleDifference=transfer.muscles.Select((v,i)=>Math.Abs(v-readback.muscles[i])).Max(),note="HumanPose sourceAvatar→targetAvatar; quality acceptance не следует из успешного API"});
                }
                var actor=before?source:target;var renderSkin=actor.GetComponentInChildren<SkinnedMeshRenderer>();
                if(state=="retarget-crouch")
                {
                    var mesh=new Mesh();try{renderSkin.BakeMesh(mesh);float sole=mesh.vertices.Select(renderSkin.transform.TransformPoint).Min(p=>p.y);actor.GetBoneTransform(HumanBodyBones.Hips).position-=Vector3.up*sole;}finally{UnityEngine.Object.DestroyImmediate(mesh);}
                }
                await capture(state+"-full",new Vector3(2.4f,1.25f,3.5f),new Vector3(0,.95f,0),1280,1600,33);
                if(state=="bind"||state.Contains("roundtrip")||state=="retarget-hand")
                {
                    var bones=actor.GetComponentsInChildren<Transform>().ToDictionary(t=>t.name,t=>t);var hand=(bones["jnt_r_hand_middle_01"].position+bones["jnt_r_hand_middle_03"].position)*.5f;
                    await capture(state+"-hand",hand+new Vector3(.38f,.2f,.48f),hand,1100,1000,30);
                }
            }
        }
        finally
        {
            restore();targetRoot.SetActive(true);skin.updateWhenOffscreen=offscreen;oldSkin.updateWhenOffscreen=oldOffscreen;handler.Dispose();sourceHandler.Dispose();UnityEngine.Object.DestroyImmediate(old);
            camera.transform.SetPositionAndRotation(cp,cr);camera.fieldOfView=cf;camera.allowMSAA=msaa;camera.allowHDR=hdr;camera.renderingPath=rp;camera.targetTexture=ct;RenderTexture.active=active;ShaderUtil.allowAsyncCompilation=async;
        }
        File.WriteAllText(OwnerKolyaCalibration.Output+"/retarget-smoke.json",JsonConvert.SerializeObject(records,Formatting.Indented));return new{poses=6,frames=10,records};
    }
}
