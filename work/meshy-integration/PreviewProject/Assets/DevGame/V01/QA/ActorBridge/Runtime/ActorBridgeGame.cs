using System;
using System.IO;
using Newtonsoft.Json.Linq;
using DevGame.V01.Admission;
using DevGame.Prototype.Core;
using Unity.Netcode;
using UnityEngine;
namespace DevGame.V01.QA.ActorBridge
{
    public sealed class ActorBridgeGame : MonoBehaviour,IPrototypeWorldStreaming
    {
        public GameObject playerPrefab;
        public NetworkManager Manager { get; private set; }
        public AdmissionUnityTransport Transport { get; private set; }
        public AdmissionPipe Pipe { get; private set; }
        public bool Finished { get; private set; }
        public string Output { get; private set; }
        bool server,started,recorded,captured,disconnected;float begin,nextSample;int samples;
        public static string Arg(string key) { var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,key);return at>=0&&at+1<args.Length?args[at+1]:null; }
        void Start()
        { if(Arg("--actor-game")=="1")Initialize(false,Arg("--output"),Arg("--ca"),Arg("--name"),ushort.Parse(Arg("--port"))); }
        public void Initialize(bool isServer,string output,string ca,string name,ushort port)
        {
            server=isServer;Output=output;begin=Time.realtimeSinceStartup;
            Manager=gameObject.AddComponent<NetworkManager>();Transport=gameObject.AddComponent<AdmissionUnityTransport>();
            Manager.NetworkConfig=new NetworkConfig { NetworkTransport=Transport,ConnectionApproval=true,EnableSceneManagement=false,ForceSamePrefabs=false,ClientConnectionBufferTimeout=25 };
            Manager.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab=playerPrefab });
            Transport.UseEncryption=true;Transport.MaxPayloadSize=20480;Transport.ConnectTimeoutMS=250;Transport.MaxConnectAttempts=20;
            Transport.SetConnectionData("127.0.0.1",port,"127.0.0.1");
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Explicit integration collision fixture";floor.transform.position=new Vector3(0,-.5f,0);floor.transform.localScale=new Vector3(80,1,80);
            if(!server&&!Application.isBatchMode)
            {
                var camera=new GameObject("Technical multiplayer overview").AddComponent<Camera>();camera.transform.position=new Vector3(12,16,-22);camera.transform.LookAt(new Vector3(7,0,7));camera.depth=20;camera.farClipPlane=150;camera.backgroundColor=new Color(.2f,.23f,.27f);camera.clearFlags=CameraClearFlags.SolidColor;
                var light=new GameObject("Technical fixture light").AddComponent<Light>();light.type=LightType.Directional;light.transform.rotation=Quaternion.Euler(50,-30,0);
            }
            if(!server) { Manager.OnClientDisconnectCallback+=id=> { disconnected=true;Report("TRANSPORT_DISCONNECTED"); };Transport.SetClientSecrets(name,File.ReadAllText(ca));Pipe=new AdmissionPipe(Console.OpenStandardInput());Transport.Admission=Pipe;Report("CLIENT_READY"); }
        }
        public void Report(string code,JObject detail=null)
        {
            var row=detail??new JObject();row["code"]=code;row["ms"]=(long)((Time.realtimeSinceStartup-begin)*1000);
            row["players"]=Manager!=null&&Manager.IsServer?Manager.ConnectedClients.Count:0;
            row["networkObjects"]=UnityEngine.Object.FindObjectsByType<NetworkObject>(FindObjectsSortMode.None).Length;
            File.AppendAllText(Output,row.ToString(Newtonsoft.Json.Formatting.None)+"\n");
        }
        public void StartServer(string cert,string key,Action<NetworkManager.ConnectionApprovalRequest,NetworkManager.ConnectionApprovalResponse> approval)
        {
            Transport.SetServerSecrets(cert,key);Manager.ConnectionApprovalCallback=approval;
            if(!Manager.StartServer())throw new InvalidOperationException("SERVER_START_FAILED");Manager.MaximumFragmentedMessageSize=20480;started=true;Report("SERVER_READY");
        }
        void Update()
        {
            if(Finished||Manager==null)return;
            if(!server&&disconnected) { Finish();return; }
            if(!server&&Pipe!=null)
            {
                if(!started&&Pipe.TrySnapshot(out var bytes,out var envelope))
                {
                    started=true;Manager.NetworkConfig.ConnectionData=bytes;
                    if(!Manager.StartClient()) { Report("CLIENT_START_FAILED");Finish();return; }
                    Manager.MaximumFragmentedMessageSize=20480;Report("CLIENT_STARTED");
                }
                if(Pipe.Phase==DeliveryPhase.CancelledBeforeSend||Pipe.Phase==DeliveryPhase.CancelledUnknown) { Report("PIPE_"+Pipe.Phase);Finish();return; }
                if(Manager.IsConnectedClient&&!recorded) { recorded=true;Pipe.MarkAdmitted();if(Manager.NetworkConfig.ConnectionData!=null)Array.Clear(Manager.NetworkConfig.ConnectionData,0,Manager.NetworkConfig.ConnectionData.Length);Manager.NetworkConfig.ConnectionData=Array.Empty<byte>();Report("CLIENT_CONNECTED_ACTIVE_GATE"); }
                if(Manager.LocalClient?.PlayerObject!=null)
                {
                    var local=Manager.LocalClient.PlayerObject.GetComponent<PrototypeAvatar>();
                    if(local!=null)local.Streaming=this;
#if !UNITY_SERVER
                    if(local!=null&&Arg("--automove")=="1")local.SetDiagnosticInput(new Vector2(0,1),Manager.LocalClientId%2==0?0:90,false);
#endif
                }
            }
            if(Time.realtimeSinceStartup>=nextSample)
            {
                nextSample=Time.realtimeSinceStartup+.25f;var actors=new JArray();
                foreach(var avatar in UnityEngine.Object.FindObjectsByType<PrototypeAvatar>(FindObjectsSortMode.None))
                    if(avatar.IsSpawned)actors.Add(new JObject { ["owner"]=(long)avatar.OwnerClientId,["network_id"]=(long)avatar.NetworkObjectId,["x"]=avatar.transform.position.x,["y"]=avatar.transform.position.y,["z"]=avatar.transform.position.z,["ready"]=avatar.Ready.Value,["accepted"]=(long)avatar.LastAcceptedInputSequence.Value });
                if(actors.Count>0) { samples++;Report("ACTOR_SAMPLE",new JObject { ["actors"]=actors,["sample"]=samples }); }
                if(!server&&!Application.isBatchMode&&!captured&&actors.Count>=2&&samples>=8) { captured=true;ScreenCapture.CaptureScreenshot(Output+".png");Report("TECHNICAL_CAPTURE_REQUESTED"); }
            }
            if(File.Exists(Output+".stop")||Time.realtimeSinceStartup-begin>150)Finish();
        }
        public void Finish() { if(Finished)return;Finished=true;Manager?.Shutdown();Pipe?.Dispose();Report("EXIT");if(!Application.isEditor)Application.Quit(0); }
        void OnDestroy() { if(!Finished) { Manager?.Shutdown();Pipe?.Dispose(); } }
        public bool IsCollisionReady(Vector3 position,float radius)=>Mathf.Abs(position.x)+radius<40&&Mathf.Abs(position.z)+radius<40;
        public void SetTargets(System.Collections.Generic.IReadOnlyList<Transform> targets) { }
        public void BeginShutdown()=>Finish();public bool IsShutdownComplete=>Finished;
    }
}
