using System;
using System.Collections.Generic;
using System.IO;
using DevGame.V01.Presentation;
using DevGame.V01.CharacterR5;
using DevGame.V01.QA.CharacterTargetR7;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace DevGame.V01.QA.CharacterTargetR7.EditorTools
{
    /// <summary>Независимые геометрические наблюдения текущего driver и сборки отдельного стенда.</summary>
    public static class TargetR7QA
    {
        private const string Output="/Users/vokinsilok/DevGame/work/v01/qa/character-target-r7/r1/";
        private const string Q="Assets/DevGame/V01/QA/CharacterTargetR7/";
        private const string R5="Assets/DevGame/V01/CharacterNetworkSlice/R5/";
        private static object V(Vector3 p)=>new{x=p.x,y=p.y,z=p.z};
        private static void Save(string name,object result)=>File.WriteAllText(Output+name,JsonConvert.SerializeObject(result,Formatting.Indented));
        private static void Move(GameObject actor,float speed,Vector3 point,Vector3 normal)
        {var p=actor.transform.position+actor.transform.forward*speed/60f;p.y=point.y-(normal.x*(p.x-point.x)+normal.z*(p.z-point.z))/normal.y+.08f;actor.transform.position=p;}
        public static void Geometry()
        {
            if(File.Exists(Output+"geometry.json"))throw new InvalidOperationException("QA_R7_RESULT_EXISTS");
            var profile=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>(R5+"MaleR5.asset");
            var rows=new List<object>();var cases=new List<object>();bool all=true;
            foreach(float slope in new[]{0f,4f})
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.layer=8;floor.transform.position=new Vector3(30,2.5f,60);floor.transform.localScale=new Vector3(300,1,300);floor.transform.rotation=Quaternion.Euler(slope,65,0);
                var normal=floor.transform.up;var point=floor.transform.position+normal*.5f;
                var actor=new GameObject("QA R7 actor");actor.transform.SetPositionAndRotation(new Vector3(30,3.08f,60),Quaternion.Euler(0,65,0));
                var mount=new GameObject("QA mount");mount.transform.SetParent(actor.transform,false);mount.transform.localPosition=profile.mountOffset;
                var model=UnityEngine.Object.Instantiate(profile.modelPrefab,mount.transform,false);var animator=model.GetComponentInChildren<Animator>();Physics.SyncTransforms();
                using(var driver=new ForwardPoseDriver(animator,profile.forwardPose))
                foreach(float speed in new[]{1.75f,3.5f,4.75f,6f})foreach(float phase in new[]{.01f,.08f,.14f,.2f,.3f,.45f,.51f,.58f,.64f,.7f,.8f,.95f})
                {
                    driver.Reset();actor.transform.position=new Vector3(30,3.08f,60);var input=new ForwardPoseInput();input.Step(actor.transform.position,actor.transform.forward,1/60f,true);int warm=0;float prior;
                    do{prior=driver.Frame.Phase;Move(actor,speed,point,normal);input.Step(actor.transform.position,actor.transform.forward,1/60f,true);driver.Evaluate(input.RawSpeed,input.Speed,input.Displacement,1/60f);warm++;}while(warm<180||!(prior<=phase&&driver.Frame.Phase>=phase)&&warm<300);
                    float startPhase=driver.Frame.Phase,request=0,applied=0,reach=0,fullDrift=0,partialDrift=0,minimum=1;bool roots=true,solesMatch=true;
                    for(int n=0;n<240;n++)
                    {
                        float raw=n<120?0:n<144?.2f:n<168?1.75f:n<192?3.5f:n<216?4.75f:6f;
                        Move(actor,raw,point,normal);input.Step(actor.transform.position,actor.transform.forward,1/60f,true);var root=actor.transform.position;driver.Evaluate(input.RawSpeed,input.Speed,input.Displacement,1/60f);roots&=root==actor.transform.position;
                        request=Mathf.Max(request,driver.MaximumRequestedCorrection);applied=Mathf.Max(applied,driver.MaximumAppliedCorrection);reach=Mathf.Max(reach,driver.MaximumReachError);
                        var feet=new List<object>();
                        for(int side=0;side<2;side++)
                        {
                            var def=side==0?profile.forwardPose.left:profile.forwardPose.right;var foot=animator.transform.Find(def.footPath);float low=float.PositiveInfinity;
                            foreach(var sample in def.soleLocal)low=Mathf.Min(low,Vector3.Dot(foot.TransformPoint(sample)-point,normal));
                            minimum=Mathf.Min(minimum,low);float reported=driver.SolePlaneDistance(side);solesMatch&=!float.IsFinite(reported)||Mathf.Abs(reported-low)<.0001f;
                            float drift=Vector3.ProjectOnPlane(driver.Contact(side)-driver.WorldLock(side),normal).magnitude;
                            float lp=Mathf.Repeat(driver.Frame.Phase+side*.5f,1),stance=driver.Frame.RunWeight>0?1f/6:.28f;
                            bool full=driver.IsLocked(side)&&(n<120?driver.StopSeconds>=.04f:lp>=.025f&&lp<=stance-.025f);
                            if(driver.IsLocked(side)){if(full)fullDrift=Mathf.Max(fullDrift,drift);else partialDrift=Mathf.Max(partialDrift,drift);}
                            feet.Add(new{side,locked=driver.IsLocked(side),fullEnvelope=full,contact=V(driver.Contact(side)),primaryContactTarget=V(driver.WorldLock(side)),ankle=V(foot.position),soleMinimum=low,reportedSole=reported,tangentDrift=drift});
                        }
                        rows.Add(new{slope,speed,requestedPhase=phase,startPhase,n,raw,filtered=input.Speed,transition=driver.Transition,seconds=driver.StopSeconds,mode=driver.Frame.Mode.ToString(),phase=driver.Frame.Phase,requested=driver.MaximumRequestedCorrection,applied=driver.MaximumAppliedCorrection,reach=driver.MaximumReachError,root=V(root),feet});
                    }
                    bool pass=roots&&solesMatch&&request<=.12001f&&applied<=.12001f&&reach<=.005f&&fullDrift<=.002f&&minimum>=-.008f;all&=pass;
                    cases.Add(new{slope,speed,phase,startPhase,request,applied,reach,fullDrift,partialDrift,minimum,roots,solesMatch,passed=pass});
                }
                UnityEngine.Object.DestroyImmediate(actor);UnityEngine.Object.DestroyImmediate(floor);
            }
            Save("geometry.json",new{unity=Application.unityVersion,dt=1/60f,cases,rows,passed=all,method="actual frozen ForwardPoseDriver; independent world-plane sole samples and target/contact tangent observation; all rows retained; partial envelope separate"});
            Save("analysis.json",new{status=all?"geometry-passed":"geometry-failed"});
            if(!all)throw new InvalidOperationException("QA_R7_GEOMETRY_FAILED");
        }
        public static void Prepare()
        {
            var scene=EditorSceneManager.OpenScene(R5+"NetworkR5.unity",OpenSceneMode.Single);
            var previous=UnityEngine.Object.FindFirstObjectByType<ForwardR5Harness>();var prefab=previous.avatarPrefab;var host=previous.gameObject;UnityEngine.Object.DestroyImmediate(previous);host.AddComponent<TargetR7Harness>().avatarPrefab=prefab;
            EditorSceneManager.SaveScene(scene,Q+"TargetR7Network.unity");
        }
        public static void Mac()=>Build(BuildTarget.StandaloneOSX,false,"Mac/CharacterTargetR7.app");
        public static void Macdiagnostic()=>Build(BuildTarget.StandaloneOSX,false,"Mac-diagnostic/CharacterTargetR7.app");
        public static void Windows()=>Build(BuildTarget.StandaloneWindows64,false,"Windows/CharacterTargetR7.exe");
        public static void Linux()=>Build(BuildTarget.StandaloneLinux64,true,"Linux/CharacterTargetR7");
        private static void Build(BuildTarget target,bool server,string path)
        {
            if(File.Exists(Output+path)||Directory.Exists(Output+path))throw new InvalidOperationException("QA_R7_BUILD_EXISTS");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{Q+"TargetR7Network.unity"},target=target,subtarget=(int)(server?StandaloneBuildSubtarget.Server:StandaloneBuildSubtarget.Player),locationPathName=Output+path,options=BuildOptions.Development});
            var s=report.summary;Save(target+(path.StartsWith("Mac-diagnostic/")?"-diagnostic":"")+"-build.json",new{result=s.result.ToString(),s.totalErrors,s.totalWarnings,bytes=s.totalSize,seconds=s.totalTime.TotalSeconds,path,server});if(s.result!=BuildResult.Succeeded)throw new InvalidOperationException("QA_R7_BUILD_FAILED");
        }
    }
}
