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
    /// <summary>Уточнение dt-сходимости и прежней статической матрицы без изменения продукта.</summary>
    public static class ForwardR4Refine
    {
        const string Out="/Users/vokinsilok/DevGame/work/v01/qa/forward-locomotion-r4/r1/";
        static float[] V(Vector3 v)=>new[]{v.x,v.y,v.z};
        public static void Run()
        {
            if(File.Exists(Out+"refine.json"))throw new InvalidOperationException("QA_REFINE_EXISTS");
            var profile=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>("Assets/DevGame/V01/CharacterNetworkSlice/FirstServerMale.asset");
            var clips=new[]{"OwnerKolyaGenericV1/Idle.anim","OwnerKolyaGenericV1/Walk.anim","OwnerKolyaJogV2/Jog.anim","OwnerKolyaRunV1/Run.anim"}.Select(p=>AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/DevGame/VisualSlice/Content/ModelPorting/"+p)).ToArray();
            var rows=new List<object>();
            foreach(int hz in new[]{240,480,960})
            {
                var scene=EditorSceneManager.NewPreviewScene();var model=UnityEngine.Object.Instantiate(profile.modelPrefab);SceneManager.MoveGameObjectToScene(model,scene);var a=model.GetComponentInChildren<Animator>();var skin=model.GetComponentInChildren<SkinnedMeshRenderer>();var bones=model.GetComponentsInChildren<Transform>();var knee=bones.Single(x=>x.name=="jnt_r_leg");var old=bones.Select(x=>x.localRotation).ToArray();var previousKnee=knee.position;
                using(var sample=new NaturalForwardAttempt2Sample(a,skin,clips,new[]{27225,27386}))
                {
                    for(int n=0;n<=Mathf.RoundToInt(.7f*hz);n++)
                    {
                        sample.Evaluate(n/(float)hz,3.5f,n==0?0:1f/hz,Vector3.forward*3.5f*(n==0?0:1f/hz),false);
                        var angles=bones.Select((x,i)=>Quaternion.Angle(x.localRotation,old[i])).ToArray();int worst=Array.IndexOf(angles,angles.Max());
                        rows.Add(new{hz,n,time=n/(float)hz,phase=sample.ClipTimes[2]/.7f,bone=bones[worst].name,maxAngle=n==0?0:angles[worst],rightKnee=V(knee.position),rightKneeStep=n==0?0:Vector3.Distance(knee.position,previousKnee)});old=bones.Select(x=>x.localRotation).ToArray();previousKnee=knee.position;
                    }
                }
                UnityEngine.Object.DestroyImmediate(model);EditorSceneManager.ClosePreviewScene(scene);
            }
            var matrix=new List<object>();
            foreach(float speed in new[]{0f,.2f,1.75f,3.49f,3.5f,3.51f,4.75f,5.99f,6f,6.6f})
            {
                var scene=EditorSceneManager.NewPreviewScene();var model=UnityEngine.Object.Instantiate(profile.modelPrefab);SceneManager.MoveGameObjectToScene(model,scene);var a=model.GetComponentInChildren<Animator>();var skin=model.GetComponentInChildren<SkinnedMeshRenderer>();float minSole=float.PositiveInfinity,maxGap=0,maxDrift=0,maxCorrection=0,maxReach=0,maxRetime=0,idleError=0;int bounds=0,visibilityFail=0;bool finite=true;var starts=new Vector3[2];var oldCentral=new bool[2];
                float cycle=speed==0?4:1/NaturalForwardAttempt2Sample.MovingFrequency(speed),dt=cycle/120;Vector3 world=Vector3.zero;
                using(var sample=new NaturalForwardAttempt2Sample(a,skin,clips,new[]{27225,27386}))
                {
                    for(int n=0;n<=120;n++)
                    {
                        float delta=n==0?0:dt;world+=Vector3.forward*speed*delta;var previousTimes=sample.ClipTimes;sample.Evaluate(n*dt,speed,delta,Vector3.forward*speed*delta);
                        var ts=sample.ClipTimes;for(int clip=2;clip<=3;clip++)if(delta>0&&sample.Weights[clip]>0)maxRetime=Mathf.Max(maxRetime,Mathf.Abs((float)(ts[clip]-previousTimes[clip])/delta-1));idleError=Mathf.Max(idleError,Mathf.Abs((float)ts[0]-n*dt));
                        var p=sample.Proxies;float phase=(float)(ts[2]/.7f),stance=sample.Weights[3]>0?1f/6:.28f;
                        for(int side=0;side<2;side++){float ph=Mathf.Repeat(phase+side*.5f,1);bool central=speed>0&&ph>=.025f&&ph<=stance-.025f;var wp=p[side]+world;wp.y=0;if(central&&!oldCentral[side])starts[side]=wp;if(central){maxDrift=Mathf.Max(maxDrift,Vector3.Distance(wp,starts[side]));maxGap=Mathf.Max(maxGap,sample.SoleHeights[side]);}oldCentral[side]=central;}
                        minSole=Mathf.Min(minSole,sample.SoleHeights.Min());maxCorrection=Mathf.Max(maxCorrection,sample.MaximumRequestedCorrection);maxReach=Mathf.Max(maxReach,sample.MaximumReachError);if(!sample.CorrectionWithinBound)bounds++;if(!skin.enabled||!skin.gameObject.activeInHierarchy)visibilityFail++;finite&=sample.Vertices.All(v=>float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z));
                    }
                }
                matrix.Add(new{speed,samples=121,minSole,maxCentralGap=maxGap,maxCentralDrift=maxDrift,maxCorrection,maxReach,maxActiveRetimeDeviation=maxRetime,idleError,bounds,visibilityFail,finite,rootMotion=a.applyRootMotion});UnityEngine.Object.DestroyImmediate(model);EditorSceneManager.ClosePreviewScene(scene);
            }
            File.WriteAllText(Out+"refine.json",JsonConvert.SerializeObject(new{unity=Application.unityVersion,convergence=rows,matrix},Formatting.Indented));
        }
    }
}
