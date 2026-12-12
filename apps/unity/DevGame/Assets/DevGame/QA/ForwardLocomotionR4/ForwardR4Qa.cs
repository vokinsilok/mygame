using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DevGame.V01.Presentation;
using DevGame.V01.Presentation.R4;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.QA.ForwardR4
{
    /// <summary>Независимая диагностика замороженного sample: исходный repro сохраняется отдельно.</summary>
    [InitializeOnLoad]
    public static class ForwardR4Qa
    {
        const string Out="/Users/vokinsilok/DevGame/work/v01/qa/forward-locomotion-r4/r1/";
        const string Pending=Out+"pending.flag";
        static ForwardR4Qa(){if(File.Exists(Pending))EditorApplication.playModeStateChanged+=State;}
        static void State(PlayModeStateChange s){if(s==PlayModeStateChange.EnteredPlayMode&&File.Exists(Pending)){File.Delete(Pending);Render();}}
        static float[] V(Vector3 p)=>new[]{p.x,p.y,p.z};
        static AnimationClip[] Clips()=>new[]{"OwnerKolyaGenericV1/Idle.anim","OwnerKolyaGenericV1/Walk.anim","OwnerKolyaJogV2/Jog.anim","OwnerKolyaRunV1/Run.anim"}.Select(p=>AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/DevGame/VisualSlice/Content/ModelPorting/"+p)).ToArray();
        static GameObject Model()=>UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>("Assets/DevGame/V01/CharacterNetworkSlice/FirstServerMale.asset").modelPrefab);
        static float Original(float t){if(t<.5f)return 0;if(t<1.5f)return (t-.5f)*1.75f;if(t<2)return 1.75f;if(t<3)return 1.75f+(t-2)*1.75f;if(t<3.5f)return 3.5f;if(t<4.5f)return 3.5f+(t-3.5f)*1.25f;if(t<5)return 4.75f;if(t<6)return 4.75f+(t-5)*1.25f;if(t<6.5f)return 6;if(t<8)return (8-t)/1.5f*6;return 0;}
        static float Abrupt(float t)=>t<.5f?0:t<2?1.75f:t<3.5f?3.5f:t<5?4.75f:t<6.5f?6:0;
        static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
        public static void Run()
        {
            if(File.Exists(Out+"cpu.json"))throw new InvalidOperationException("QA_OUTPUT_EXISTS");
            Cpu();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene,"Assets/DevGame/QA/ForwardLocomotionR4/ForwardR4QaScene.unity");
            File.WriteAllText(Pending,"own QA render");EditorApplication.playModeStateChanged+=State;EditorApplication.isPlaying=true;
        }
        static void Cpu()
        {
            var specs=new[]{("original24",24,9f,true,false,-1f),("original24_raw",24,9f,false,false,-1f),("original60_tau01",60,9f,true,true,-1f),("abrupt60",60,9f,true,false,-2f),("jog120",120,4.2f,true,false,3.5f),("jog120_raw",120,4.2f,false,false,3.5f),("mid120_long",120,16.8f,true,false,4.75f),("idle60",60,4f,true,false,0f),("run120",120,3.6f,true,false,6f)};
            var output=new List<object>();
            foreach(var spec in specs)
            {
                var scene=EditorSceneManager.NewPreviewScene();var model=Model();SceneManager.MoveGameObjectToScene(model,scene);
                var a=model.GetComponentInChildren<Animator>();var skin=model.GetComponentInChildren<SkinnedMeshRenderer>();var bones=model.GetComponentsInChildren<Transform>();var knees=bones.Where(x=>x.name=="jnt_l_leg"||x.name=="jnt_r_leg").ToArray();
                var previous=bones.Select(x=>x.localRotation).ToArray();var oldKnee=knees.Select(x=>x.position).ToArray();var initialPos=bones.Select(x=>x.localPosition).ToArray();var initialScale=bones.Select(x=>x.localScale).ToArray();var initialRot=previous.ToArray();
                var rows=new List<object>();var start=new Vector3[2];var lastCentral=new bool[2];var drift=new float[2];float speed=0;Vector3 world=Vector3.zero;Vector3[] first=null;float endpointLoop=0;
                using(var sample=new NaturalForwardAttempt2Sample(a,skin,Clips(),new[]{27225,27386}))
                {
                    int count=Mathf.RoundToInt(spec.Item2*spec.Item3);
                    for(int n=0;n<=count;n++)
                    {
                        float dt=n==0?0:1f/spec.Item2,t=n/(float)spec.Item2,target=spec.Item6>=0?spec.Item6:spec.Item6==-2?Abrupt(t):Original(t);
                        speed=spec.Item5?Mathf.Lerp(speed,target,1-Mathf.Exp(-dt/.10f)):target;
                        var displacement=Vector3.forward*speed*dt;world+=displacement;
                        sample.Evaluate(t,speed,dt,displacement,spec.Item4);
                        var angles=bones.Select((x,i)=>Quaternion.Angle(x.localRotation,previous[i])).ToArray();int worst=Array.IndexOf(angles,angles.Max());
                        var kp=knees.Select(x=>x.position).ToArray();var ks=kp.Select((x,i)=>Vector3.Distance(x,oldKnee[i])).ToArray();
                        var proxies=sample.Proxies;float phase=(float)(sample.ClipTimes[2]/.7f);float stance=sample.Weights[3]>0?1f/6:.28f;var central=new bool[2];
                        for(int side=0;side<2;side++){float ph=Mathf.Repeat(phase+side*.5f,1);central[side]=speed>0&&ph>=.025f&&ph<=stance-.025f;var w=proxies[side]+world;w.y=0;if(central[side]&&!lastCentral[side])start[side]=w;if(central[side])drift[side]=Mathf.Max(drift[side],Vector3.Distance(w,start[side]));lastCentral[side]=central[side];}
                        var verts=sample.Vertices;if(n==0)first=verts;if(spec.Item6==0&&n==count||spec.Item6==3.5f&&n==84||spec.Item6==6&&n==72)endpointLoop=verts.Select((v,i)=>Vector3.Distance(v,first[i])).Max();
                        rows.Add(new{n,t,dt,speed,target,phase,weights=sample.Weights,clipTimes=sample.ClipTimes,central,proxies=proxies.Select(V).ToArray(),sole=sample.SoleHeights,correction=sample.MaximumRequestedCorrection,reach=sample.MaximumReachError,bound=sample.CorrectionWithinBound,finite=verts.All(Finite),maxAngle=n==0?0:angles[worst],bone=bones[worst].name,knees=kp.Select(V).ToArray(),kneeSteps=n==0?new float[2]:ks});
                        previous=bones.Select(x=>x.localRotation).ToArray();oldKnee=kp;
                    }
                }
                a.enabled=false;for(int i=0;i<bones.Length;i++){bones[i].localPosition=initialPos[i];bones[i].localRotation=initialRot[i];bones[i].localScale=initialScale[i];}
                output.Add(new{name=spec.Item1,hz=spec.Item2,duration=spec.Item3,correct=spec.Item4,tau=spec.Item5?.1f:0,rows,maxCentralDrift=drift,endpointLoop,restorePosition=bones.Select((x,i)=>Vector3.Distance(x.localPosition,initialPos[i])).Max(),restoreAngle=bones.Select((x,i)=>Quaternion.Angle(x.localRotation,initialRot[i])).Max(),rootMotion=a.applyRootMotion,vertices=skin.sharedMesh.vertexCount});
                UnityEngine.Object.DestroyImmediate(model);EditorSceneManager.ClosePreviewScene(scene);
            }
            File.WriteAllText(Out+"cpu.json",JsonConvert.SerializeObject(new{unity=Application.unityVersion,method="actual Animator Playables + BakeMesh; stationary instance with known displacement",scenarios=output},Formatting.Indented));
        }
        static async void Render()
        {
            try{await Capture();EditorApplication.isPlaying=false;EditorApplication.delayCall+=()=>EditorApplication.Exit(0);}
            catch(Exception e){File.WriteAllText(Out+"failure.json",JsonConvert.SerializeObject(new{type=e.GetType().Name,message=e.Message}));Debug.LogException(e);EditorApplication.Exit(1);}
        }
        static async System.Threading.Tasks.Task Capture()
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)throw new InvalidOperationException("QA_GPU_REQUIRED");
            var scene=SceneManager.GetActiveScene();if(scene.name!="ForwardR4QaScene")throw new InvalidOperationException("QA_OWN_SCENE_REQUIRED");
            var camera=new GameObject("QA camera").AddComponent<Camera>();camera.fieldOfView=36;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.16f,.18f,.2f);camera.scene=scene;
            var light=new GameObject("QA light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.5f;light.transform.rotation=Quaternion.Euler(45,-30,0);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.position=new Vector3(0,-.03f,15);floor.transform.localScale=new Vector3(20,.06f,80);
            var material=new Material(Shader.Find("Standard"));material.color=new Color(.32f,.34f,.36f);floor.GetComponent<Renderer>().sharedMaterial=material;
            var rt=new RenderTexture(640,720,24,RenderTextureFormat.ARGB32);rt.Create();camera.targetTexture=rt;var image=new Texture2D(640,720,TextureFormat.RGB24,false);var oldActive=RenderTexture.active;int oldCapture=Time.captureFramerate;Time.captureFramerate=24;
            var all=new List<object>();
            try{
                foreach(bool smooth in new[]{false,true})
                {
                    string name=smooth?"smooth24_tau01":"original24";Directory.CreateDirectory(Out+name+"/frames");var model=Model();SceneManager.MoveGameObjectToScene(model,scene);var skin=model.GetComponentInChildren<SkinnedMeshRenderer>();var a=model.GetComponentInChildren<Animator>();var bones=model.GetComponentsInChildren<Transform>();var previous=bones.Select(x=>x.localRotation).ToArray();float speed=0;
                    using(var sample=new NaturalForwardAttempt2Sample(a,skin,Clips(),new[]{27225,27386}))
                    {
                        for(int n=0;n<=216;n++)
                        {
                            float dt=n==0?0:1/24f,t=n/24f,target=Original(t);speed=smooth?Mathf.Lerp(speed,target,1-Mathf.Exp(-dt/.10f)):target;model.transform.position+=Vector3.forward*speed*dt;sample.Evaluate(t,speed,dt,Vector3.zero);
                            var targetCamera=model.transform.position+Vector3.up*.95f;camera.transform.position=targetCamera+new Vector3(4.6f,.5f,2.5f);camera.transform.LookAt(targetCamera);
                            await UnityEngine.Awaitable.EndOfFrameAsync();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,640,720),0,0);image.Apply();File.WriteAllBytes(Out+name+"/frames/frame-"+n.ToString("D4")+".png",image.EncodeToPNG());
                            var angles=bones.Select((x,i)=>Quaternion.Angle(x.localRotation,previous[i])).ToArray();int worst=Array.IndexOf(angles,angles.Max());previous=bones.Select(x=>x.localRotation).ToArray();
                            all.Add(new{name,n,t,speed,visible=skin.isVisible,afterEndOfFrame=true,graphics=SystemInfo.graphicsDeviceType.ToString(),weights=sample.Weights,clipTimes=sample.ClipTimes,correction=sample.MaximumRequestedCorrection,reach=sample.MaximumReachError,sole=sample.SoleHeights,maxAngle=n==0?0:angles[worst],bone=bones[worst].name,rootMotion=a.applyRootMotion});
                        }
                    }
                    UnityEngine.Object.DestroyImmediate(model);
                }
                File.WriteAllText(Out+"render.json",JsonConvert.SerializeObject(new{unity=Application.unityVersion,method="own PlayMode Camera > actual EndOfFrame > ReadPixels; captureFramerate24 simulation clock; not performance",frames=all},Formatting.Indented));
            }finally{Time.captureFramerate=oldCapture;RenderTexture.active=oldActive;camera.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(material);}
        }
    }
}
