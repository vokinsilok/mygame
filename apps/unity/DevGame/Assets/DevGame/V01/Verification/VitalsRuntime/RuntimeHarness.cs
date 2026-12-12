using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DevGame.Prototype.Core;
using DevGame.V01.Vitals;
using DevGame.V01.Runtime.Vitals;
using Newtonsoft.Json;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace DevGame.V01.Verification.VitalsRuntime
{
    /// <summary>Только изолированный dev-стенд. Метки A/B не являются аккаунтами или admission credential.</summary>
    public sealed class RuntimeHarness : MonoBehaviour
    {
        public GameObject avatarPrefab;
        private NetworkManager network;
        private readonly FlatStreaming streaming=new FlatStreaming();
        private readonly Dictionary<string,AuthorityWindow> authorities=new Dictionary<string,AuthorityWindow>();
        private readonly Dictionary<ulong,string> labels=new Dictionary<ulong,string>();
        private readonly Dictionary<string,VitalsRuntimeCapture> saved=new Dictionary<string,VitalsRuntimeCapture>();
        private readonly Dictionary<string,Vector3> savedPositions=new Dictionary<string,Vector3>();
        private string role,peer,output;
        private long lastCommand;
        private double nextSample;
        [Serializable] private sealed class Command
        { public long id;public string action,peer;public bool sprint;public float x,z;public decimal amount; }
        public static VitalsConfiguration TestConfiguration()=>new VitalsConfiguration("synthetic-runtime-not-balance",100,10,100,100,0.1m,0.2m,5,10,2,2);
        public static VitalsRuntimeCapture FreshTestCapture()=>new VitalsRuntimeCapture {Snapshot=new VitalsEngine(TestConfiguration()).Create().Capture()};
        public sealed class FlatStreaming : IPrototypeWorldStreaming
        {
            public bool IsCollisionReady(Vector3 position,float radius)=>Mathf.Abs(position.x)<90 && Mathf.Abs(position.z)<190;
            public void SetTargets(IReadOnlyList<Transform> targets){}
            public void BeginShutdown(){}
            public bool IsShutdownComplete=>true;
        }
        private void Start()
        {
            if(!Application.isEditor && !Debug.isDebugBuild){enabled=false;return;}
            role=Argument("-vitalsRole");peer=Argument("-vitalsPeer");output=Argument("-vitalsOutput");
            if((role!="server" && role!="client") || (peer!="A" && peer!="B" && role=="client") || string.IsNullOrWhiteSpace(output))
            { enabled=false;return; }
            Directory.CreateDirectory(output);
            network=gameObject.AddComponent<NetworkManager>();var transport=gameObject.AddComponent<UnityTransport>();
            transport.SetConnectionData("127.0.0.1",19870,"127.0.0.1");
            network.NetworkConfig=new NetworkConfig {NetworkTransport=transport,TickRate=30,EnableSceneManagement=false,ConnectionApproval=true,ForceSamePrefabs=true};
            network.AddNetworkPrefab(avatarPrefab);
            network.OnClientConnectedCallback+=Connected;
            network.ConnectionApprovalCallback+=(request,response)=>{
                string name=Encoding.UTF8.GetString(request.Payload);
                response.Approved=(name=="A" || name=="B") && !labels.Values.Contains(name) && labels.Count<2;
                response.CreatePlayerObject=false;response.Pending=false;
                if(response.Approved)labels[request.ClientNetworkId]=name;
            };
            network.OnClientDisconnectCallback+=id=>labels.Remove(id);
            if(role=="server")network.StartServer();else StartClient();
            Write(new {kind="startup",role,peer,synthetic=true,server_id="v01-zone",isServer=network.IsServer,isClient=network.IsClient});
        }
        private void StartClient()
        { network.NetworkConfig.ConnectionData=Encoding.UTF8.GetBytes(peer);network.StartClient(); }
        private void Connected(ulong id)
        {
            if(!network.IsServer)return;
            string name=labels[id];var go=Instantiate(avatarPrefab);go.name="Synthetic "+name;
            var avatar=go.GetComponent<PrototypeAvatar>();var adapter=go.GetComponent<NetworkVitalsAdapter>();
            avatar.Streaming=streaming;authorities[name]=new AuthorityWindow(Time.realtimeSinceStartupAsDouble+120);avatar.Authority=authorities[name];
            bool restored=saved.TryGetValue(name,out var capture);
            adapter.ConfigureServer(network,TestConfiguration(),restored?capture:FreshTestCapture());
            adapter.ServerDespawned+=state=>{saved[name]=state;savedPositions[name]=go.transform.position;};
            go.transform.position=restored?savedPositions[name]:new Vector3(name=="A"?-1.5f:1.5f,0.05f,0);
            go.GetComponent<NetworkObject>().SpawnAsPlayerObject(id);
            avatar.SetServerState(go.transform.position,adapter.CurrentHealth);
            Write(new {kind="spawn",peer=name,restored,health=adapter.CurrentHealth,time=adapter.CaptureServer().Snapshot.TimeMs});
        }
        private void Update()
        {
            if(network==null || !enabled)return;
            if(network.SpawnManager!=null)foreach(var obj in network.SpawnManager.SpawnedObjectsList)
                if(obj.TryGetComponent<PrototypeAvatar>(out var avatar))avatar.Streaming=streaming;
            double now=Time.realtimeSinceStartupAsDouble;if(now<nextSample)return;nextSample=now+0.1;
            string path=Path.Combine(output,"command-"+(role=="server"?"server":peer)+".json");
            if(File.Exists(path))
            {
                try
                {
                    var command=JsonConvert.DeserializeObject<Command>(File.ReadAllText(path));
                    if(command!=null && command.id>lastCommand){lastCommand=command.id;Execute(command);}
                }
                catch(Exception error){Write(new {kind="command-error",id=lastCommand,error=error.ToString()});}
            }
            Sample();
        }
        private void Execute(Command command)
        {
            if(command.action=="quit"){Application.Quit();return;}
            if(command.action=="capture") {ScreenCapture.CaptureScreenshot(Path.Combine(output,"client-"+peer+".png"));return;}
            if(role=="client")
            {
                if(command.action=="disconnect"){network.Shutdown();return;}
                if(command.action=="reconnect"){StartCoroutine(Reconnect());return;}
#if !UNITY_SERVER
                var own=network.LocalClient?.PlayerObject?.GetComponent<PrototypeAvatar>();
                if(own==null)throw new InvalidOperationException("HARNESS_OWNER_MISSING");
                if(command.action=="input")own.SetDiagnosticInput(new Vector2(command.x,command.z),0,command.sprint);
#endif
            }
            else
            {
                var id=labels.Single(pair=>pair.Value==command.peer).Key;
                var avatar=network.ConnectedClients[id].PlayerObject.GetComponent<PrototypeAvatar>();
                var adapter=avatar.GetComponent<NetworkVitalsAdapter>();
                switch(command.action)
                {
                    case "damage":adapter.ApplyServerDamage(command.amount,ServerDeathCause.Environment,null,1,10000);break;
                    case "treatment":adapter.BeginServerTreatment(1,500,10,true,false,true);break;
                    case "cancel":adapter.CancelServerTreatment(1);break;
                    case "revoke":authorities[command.peer].Revoke();break;
                    case "snapshot":saved[command.peer]=adapter.CaptureServer();savedPositions[command.peer]=avatar.transform.position;break;
                    default:throw new ArgumentException("HARNESS_COMMAND_UNKNOWN");
                }
            }
            Write(new {kind="command",command.id,command.action,command.peer});
        }
        private IEnumerator Reconnect()
        { yield return new WaitForSecondsRealtime(1);if(!network.IsListening)StartClient(); }
        private void Sample()
        {
            if(network.SpawnManager==null)
            {Write(new {kind="sample",at=Time.realtimeSinceStartupAsDouble,role,peer,server=network.IsServer,client=network.IsClient,rows=Array.Empty<object>()});return;}
            var rows=network.SpawnManager.SpawnedObjectsList.Where(o=>o.GetComponent<NetworkVitalsAdapter>()!=null).Select(o=>{
                var avatar=o.GetComponent<PrototypeAvatar>();var adapter=o.GetComponent<NetworkVitalsAdapter>();
                var state=network.IsServer?adapter.CaptureServer():null;
                return new {owner=o.OwnerClientId,own=o.IsOwner,ready=avatar.Ready.Value,health=avatar.Health.Value,stamina=adapter.Stamina.Value,
                    position=new {x=avatar.Position.Value.x,y=avatar.Position.Value.y,z=avatar.Position.Value.z},state,deathTransitions=network.IsServer?adapter.DeathTransitions:0};
            }).ToArray();
            Write(new {kind="sample",at=Time.realtimeSinceStartupAsDouble,role,peer,server=network.IsServer,client=network.IsClient,rows});
        }
        private void Write(object value)=>File.AppendAllText(Path.Combine(output,(role=="server"?"server":peer)+".ndjson"),JsonConvert.SerializeObject(value)+"\n");
        private static string Argument(string name)
        { var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,name);return index>=0 && index+1<args.Length?args[index+1]:null; }
#if !UNITY_SERVER
        private void OnGUI()
        {
            if(network==null || Application.isBatchMode || role!="client")return;
            GUILayout.BeginArea(new Rect(20,20,530,110),GUI.skin.box);
            GUILayout.Label("V01 runtime • локальный synthetic-стенд • "+peer);
            var own=network.IsListening?network.LocalClient?.PlayerObject:null;
            if(own!=null){var a=own.GetComponent<PrototypeAvatar>();var v=own.GetComponent<NetworkVitalsAdapter>();GUILayout.Label($"Здоровье {a.Health.Value:F1}  Выносливость {v.Stamina.Value:F2}");}
            GUILayout.Label("WASD / Shift • это проверка runtime, не production login");GUILayout.EndArea();
        }
#endif
        private void OnDestroy() { if(network!=null && network.IsListening)network.Shutdown(); }
    }
}
