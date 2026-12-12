using System;
using System.IO;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using DevGame.V01.Admission;
using DevGame.Prototype.Core;
using Unity.Netcode;
using UnityEngine;
namespace DevGame.V01.Gameplay
{
    public sealed class GameplayNetworkGame:MonoBehaviour
    {
        public GameplayEntry entry;
        public GameObject playerPrefab;
        public Camera observer;
        public NetworkManager Manager {get;private set;}
        public AdmissionUnityTransport Transport {get;private set;}
        public bool Finished {get;private set;}
        public bool Server {get;private set;}
        public string Output {get;private set;}
        AdmissionPipe pipe;BootstrapControl bootstrap;bool bootstrapReady;bool started,admitted,disconnected;float nextSample;
        public static string Arg(string key){var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,key);return at>=0&&at+1<args.Length?args[at+1]:null;}
        void Start()
        {
            if(Arg("--gameplay")!="1")return;
            if(Arg("--bootstrap-version")=="1")
            {
                try
                {
                    var lease=BootstrapUseLease.Hold(Arg("--bootstrap-lease-fd")??Arg("--bootstrap-lease-handle"));
                    bootstrap=new BootstrapControl(Arg("--bootstrap-control-fd")??Arg("--bootstrap-control-handle"));
                    pipe=new AdmissionPipe(Console.OpenStandardInput(),bootstrap,lease,BootstrapUseLease.ExecutablePath(),typeof(AdmissionPipe).Assembly.Location);
                }
                catch(Exception){if(!Application.isEditor)Application.Quit(21);throw;}
                return;
            }
            Initialize(false,Arg("--output"),ushort.Parse(Arg("--port")));
            Transport.SetClientSecrets(Arg("--name"),File.ReadAllText(Arg("--ca")));
            pipe=new AdmissionPipe(Console.OpenStandardInput());Transport.Admission=pipe;Report("CLIENT_READY");
        }
        public void Initialize(bool server,string output,ushort port)
        {
            if(Manager!=null||entry==null||playerPrefab==null||string.IsNullOrEmpty(output))throw new InvalidOperationException("GAMEPLAY_CONFIG");
            Server=server;Output=output;Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            Manager=gameObject.AddComponent<NetworkManager>();Transport=gameObject.AddComponent<AdmissionUnityTransport>();
            Manager.NetworkConfig=new NetworkConfig {NetworkTransport=Transport,ConnectionApproval=true,EnableSceneManagement=false,ForceSamePrefabs=false,ClientConnectionBufferTimeout=30};
            Manager.NetworkConfig.Prefabs.Add(new NetworkPrefab{Prefab=playerPrefab});Transport.UseEncryption=true;Transport.MaxPayloadSize=20480;Transport.ConnectTimeoutMS=250;Transport.MaxConnectAttempts=20;Transport.SetConnectionData("127.0.0.1",port,"127.0.0.1");
            if(!server)Manager.OnClientDisconnectCallback+=id=>{disconnected=true;Report("TRANSPORT_DISCONNECTED");};
        }
        public void StartServer(string certificate,string key,Action<NetworkManager.ConnectionApprovalRequest,NetworkManager.ConnectionApprovalResponse> approve)
        {Transport.SetServerSecrets(certificate,key);Manager.ConnectionApprovalCallback=approve;if(!Manager.StartServer())throw new InvalidOperationException("GAMEPLAY_SERVER_START");Manager.MaximumFragmentedMessageSize=20480;started=true;Report("SERVER_READY");}
        public void Report(string code,JObject row=null)
        {if(Output==null)return;row=row??new JObject();row["code"]=code;row["ms"]=(long)(Time.realtimeSinceStartupAsDouble*1000);File.AppendAllText(Output,row.ToString(Newtonsoft.Json.Formatting.None)+"\n");}
        void Update()
        {
            if(Finished)return;
            if(bootstrap!=null&&!bootstrapReady)
            {
                if(pipe.Phase==DeliveryPhase.CancelledBeforeSend||pipe.Phase==DeliveryPhase.CancelledUnknown){Finish();return;}
                var context=pipe.Context;if(context==null)return;
                try
                {
                    if(entry==null||entry.World==null||entry.Stopping)throw new InvalidOperationException("BOOTSTRAP_WORLD_NOT_READY");
                    string output=Arg("--output")??Path.Combine(Application.persistentDataPath,"bootstrap-"+context.Nonce.Substring(0,16)+".jsonl");
                    Initialize(false,output,context.Port);Transport.SetConnectionData(context.Host,context.Port,"127.0.0.1");Transport.SetClientSecrets(context.ServerName,context.CaPem);Transport.Admission=pipe;
                    if(!pipe.PublishBootstrapReady(System.Diagnostics.Process.GetCurrentProcess().Id)){Finish();return;}bootstrapReady=true;Report("CLIENT_READY");
                }
                catch(Exception){Report("BOOTSTRAP_READY_FAILED");Finish();return;}
            }
            if(Manager==null)return;
            if(!Server)
            {
                if(disconnected){Finish();return;}
                if(!started&&pipe!=null&&pipe.TrySnapshot(out var bytes,out var envelope))
                {started=true;Manager.NetworkConfig.ConnectionData=bytes;if(!Manager.StartClient()){Report("CLIENT_START_FAILED");Finish();return;}Manager.MaximumFragmentedMessageSize=20480;}
                if(pipe!=null&&(pipe.Phase==DeliveryPhase.CancelledBeforeSend||pipe.Phase==DeliveryPhase.CancelledUnknown)){Report("PIPE_CANCELLED");Finish();return;}
                if(Manager.IsConnectedClient&&!admitted){admitted=true;pipe.MarkAdmitted();Array.Clear(Manager.NetworkConfig.ConnectionData,0,Manager.NetworkConfig.ConnectionData.Length);Manager.NetworkConfig.ConnectionData=Array.Empty<byte>();Report("CLIENT_CONNECTED");}
                var local=Manager.LocalClient?.PlayerObject?.GetComponent<PrototypeAvatar>();
                if(local!=null)
                {
                    local.Streaming=entry.World;entry.World.SetTargets(new[]{local.transform});if(observer!=null)observer.enabled=false;
#if !UNITY_SERVER
                    if(Arg("--automove")=="1")local.SetDiagnosticInput(Vector2.right,0,true);
#endif
                }
            }
            if(Time.realtimeSinceStartup>=nextSample)
            {
                nextSample=Time.realtimeSinceStartup+.5f;var actors=new JArray();
                foreach(var a in UnityEngine.Object.FindObjectsByType<PrototypeAvatar>(FindObjectsSortMode.None))if(a.IsSpawned)actors.Add(new JObject{["owner"]=(long)a.OwnerClientId,["network_id"]=(long)a.NetworkObjectId,["x"]=a.transform.position.x,["y"]=a.transform.position.y,["z"]=a.transform.position.z,["yaw"]=a.Yaw.Value,["health"]=a.Health.Value,["ready"]=a.Ready.Value,["accepted"]=(long)a.LastAcceptedInputSequence.Value});
                if(actors.Count>0)Report("ACTOR_SAMPLE",new JObject{["actors"]=actors});
            }
            if(File.Exists(Output+".stop"))Finish();
        }
        public void Finish(){if(Finished)return;Finished=true;if(!Server){ShutdownTransport();entry.BeginShutdown();if(!Application.isEditor)Application.Quit(0);}}
        public void ShutdownTransport(){Manager?.Shutdown();pipe?.Dispose();Report("TRANSPORT_CLOSED");}
        void OnDestroy(){pipe?.Dispose();if(Manager!=null&&Manager.IsListening)Manager.Shutdown();}
    }
}
