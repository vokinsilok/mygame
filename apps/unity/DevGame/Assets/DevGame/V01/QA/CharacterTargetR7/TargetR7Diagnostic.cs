using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DevGame.Prototype.Core;
using DevGame.V01.Presentation;
using Newtonsoft.Json;
using Unity.Netcode;
using UnityEngine;
namespace DevGame.V01.QA.CharacterTargetR7
{
    /// <summary>Только тестовая поздняя трасса позы после всех presentation LateUpdate.</summary>
    [DefaultExecutionOrder(32000)]
    public sealed class TargetR7Diagnostic:MonoBehaviour
    {
        private TargetR7Harness harness;
        private string path;
        private readonly FieldInfo inputField=typeof(RemoteCharacterPresentation).GetField("poseInput",BindingFlags.Instance|BindingFlags.NonPublic);
        private readonly FieldInfo startField=typeof(TargetR7Harness).GetField("started",BindingFlags.Instance|BindingFlags.NonPublic);
        private static object V(Vector3 p)=>new{x=p.x,y=p.y,z=p.z};
        private void Start()
        {
            var args=Environment.GetCommandLineArgs();int peer=Array.IndexOf(args,"-r5Peer"),output=Array.IndexOf(args,"-r5Output");
            if(peer<0||args[peer+1]!="B"||output<0){enabled=false;return;}
            harness=GetComponent<TargetR7Harness>();path=Path.Combine(args[output+1],"B-late.ndjson");
        }
        private void LateUpdate()
        {
            if(harness==null||NetworkManager.Singleton?.SpawnManager==null)return;
            double start=(double)startField.GetValue(harness);if(start<0)return;
            foreach(var obj in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
            {
                if(obj.IsOwner||!obj.TryGetComponent<RemoteCharacterPresentation>(out var p)||!obj.TryGetComponent<PrototypeAvatar>(out var a))continue;
                var d=p.PoseDriver;var input=(ForwardPoseInput)inputField.GetValue(p);var feet=new List<object>();
                if(d!=null)for(int side=0;side<2;side++)feet.Add(new{side,locked=d.IsLocked(side),contact=V(d.Contact(side)),anchor=V(d.WorldLock(side)),tangentDrift=Vector3.ProjectOnPlane(d.Contact(side)-d.WorldLock(side),Vector3.up).magnitude,sole=d.SolePlaneDistance(side)});
                var row=new{t=Time.realtimeSinceStartupAsDouble-start,frame=Time.frameCount,dt=Time.deltaTime,owner=obj.OwnerClientId,root=V(a.transform.position),network=V(a.Position.Value),yaw=a.Yaw.Value,raw=input.RawSpeed,filtered=input.Speed,displacement=V(input.Displacement),reset=input.ResetThisFrame,mode=p.Mode.ToString(),created=p.VisualCreated,driverId=d==null?0:System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(d),transition=d?.Transition,seconds=d?.StopSeconds,phase=d?.Frame.Phase,requested=d?.MaximumRequestedCorrection,applied=d?.MaximumAppliedCorrection,reach=d?.MaximumReachError,feet};
                File.AppendAllText(path,JsonConvert.SerializeObject(row)+"\n");
            }
        }
    }
}
