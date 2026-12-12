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

namespace DevGame.V01.CharacterNetworkSlice.EditorTools
{
    /// <summary>Actual Animator/CPU skin r4; отдельные instances, без записи сцен или исходных клипов.</summary>
    public static class NaturalForwardAttempt2Probe
    {
        private const string Output="/Users/vokinsilok/DevGame/work/v01/character-presentation/r4/attempt2/";
        private const string Art="Assets/DevGame/VisualSlice/Content/ModelPorting/";
        private static float[] V(Vector3 v)=>new[]{v.x,v.y,v.z};
        private static float[] Q(Quaternion q)=>new[]{q.x,q.y,q.z,q.w};
        public static void Run()
        {
            if(!Application.isBatchMode||SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)throw new InvalidOperationException("CHAR_R4_HEADLESS_REQUIRED");
            if(File.Exists(Output+"actual.json"))throw new InvalidOperationException("CHAR_R4_OUTPUT_EXISTS");
            var original=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>("Assets/DevGame/V01/CharacterNetworkSlice/FirstServerMale.asset");
            var clips=new[]{"OwnerKolyaGenericV1/Idle.anim","OwnerKolyaGenericV1/Walk.anim","OwnerKolyaJogV2/Jog.anim","OwnerKolyaRunV1/Run.anim"}.Select(p=>AssetDatabase.LoadAssetAtPath<AnimationClip>(Art+p)).ToArray();
            var rows=new List<object>();var summaries=new List<object>();var restores=new List<object>();var clocks=new List<object>();
            foreach(float speed in new[]{0f,.2f,1.75f,3.49f,3.5f,3.51f,4.75f,5.99f,6f,6.6f})
            {
                var scene=EditorSceneManager.NewPreviewScene();var model=UnityEngine.Object.Instantiate(original.modelPrefab);UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(model,scene);
                var a=model.GetComponentInChildren<Animator>();var skin=model.GetComponentInChildren<SkinnedMeshRenderer>();var bones=model.GetComponentsInChildren<Transform>();
                var positions=bones.Select(t=>t.localPosition).ToArray();var rotations=bones.Select(t=>t.localRotation).ToArray();var scales=bones.Select(t=>t.localScale).ToArray();
                try
                {
                    using(var sample=new NaturalForwardAttempt2Sample(a,skin,clips,new[]{27225,27386}))
                    {
                        var initial=NaturalForwardAttempt2Sample.BlendWeights(speed);int main=1;for(int i=2;i<4;i++)if(initial[i]>initial[main])main=i;
                        float cycle=speed==0?4:1/NaturalForwardAttempt2Sample.MovingFrequency(speed);
                        // 121 фаз как в r3 плюс независимый natural-clock sweep на mixed скоростях.
                        int count=(speed==.2f||speed==4.75f)?841:121;float dt=count==841?.01f:cycle/120;
                        float minSole=float.PositiveInfinity,maxCorrection=0,maxReach=0,maxDrift=0;int boundFailures=0;bool finite=true;
                        var episodeStart=new Vector3[2];var previousCentral=new bool[2];int episodes=0;
                        var first=Array.Empty<Vector3>();float loop=0;float[] times=null;
                        for(int n=0;n<count;n++)
                        {
                            float time=n*dt;sample.Evaluate(time,speed,n==0?0:dt,Vector3.forward*speed*(n==0?0:dt));
                            var vertices=sample.Vertices;finite&=vertices.All(v=>float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z));
                            if(n==0)first=vertices;if(n==120)loop=vertices.Select((v,i)=>Vector3.Distance(v,first[i])).Max();
                            var proxies=sample.Proxies;times=sample.ClipTimes.Select(t=>(float)t).ToArray();
                            int dominant=1;for(int i=2;i<4;i++)if(sample.Weights[i]>sample.Weights[dominant])dominant=i;
                            float duration=dominant==2?.7f:.6f,stance=sample.Weights[3]>0?1f/6:.28f;
                            var central=new bool[2];
                            for(int side=0;side<2;side++)
                            {
                                float phase=Mathf.Repeat(times[dominant]/duration+side*.5f,1);
                                central[side]=speed>0&&phase>=.025f&&phase<=stance-.025f;
                                var world=proxies[side]+Vector3.forward*speed*time;world.y=0;
                                if(central[side]&&!previousCentral[side]){episodeStart[side]=world;episodes++;}
                                if(central[side])maxDrift=Mathf.Max(maxDrift,Vector3.Distance(world,episodeStart[side]));
                                previousCentral[side]=central[side];
                            }
                            minSole=Mathf.Min(minSole,sample.SoleHeights.Min());maxCorrection=Mathf.Max(maxCorrection,sample.MaximumRequestedCorrection);maxReach=Mathf.Max(maxReach,sample.MaximumReachError);if(!sample.CorrectionWithinBound)boundFailures++;
                            rows.Add(new{speed,n,time,clipTimes=times,weights=sample.Weights,sole=sample.SoleHeights,proxies=proxies.Select(V).ToArray(),central,correction=sample.MaximumRequestedCorrection,withinBound=sample.CorrectionWithinBound,reachError=sample.MaximumReachError,finite});
                            if(speed==.2f&&(n==0||n==70||n==400||n==800))clocks.Add(new{time,clipTimes=times,idleNormalized=times[0]/4,spineRotation=Q(bones.Single(t=>t.name=="jnt_spine_03").localRotation)});
                        }
                        summaries.Add(new{speed,count,dt,minSole,maxCorrection,maxReach,maxCentralDrift=maxDrift,episodes,boundFailures,finite,meshDeltaAfter120=loop,loopInterpretation=count==121?"all-independent-clock composite need not close at one gait cycle":"mixed long sweep; sample120 is not a full common loop",lastClipTimes=times});
                    }
                }
                finally
                {
                    a.enabled=false;
                    for(int i=0;i<bones.Length;i++){bones[i].localPosition=positions[i];bones[i].localRotation=rotations[i];bones[i].localScale=scales[i];}
                    restores.Add(new{speed,maxPosition=bones.Select((t,i)=>Vector3.Distance(t.localPosition,positions[i])).Max(),maxAngle=bones.Select((t,i)=>Quaternion.Angle(t.localRotation,rotations[i])).Max(),maxScale=bones.Select((t,i)=>Vector3.Distance(t.localScale,scales[i])).Max()});
                    UnityEngine.Object.DestroyImmediate(model);EditorSceneManager.ClosePreviewScene(scene);
                }
            }
            File.WriteAllText(Output+"actual.json",JsonConvert.SerializeObject(new{unity=Application.unityVersion,graphics=SystemInfo.graphicsDeviceType.ToString(),sample="r4-natural-idle-synced-moving-bounded-contact-ik",clipNames=clips.Select(c=>c.name).ToArray(),clipLengths=clips.Select(c=>c.length).ToArray(),maximumCorrection=NaturalForwardAttempt2Sample.MaximumCorrection,rootMotion=false,rows,summaries,clocks,restores},Formatting.Indented));
            Debug.Log("CHAR_R4_PROBE_COMPLETE");
        }
    }
}
