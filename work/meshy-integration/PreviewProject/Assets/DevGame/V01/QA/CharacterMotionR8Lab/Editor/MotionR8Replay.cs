using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using DevGame.V01.Presentation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace DevGame.V01.QA.CharacterMotionR8Lab
{
    /// <summary>Offline playback записанных root/yaw/dt без подгонки phase и без сетевых процессов.</summary>
    public static class MotionR8Replay
    {
        private const string Output="/Users/vokinsilok/DevGame/work/v01/character-motion-r8-lab/r1/";
        private static Vector3 V(JToken t)=>new Vector3((float)t["x"],(float)t["y"],(float)t["z"]);
        private static object P(Vector3 p)=>new{x=p.x,y=p.y,z=p.z};
        private static GameObject Model(CharacterPresentationProfile profile,Vector3 position,float yaw,out Animator animator)
        {
            var actor=new GameObject("R8 replay actor");actor.transform.SetPositionAndRotation(position,Quaternion.Euler(0,yaw,0));var mount=new GameObject("Mount");mount.transform.SetParent(actor.transform,false);mount.transform.localPosition=profile.mountOffset;var model=UnityEngine.Object.Instantiate(profile.modelPrefab,mount.transform,false);animator=model.GetComponentInChildren<Animator>();return actor;
        }
        public static void Run()
        {
            if(File.Exists(Output+"replay.json"))throw new InvalidOperationException("CHAR_R8_RESULT_EXISTS");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.layer=8;floor.transform.position=new Vector3(30,2.5f,60);floor.transform.localScale=new Vector3(300,1,300);Physics.SyncTransforms();
            var profile=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>("Assets/DevGame/V01/CharacterNetworkSlice/R5/MaleR5.asset");
            var lines=File.ReadAllLines(Output+"frozen-input/work/v01/qa/character-target-r7/r1/network-diagnostic/B-late.ndjson");var rows=new List<object>();ForwardPoseDriver driver=null;R8LabPoseDriver diagnostic=null;GameObject actor=null,copy=null;Animator animator=null,copyAnimator=null;ForwardPoseInput input=null;int oldId=0;bool suspended=false;
            try
            {
                for(int index=0;index<lines.Length;index++)
                {
                    var r=JObject.Parse(lines[index]);int id=(int)r["driverId"];Vector3 root=V(r["root"]);float yaw=(float)r["yaw"],dt=(float)r["dt"];
                    if(driver==null||id!=oldId)
                    {
                        driver?.Dispose();diagnostic?.Dispose();if(actor!=null)UnityEngine.Object.DestroyImmediate(actor);if(copy!=null)UnityEngine.Object.DestroyImmediate(copy);
                        actor=Model(profile,root,yaw,out animator);copy=Model(profile,root,yaw,out copyAnimator);driver=new ForwardPoseDriver(animator,profile.forwardPose);diagnostic=new R8LabPoseDriver(copyAnimator,profile.forwardPose);input=new ForwardPoseInput();suspended=false;oldId=id;
                    }
                    actor.transform.SetPositionAndRotation(root,Quaternion.Euler(0,yaw,0));copy.transform.SetPositionAndRotation(root,Quaternion.Euler(0,yaw,0));bool supported=input.Step(root,actor.transform.forward,dt,true);var trace=new List<object>();diagnostic.Trace=trace.Add;
                    if(!supported){if(!suspended){driver.Reset();diagnostic.Reset();}suspended=true;animator.enabled=false;copyAnimator.enabled=false;}
                    else
                    {
                        if(input.ResetThisFrame||suspended){driver.Reset();diagnostic.Reset();}suspended=false;animator.enabled=true;copyAnimator.enabled=true;driver.Evaluate(input.RawSpeed,input.Speed,input.Displacement,dt>0&&dt<=.25f?dt:0);diagnostic.Evaluate(input.RawSpeed,input.Speed,input.Displacement,dt>0&&dt<=.25f?dt:0);
                    }
                    var feet=new List<object>();float copyDifference=0;
                    for(int side=0;side<2;side++)
                    {
                        Vector3 contact=driver.Contact(side),anchor=driver.WorldLock(side);copyDifference=Mathf.Max(copyDifference,Vector3.Distance(contact,diagnostic.Contact(side)));feet.Add(new{side,locked=driver.IsLocked(side),contact=P(contact),anchor=P(anchor),tangent=Vector3.ProjectOnPlane(contact-anchor,Vector3.up).magnitude,sole=driver.SolePlaneDistance(side)});
                    }
                    rows.Add(new{index,t=(double)r["t"],frame=(int)r["frame"],dt,driverId=id,root=P(root),yaw,supported,reset=input.ResetThisFrame,raw=input.RawSpeed,filtered=input.Speed,mode=supported?driver.Frame.Mode.ToString():"Unsupported",transition=driver.Transition,seconds=driver.StopSeconds,phase=driver.Frame.Phase,requested=driver.MaximumRequestedCorrection,applied=driver.MaximumAppliedCorrection,reach=driver.MaximumReachError,copyPhase=diagnostic.Frame.Phase,copyRequested=diagnostic.MaximumRequestedCorrection,copyApplied=diagnostic.MaximumAppliedCorrection,copyReach=diagnostic.MaximumReachError,copyContactDifference=copyDifference,feet,trace});
                }
                File.WriteAllText(Output+"replay.json",JsonConvert.SerializeObject(new{unity=Application.unityVersion,method="recorded root/yaw/dt; recreated input/driver at recorded driverId boundary; supported computed; no phase injection; true Ready inferred from active observations; flat reference plane",rows},Formatting.Indented));Debug.Log("CHAR_R8_REPLAY_COMPLETE");
            }
            finally{driver?.Dispose();diagnostic?.Dispose();if(actor!=null)UnityEngine.Object.DestroyImmediate(actor);if(copy!=null)UnityEngine.Object.DestroyImmediate(copy);UnityEngine.Object.DestroyImmediate(floor);}
        }
    }
}
