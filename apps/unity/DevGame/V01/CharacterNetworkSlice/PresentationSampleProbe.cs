using System;
using System.Collections;
using System.IO;
using System.Linq;
using DevGame.Prototype.Core;
using DevGame.V01.Presentation;
using Newtonsoft.Json;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.V01.CharacterNetworkSlice
{
    /// <summary>Опциональная диагностика изолированного dev sample; ввод диагностический, не CUA/native input.</summary>
    public sealed class PresentationSampleProbe : MonoBehaviour
    {
        private string output,peer;
        private double start=-1,nextSample,nextCapture;
        private int frame;
        private readonly System.Collections.Generic.List<string> frames=new System.Collections.Generic.List<string>();
        private bool enabledFixture;
        private void Start()
        {
            enabledFixture=(Application.isEditor||Debug.isDebugBuild) && Argument("-presentationOutput")!=null;
            if(!enabledFixture){enabled=false;return;}
            output=Argument("-presentationOutput");peer=Argument("-vitalsPeer")??"server";Directory.CreateDirectory(output);
            if(peer=="B")StartCoroutine(Record());
        }
        private void Update()
        {
            var network=NetworkManager.Singleton;if(!enabledFixture||network==null||!network.IsListening)return;
            double now=Time.realtimeSinceStartupAsDouble;
#if !UNITY_SERVER
            var owner=network.IsClient?network.LocalClient?.PlayerObject?.GetComponent<PrototypeAvatar>():null;
            if(owner!=null&&owner.Ready.Value)
            {
                if(start<0)start=now;double t=now-start;
                if(peer=="B")owner.SetDiagnosticInput(t<1.5?new Vector2(0,-1):Vector2.zero,t<1.5?0:330,false);
                if(peer=="A")
                {
                    bool run=(t>=2.5&&t<3.4)||(t>=5.6&&t<6.5)||(t>=8.7&&t<9.6);
                    float yaw=t<5.6?0:t<8.7?35:0;
                    bool walk=t>=11&&t<12.5;
                    owner.SetDiagnosticInput(run||walk?Vector2.up:Vector2.zero,yaw,run);
                }
            }
#endif
            if(now<nextSample)return;nextSample=now+.05;
            var rows=network.SpawnManager.SpawnedObjectsList.Where(o=>o.GetComponent<RemoteCharacterPresentation>()!=null).Select(o=>{
                var presentation=o.GetComponent<RemoteCharacterPresentation>();var avatar=o.GetComponent<PrototypeAvatar>();
                var animator=o.GetComponentInChildren<Animator>();var mesh=o.GetComponentInChildren<SkinnedMeshRenderer>();
                return new {owner=o.OwnerClientId,own=o.IsOwner,ready=avatar.Ready.Value,mode=presentation.Mode.ToString(),speed=presentation.EstimatedSpeed,created=presentation.VisualCreated,rate=presentation.AnimatorRate,
                    yaw=avatar.Yaw.Value,root=new {x=o.transform.position.x,y=o.transform.position.y,z=o.transform.position.z},mesh=mesh!=null,visible=mesh!=null&&mesh.enabled,rootMotion=animator!=null&&animator.applyRootMotion,
                    animated=animator!=null&&animator.enabled,clip=animator!=null&&animator.enabled?string.Join(",",animator.GetCurrentAnimatorClipInfo(0).Select(c=>c.clip.name)):"",
                    boundsMinY=mesh!=null?mesh.bounds.min.y:0};
            }).ToArray();
            File.AppendAllText(Path.Combine(output,peer+"-presentation.ndjson"),JsonConvert.SerializeObject(new {at=now,server=network.IsServer,client=network.IsClient,batch=Application.isBatchMode,rows})+"\n");
        }
        private IEnumerator Record()
        {
            while(start<0)yield return null;
            while(Time.realtimeSinceStartupAsDouble-start<16)
            {
                yield return new WaitForEndOfFrame();double elapsed=Time.realtimeSinceStartupAsDouble-start;
                if(elapsed<nextCapture)continue;nextCapture=elapsed+.08;string file="remote-"+(frame++).ToString("D5")+".png";
                ScreenCapture.CaptureScreenshot(Path.Combine(output,file));frames.Add(file+","+elapsed.ToString("F6",System.Globalization.CultureInfo.InvariantCulture));
            }
            File.WriteAllLines(Path.Combine(output,"frames.csv"),frames);File.WriteAllText(Path.Combine(output,"record-complete.txt"),"actual native remote view; diagnostic input");
        }
        private static string Argument(string key){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,key);return i>=0&&i+1<a.Length?a[i+1]:null;}
    }
}
