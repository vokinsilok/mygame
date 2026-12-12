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
 public sealed class PresentationSampleProbe:MonoBehaviour
 {
  private string output,peer;private double start=-1,next,nextFrame;private int frame;
  private Camera observer;
  private readonly System.Collections.Generic.List<string> frames=new System.Collections.Generic.List<string>();
  private static string Arg(string key){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,key);return i>=0&&i+1<a.Length?a[i+1]:null;}
  private void Start(){output=Arg("-presentationOutput");peer=Arg("-vitalsPeer");if(output==null||(!Application.isEditor&&!Debug.isDebugBuild)){enabled=false;return;}Directory.CreateDirectory(output);if(peer=="B")StartCoroutine(Record());}
  private void Update()
  {
   var n=NetworkManager.Singleton;if(n==null||!n.IsListening||n.SpawnManager==null)return;double now=Time.realtimeSinceStartupAsDouble;
#if !UNITY_SERVER
   var owner=n.IsClient?n.LocalClient?.PlayerObject?.GetComponent<PrototypeAvatar>():null;
   if(owner!=null&&owner.Ready.Value)
   {
    if(start<0)start=now;double t=now-start;
    // Только явно включённый диагностический сценарий, не проверка CUA/native focus gate.
    if(peer=="B")owner.SetDiagnosticInput(t<.8?new Vector2(0,-1):Vector2.zero,t<.8?0:330,false);
    if(peer=="A"){bool run=(t>=4&&t<4.7)||(t>=9&&t<9.6);bool jog=(t>=2&&t<4)||(t>=4.7&&t<6.7)||(t>=8&&t<9)||(t>=9.6&&t<10.6);owner.SetDiagnosticInput(run||jog?Vector2.up:Vector2.zero,t<8?0:35,run);}
   }
#endif
   if(now<next)return;next=now+.05;
   var rows=n.SpawnManager.SpawnedObjectsList.Where(o=>o.GetComponent<RemoteCharacterPresentation>()!=null).Select(o=>{
    var p=o.GetComponent<RemoteCharacterPresentation>();var a=o.GetComponent<PrototypeAvatar>();var animator=o.GetComponentInChildren<Animator>();var mesh=o.GetComponentInChildren<SkinnedMeshRenderer>();
    return new {owner=o.OwnerClientId,own=o.IsOwner,ready=a.Ready.Value,mode=p.Mode.ToString(),speed=p.EstimatedSpeed,created=p.VisualCreated,rate=p.AnimatorRate,blendSpeed=p.BlendFrame.Speed,policyIdle=p.BlendFrame.IdleWeight,policyJog=p.BlendFrame.JogWeight,policyRun=p.BlendFrame.RunWeight,jogRate=p.BlendFrame.JogRate,runRate=p.BlendFrame.RunRate,phase=p.BlendFrame.Phase,yaw=a.Yaw.Value,root=new{x=o.transform.position.x,y=o.transform.position.y,z=o.transform.position.z},mesh=mesh!=null,visible=mesh!=null&&mesh.enabled,rootMotion=animator!=null&&animator.applyRootMotion,animated=animator!=null&&animator.enabled,clip=animator!=null&&animator.enabled&&animator.isInitialized?string.Join(",",animator.GetCurrentAnimatorClipInfo(0).Select(c=>c.clip.name)):"",clips=animator!=null&&animator.enabled&&animator.isInitialized?animator.GetCurrentAnimatorClipInfo(0).Select(c=>new{name=c.clip.name,weight=c.weight}).ToArray():null,nextClips=animator!=null&&animator.enabled&&animator.isInitialized&&animator.IsInTransition(0)?animator.GetNextAnimatorClipInfo(0).Select(c=>new{name=c.clip.name,weight=c.weight}).ToArray():null,transition=animator!=null&&animator.enabled&&animator.isInitialized&&animator.IsInTransition(0),boundsMinY=mesh!=null?mesh.bounds.min.y:0};
   }).ToArray();
   File.AppendAllText(Path.Combine(output,peer+"-presentation.ndjson"),JsonConvert.SerializeObject(new{at=now,server=n.IsServer,client=n.IsClient,batch=Application.isBatchMode,rows})+"\n");
  }
  private void LateUpdate()
  {
#if !UNITY_SERVER
   if(peer!="B"||output==null)return;
   var network=NetworkManager.Singleton;
   var remote=network?.SpawnManager?.SpawnedObjectsList.FirstOrDefault(o=>!o.IsOwner&&o.GetComponent<PrototypeAvatar>()!=null);
   if(remote==null)return;
   if(observer==null)
   {
    // Только камера диагностической записи: не меняет root/FP-компонент игрового avatar.
    observer=new GameObject("Diagnostic remote observer").AddComponent<Camera>();observer.depth=100;observer.fieldOfView=45;observer.nearClipPlane=.05f;
   }
   observer.transform.position=remote.transform.position+new Vector3(3.5f,1.5f,-3.5f);
   observer.transform.LookAt(remote.transform.position+Vector3.up*.9f);
#endif
  }
  private void OnDestroy(){if(observer!=null)Destroy(observer.gameObject);}
  private IEnumerator Record()
  {
   while(start<0)yield return null;
   while(Time.realtimeSinceStartupAsDouble-start<16){yield return new WaitForEndOfFrame();double t=Time.realtimeSinceStartupAsDouble-start;if(t<nextFrame)continue;nextFrame=t+.08;string file="remote-"+(frame++).ToString("D5")+".png";ScreenCapture.CaptureScreenshot(Path.Combine(output,file));frames.Add(file+","+t.ToString("F6",System.Globalization.CultureInfo.InvariantCulture));}
   File.WriteAllLines(Path.Combine(output,"frames.csv"),frames);File.WriteAllText(Path.Combine(output,"record-complete.txt"),"actual native remote view; diagnostic input");
  }
 }
}
