using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using DevGame.V01.Admission;
using Unity.Netcode;
using UnityEngine;
namespace DevGame.V01.QA.ActorBridge
{
    public sealed class ActorBridgeCapacity : MonoBehaviour
    {
        NetworkManager manager;AdmissionUnityTransport transport;AdmissionPipe pipe;
        NetworkManager.ConnectionApprovalResponse pending;string output;float began;bool server,starting,finished,reportedPending,cancelled;
        string Arg(string key) { var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,key);return at>=0&&at+1<args.Length?args[at+1]:null; }
        static string Hash(byte[] body) { using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(body)).Replace("-","").ToLowerInvariant(); }
        void Report(string code,int size=0,string hash="")
        {
            File.AppendAllText(output,new JObject { ["code"]=code,["length"]=size,["sha256"]=hash,["ms"]=(long)((Time.realtimeSinceStartup-began)*1000),["networkObjects"]=UnityEngine.Object.FindObjectsByType<NetworkObject>(FindObjectsSortMode.None).Length,["connectedClients"]=manager!=null&&manager.IsServer?manager.ConnectedClients.Count:0 }.ToString(Newtonsoft.Json.Formatting.None)+"\n");
        }
        void Start()
        {
            if(Arg("--actor-capacity")!="1") { enabled=false;return; }
            began=Time.realtimeSinceStartup;output=Arg("--output");server=Arg("--role")=="server";
            try
            {
                manager=gameObject.AddComponent<NetworkManager>();transport=gameObject.AddComponent<AdmissionUnityTransport>();
                manager.NetworkConfig=new NetworkConfig { NetworkTransport=transport,ConnectionApproval=true,EnableSceneManagement=false,ForceSamePrefabs=false,ClientConnectionBufferTimeout=8 };
                transport.UseEncryption=true;transport.MaxPayloadSize=20480;transport.MaxConnectAttempts=12;transport.ConnectTimeoutMS=250;
                transport.SetConnectionData("127.0.0.1",ushort.Parse(Arg("--port")),"127.0.0.1");
                if(server)
                {
                    transport.SetServerSecrets(File.ReadAllText(Arg("--cert")),File.ReadAllText(Arg("--key")));
                    manager.ConnectionApprovalCallback=Approve;
                    if(!manager.StartServer())throw new InvalidOperationException("SERVER_START");manager.MaximumFragmentedMessageSize=20480;
                }
                else
                {
                    transport.SetClientSecrets(Arg("--name"),File.ReadAllText(Arg("--ca")));
                    pipe=new AdmissionPipe(Console.OpenStandardInput());transport.Admission=pipe;
                    manager.OnClientDisconnectCallback+=id=> { if(!finished)Report("DISCONNECTED"); };
                }
                Report("READY");
            }
            catch(Exception e) { Report("START_FAILED_"+e.GetType().Name);Finish(); }
        }
        void Approve(NetworkManager.ConnectionApprovalRequest request,NetworkManager.ConnectionApprovalResponse response)
        {
            response.Pending=true;response.CreatePlayerObject=false;response.Approved=false;
            if(request.Payload.Length>AdmissionEnvelope.MaximumBytes) { response.Pending=false;response.Reason="ADMISSION_SIZE";Report("NETWORK_OVERSIZE",request.Payload.Length);return; }
            try { _=new AdmissionEnvelope(request.Payload); }
            catch { response.Pending=false;response.Reason="ADMISSION_INVALID";Report("NETWORK_INVALID");return; }
            pending=response;Report("APPROVAL_PENDING_RECEIPT",request.Payload.Length,Hash(request.Payload));
        }
        void Update()
        {
            if(finished)return;
            if(server)
            {
                if(pending!=null&&!reportedPending) { reportedPending=true;Report("PENDING_NO_PLAYER"); }
                if(pending!=null&&File.Exists(Arg("--release"))) { pending.Pending=false;pending.Approved=false;pending.Reason="CAPACITY_FIXTURE_ONLY";pending=null;Report("PENDING_RELEASED_REJECT"); }
                if(File.Exists(Arg("--stop")))Finish();
            }
            else if(pipe!=null)
            {
                if(!starting&&pipe.TrySnapshot(out var bytes,out var envelope))
                {
                    starting=true;Report("FRAME_PENDING",bytes.Length,Hash(bytes));
                    manager.NetworkConfig.ConnectionData=bytes;
                    if(!manager.StartClient()) { Report("CLIENT_START_FAILED");Finish();return; }
                    manager.MaximumFragmentedMessageSize=20480;Report("CLIENT_STARTED");
                }
                if((pipe.Phase==DeliveryPhase.CancelledBeforeSend||pipe.Phase==DeliveryPhase.CancelledUnknown)&&!cancelled)
                { cancelled=true;Report("PIPE_CANCELLED_"+pipe.Phase);Report(pipe.Error);manager.Shutdown();Report("CANCEL_SHUTDOWN");Finish(); }
                if(transport.SendSuppressed)Report("SEND_SUPPRESSED");
            }
            if(File.Exists(Arg("--stop")))Finish();
            if(Time.realtimeSinceStartup-began>12) { Report("DEADLINE");Finish(); }
        }
        void Finish() { if(finished)return;finished=true;manager?.Shutdown();pipe?.Dispose();Report("EXIT");Application.Quit(0); }
        void OnDestroy() { if(!finished) { manager?.Shutdown();pipe?.Dispose(); } }
    }
}
