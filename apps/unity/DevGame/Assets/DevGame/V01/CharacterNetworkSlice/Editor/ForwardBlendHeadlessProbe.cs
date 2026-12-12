using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DevGame.V01.Presentation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.V01.CharacterNetworkSlice.EditorTools
{
    /// <summary>Изолированный CPU probe: не рендерит кадры и не меняет сохранённые сцены.</summary>
    public static class ForwardBlendHeadlessProbe
    {
        private const string Root="Assets/DevGame/V01/CharacterNetworkSlice/";
        private const string Output="/Users/vokinsilok/DevGame/work/v01/character-presentation/r3/headless-r1/";
        private static float[] V(Vector3 v)=>new[]{v.x,v.y,v.z};
        private static bool Finite(Vector3 v)=>float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z);
        public static void PhaseDetail()
        {
            if(!Application.isBatchMode || SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("CHAR_R3_HEADLESS_REQUIRED");
            if(File.Exists(Output+"phase-detail.json"))throw new InvalidOperationException("CHAR_R3_OUTPUT_EXISTS");
            var profile=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>(Root+"FirstServerMaleR3.asset");
            var scene=EditorSceneManager.NewPreviewScene();var model=UnityEngine.Object.Instantiate(profile.modelPrefab);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(model,scene);
            var a=model.GetComponentInChildren<Animator>();var bones=a.GetComponentsInChildren<Transform>();
            var spine=bones.Single(t=>t.name=="jnt_spine_03");var hips=bones.Single(t=>t.name=="jnt_hips");
            var endpoint=new List<object>();var low=new List<object>();var wrap=new List<object>();
            try
            {
                a.runtimeAnimatorController=profile.controller;a.applyRootMotion=false;a.cullingMode=AnimatorCullingMode.AlwaysAnimate;a.enabled=true;a.Rebind();a.Update(0);
                foreach(float speed in new[]{0f,3.5f,6f})foreach(float phase in new[]{.25f,.5f,.75f})
                {
                    a.enabled=true;a.SetFloat("Speed",speed);a.SetFloat("Phase",phase);a.Update(0);
                    var pos=bones.Select(t=>t.localPosition).ToArray();var rot=bones.Select(t=>t.localRotation).ToArray();
                    var clip=a.GetCurrentAnimatorClipInfo(0).Single(c=>c.weight>.99f).clip;
                    a.enabled=false;clip.SampleAnimation(a.gameObject,phase*clip.length);
                    endpoint.Add(new{speed,phase,clip=clip.name,maxPosition=bones.Select((t,i)=>Vector3.Distance(t.localPosition,pos[i])).Max(),maxAngle=bones.Select((t,i)=>Quaternion.Angle(t.localRotation,rot[i])).Max()});
                }
                a.enabled=true;a.Rebind();a.Update(0);var policy=new ForwardBlendPolicy();
                var f=policy.Step(.2f,.2f,1,.001f,true,false,profile.BlendConfiguration);float frequency=f.JogRate/.7f;
                for(int n=0;n<=8;n++)
                {
                    float phase=n*.25f;a.SetFloat("Speed",.2f);a.SetFloat("Phase",phase);a.Update(0);
                    low.Add(new{time=phase/frequency,phase,spinePosition=V(spine.localPosition),spineRotation=new[]{spine.localRotation.x,spine.localRotation.y,spine.localRotation.z,spine.localRotation.w},hipsPosition=V(hips.localPosition),clips=a.GetCurrentAnimatorClipInfo(0).Select(c=>new{name=c.clip.name,c.weight}).ToArray()});
                }
                foreach(float speed in new[]{.2f,3.5f,4.75f,6f})
                {
                    a.SetFloat("Speed",speed);a.SetFloat("Phase",.9999f);a.Update(0);var p=bones.Select(t=>t.localPosition).ToArray();var q=bones.Select(t=>t.localRotation).ToArray();
                    a.SetFloat("Phase",.0001f);a.Update(0);wrap.Add(new{speed,maxPosition=bones.Select((t,i)=>Vector3.Distance(t.localPosition,p[i])).Max(),maxAngle=bones.Select((t,i)=>Quaternion.Angle(t.localRotation,q[i])).Max()});
                }
                File.WriteAllText(Output+"phase-detail.json",JsonConvert.SerializeObject(new{endpoint,lowSpeedTorso=low,wrap,method="actual Animator.Update(0) with external timeParameter; endpoint compared with exact AnimationClip.SampleAnimation; normalizedTime is state clock, not external motion time",idleNaturalFrequency=.25f,movingFrequency=frequency},Formatting.Indented));
                Debug.Log("CHAR_R3_PHASE_DETAIL_COMPLETE");
            }
            finally{UnityEngine.Object.DestroyImmediate(model);EditorSceneManager.ClosePreviewScene(scene);}
        }
        public static void Run()
        {
            if(!Application.isBatchMode || SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("CHAR_R3_HEADLESS_REQUIRED");
            if(File.Exists(Output+"animator-samples.json"))throw new InvalidOperationException("CHAR_R3_OUTPUT_EXISTS");
            if(!File.Exists(Root+"ContinuousForwardR3.controller"))ForwardBlendAuthoring.CreateControllerAndProfile();
            var profile=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>(Root+"FirstServerMaleR3.asset");
            if(profile==null || profile.modelPrefab==null || !profile.continuousForwardBlend)throw new InvalidOperationException("CHAR_R3_PROFILE_REQUIRED");
            var scene=EditorSceneManager.NewPreviewScene();
            var model=UnityEngine.Object.Instantiate(profile.modelPrefab);UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(model,scene);
            var a=model.GetComponentInChildren<Animator>();var skin=model.GetComponentInChildren<SkinnedMeshRenderer>();
            if(a==null||skin==null)throw new InvalidOperationException("CHAR_R3_ANIMATOR_SMR_REQUIRED");
            var bones=model.GetComponentsInChildren<Transform>();var positions=bones.Select(t=>t.localPosition).ToArray();
            var rotations=bones.Select(t=>t.localRotation).ToArray();var scales=bones.Select(t=>t.localScale).ToArray();
            var oldController=a.runtimeAnimatorController;bool oldEnabled=a.enabled;var mesh=new Mesh();
            var samples=new List<object>();var summaries=new List<object>();var checkpoints=new List<object>();
            var controller=(AnimatorController)profile.controller;var state=controller.layers[0].stateMachine.defaultState;
            try
            {
                a.enabled=false;skin.BakeMesh(mesh);var bind=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();
                var soles=new[]{Enumerable.Range(0,bind.Length).Where(i=>bind[i].y<.045f&&bind[i].x<-.08f).ToArray(),Enumerable.Range(0,bind.Length).Where(i=>bind[i].y<.045f&&bind[i].x>.08f).ToArray()};
                var rig=JObject.Parse(File.ReadAllText("/Users/vokinsilok/DevGame/assets-source/visual-slice/animations/owner-kolya-jog-v2/RIG_CONTRACT.json"));
                var ids=((JArray)rig["contactAnchorIndices"]).Select(x=>(int)x).ToArray();
                var feet=new[]{bones.Single(t=>t.name=="jnt_l_foot"),bones.Single(t=>t.name=="jnt_r_foot")};
                var locals=feet.Select((t,i)=>t.InverseTransformPoint(bind[ids[i]])).ToArray();
                a.runtimeAnimatorController=controller;a.applyRootMotion=false;a.cullingMode=AnimatorCullingMode.AlwaysAnimate;a.enabled=true;a.Rebind();a.Update(0);
                var speeds=new[]{0f,.2f,1.75f,3.49f,3.5f,3.51f,4.75f,5.99f,6f,6.6f};
                foreach(float speed in speeds)
                {
                    var policy=new ForwardBlendPolicy();var frame=policy.Step(speed,speed,1,.001f,true,false,profile.BlendConfiguration);
                    float frequency=speed==0?.25f:frame.JogWeight>0?frame.JogRate/.7f:frame.RunRate/.6f;
                    var stance=new[]{new List<Vector3>(),new List<Vector3>()};float minY=float.PositiveInfinity,maxSole=float.NegativeInfinity,maxProxyError=0;
                    bool finite=true;Vector3[] first=null;float loop=0;float[] phaseValues={.25f,.5f,.75f,.99f,1.01f};
                    foreach(float phase in phaseValues)
                    {
                        a.SetFloat("Speed",speed);a.SetFloat("Phase",phase);a.Update(0);skin.BakeMesh(mesh);
                        checkpoints.Add(new{speed,requestedPhase=phase,actualParameter=a.GetFloat("Phase"),normalized=a.GetCurrentAnimatorStateInfo(0).normalizedTime,
                            clips=a.GetCurrentAnimatorClipInfo(0).Select(c=>new{name=c.clip.name,c.weight,length=c.clip.length}).ToArray(),anchor=ids.Select(i=>V(skin.transform.TransformPoint(mesh.vertices[i]))).ToArray()});
                    }
                    for(int n=0;n<=120;n++)
                    {
                        float phase=n/120f,time=phase/frequency;
                        a.SetFloat("Speed",speed);a.SetFloat("Phase",phase);a.Update(0);skin.BakeMesh(mesh);
                        var raw=mesh.vertices;finite&=raw.All(Finite);if(n==0)first=(Vector3[])raw.Clone();if(n==120)loop=raw.Select((v,i)=>Vector3.Distance(v,first[i])).Max();
                        var anchors=ids.Select(i=>skin.transform.TransformPoint(raw[i])).ToArray();
                        var proxy=feet.Select((t,i)=>t.TransformPoint(locals[i])).ToArray();
                        var sole=soles.Select(indices=>indices.Min(i=>skin.transform.TransformPoint(raw[i]).y)).ToArray();
                        for(int side=0;side<2;side++)
                        {
                            float localPhase=Mathf.Repeat(phase+side*.5f,1);float end=speed<=3.5f?.255f:1f/6-.025f;
                            bool central=localPhase>=.025f&&localPhase<=end;
                            minY=Mathf.Min(minY,sole[side]);maxProxyError=Mathf.Max(maxProxyError,Vector3.Distance(proxy[side],anchors[side]));
                            if(central){var point=proxy[side]+Vector3.forward*speed*time;point.y=0;stance[side].Add(point);maxSole=Mathf.Max(maxSole,sole[side]);}
                        }
                        samples.Add(new{speed,n,phase,time,normalized=a.GetCurrentAnimatorStateInfo(0).normalizedTime,parameter=a.GetFloat("Phase"),
                            clips=a.GetCurrentAnimatorClipInfo(0).Select(c=>new{name=c.clip.name,c.weight}).ToArray(),sole,anchors=anchors.Select(V).ToArray(),proxies=proxy.Select(V).ToArray(),finite=raw.All(Finite)});
                    }
                    // Для правой опоры диапазон .5.. не пересекает wrap. Для левой исключён дубль фазы 1.
                    var drift=stance.Select(points=>points.Count==0?0:points.Max(p=>Vector3.Distance(p,points[0]))).ToArray();
                    summaries.Add(new{speed,frequency,idleRate=frame.IdleWeight>0?frequency*4:0,frame.IdleWeight,frame.JogWeight,frame.RunWeight,frame.JogRate,frame.RunRate,
                        finite,minSoleY=minY,maxCentralSoleY=maxSole,maxProxyError,centralProxyXZDrift=drift,loopMeshLocal=loop});
                }
                var stopPolicy=new ForwardBlendPolicy();stopPolicy.Step(3.5f,3.5f,1,.016f,true,false,profile.BlendConfiguration);
                var stop=new List<object>();for(int n=0;n<8;n++){var f=stopPolicy.Step(0,1,1,.016f,true,false,profile.BlendConfiguration);a.SetFloat("Speed",f.Speed);a.SetFloat("Phase",f.Phase);a.Update(0);stop.Add(new{n,mode=f.Mode.ToString(),f.Speed,f.Phase,clips=a.GetCurrentAnimatorClipInfo(0).Select(c=>new{name=c.clip.name,c.weight}).ToArray()});}
                File.WriteAllText(Output+"animator-samples.json",JsonConvert.SerializeObject(new{unity=Application.unityVersion,graphics=SystemInfo.graphicsDeviceType.ToString(),state.timeParameter,state.timeParameterActive,a.isInitialized,a.isHuman,a.applyRootMotion,meshVertices=skin.sharedMesh.vertexCount,anchorIndices=ids,soleCounts=soles.Select(s=>s.Length).ToArray(),checkpoints,summaries,samples,stop},Formatting.Indented));
                Debug.Log("CHAR_R3_HEADLESS_PROBE_COMPLETE");
            }
            finally
            {
                a.enabled=false;a.runtimeAnimatorController=oldController;
                for(int i=0;i<bones.Length;i++){bones[i].localPosition=positions[i];bones[i].localRotation=rotations[i];bones[i].localScale=scales[i];}
                File.WriteAllText(Output+"restore.json",JsonConvert.SerializeObject(new{maxPosition=bones.Select((t,i)=>Vector3.Distance(t.localPosition,positions[i])).Max(),maxAngle=bones.Select((t,i)=>Quaternion.Angle(t.localRotation,rotations[i])).Max(),maxScale=bones.Select((t,i)=>Vector3.Distance(t.localScale,scales[i])).Max(),previewScene=true,persistedScene=false},Formatting.Indented));
                a.enabled=oldEnabled;UnityEngine.Object.DestroyImmediate(mesh);UnityEngine.Object.DestroyImmediate(model);EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
