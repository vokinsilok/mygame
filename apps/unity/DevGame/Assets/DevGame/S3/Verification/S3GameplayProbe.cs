#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.Rendering;
using UnityEngine.Scripting;

namespace DevGame.S3.Verification
{
    // Только owner requests и обычный сетевой ввод Avatar; никаких записей gameplay state.
    [Preserve, DefaultExecutionOrder(1000)]
    public sealed class S3GameplayProbe : MonoBehaviour
    {
        const string Purpose="devgame-s3-qa-v1";
        S1Game game;S1Player player;S3Hud hud;
        string directory,control,server,run,account,owner="",status="waiting_for_owner",failure="";
        JObject command,lastPacket=new JObject(),response,capture;
        readonly JArray automaticWarningFrames=new JArray();
        int warningPaintAttachFrame=-1,warningPaintEntriesAtAttach=-1,automaticWarningAttempts,automaticWarningSkipped;
        bool automaticWarningWriting,automaticWarningCaptureEnabled;
        const int AutomaticWarningFrameLimit=4;
        Guid operation;int sequence=-1,commands;
        int weaponTraceBase,weaponTraceScan;string weaponTraceInstance="";Vector3 weaponSentAim;JObject weaponAckProof;bool weaponPendingObserved;float weaponMaximumActionEnd;
        string weaponBeforeOwnerOperation="";byte weaponBeforeOwnerResult;bool weaponOwnerNvChanged;double weaponOwnerNextRetry;int weaponOwnerSendCount;
        bool complete,submitted,selected,stopped,writingFrame,metricsOnly,wakeWasSleeping;
        int commandLimit=256;float statusInterval=.2f;
        double deadline,started,bootDeadline,sessionDeadline;
        float nextPoll,nextStatus,nextRequest;
        string activeWire="";
        JObject capturedNavigation;
        int actualNavigationSequence,navigationCaptureBaseline,navigationCaptureFrame;
        string capturedNavigationHash="",foreignWorld="";
        bool softwareNavigationReplay;
        double responseReceivedUnix;

        readonly JArray itemDispatchTrace=new JArray();int itemDispatchTraceDropped;
        void TraceItemDispatch(string phase)
        {
            if((bool?)command?["trace_item_dispatch"]!=true)return;
            if(itemDispatchTrace.Count>=8){itemDispatchTraceDropped++;return;}
            itemDispatchTrace.Add(new JObject{["phase"]=phase,["sequence"]=sequence,["operation"]=operation.ToString("D"),
                ["realtime_seconds"]=Time.realtimeSinceStartupAsDouble,["unix_seconds"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d,["frame"]=Time.frameCount,
                ["owner_nv_matches"]=player!=null&&player.LastActionOperation.Value.ToString()==operation.ToString("D"),["owner_nv_result"]=player==null?0:player.LastActionResult.Value});
        }
        static string Env(string name)=>Environment.GetEnvironmentVariable(name)??"";
        static string Arg(string name){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,name);return i>=0&&i+1<a.Length?a[i+1]:"";}
        static string Text(JToken value,string key)=>(string)value?[key]??"";
        static bool S4Qa=>(S1Game.Version=="s4.0.0-dev"&&S1Game.NetworkProtocol==205)||(S1Game.Version=="s5.0.0-dev"&&S1Game.NetworkProtocol==211);
        static bool SupportedQaProfile=>S4Qa||S1Game.Version=="s3.0.0-dev"&&S1Game.NetworkProtocol==204;
        static string QaCommon=>S4Qa?"http://127.0.0.1:5380":"http://127.0.0.1:5280";
        static bool Enabled()
        {
            var flags=Environment.GetCommandLineArgs();
            return SupportedQaProfile&&S3PrivateFiles.Supported && Env("DEVGAME_SYNTHETIC_TEST")=="1" && Env("DEVGAME_S3_QA_PURPOSE")==Purpose
                && Env("DEVGAME_COMMON_URL")==QaCommon && flags.Contains("--s3-gameplay-probe")
                && (!S4Qa||flags.Contains("--s4-world")&&flags.Contains("--s4-qa-adapter"))
                && flags.Contains("--s1-client") && !flags.Any(f=>f=="--s1-server"||f=="--s3-synthetic-driver"||f.StartsWith("--s2-",StringComparison.Ordinal));
        }
        [Preserve,RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if(!Enabled()||FindFirstObjectByType<S3GameplayProbe>()!=null)return;
            var root=new GameObject("S3GameplayProbe");DontDestroyOnLoad(root);root.AddComponent<S3GameplayProbe>();
        }
        void Awake()
        {
            string bootStage="ENV";
            try
            {
                if(!Enabled())throw new IOException("PROBE_DISABLED");
                server=Guid.Parse(Env("DEVGAME_S3_QA_SERVER_ID")).ToString("D");
                run=Guid.ParseExact(Env("DEVGAME_S3_QA_RUN_ID"),"N").ToString("N");
                account=Guid.Parse(Env("DEVGAME_S3_QA_ACCOUNT_ID")).ToString("D");
                if(server==Guid.Empty.ToString("D")||server=="75e6925e-44e7-4786-9a25-6cb21ff6f904"||account==Guid.Empty.ToString("D"))throw new IOException("EMPTY_IDENTITY");
                string project=Path.GetFullPath(Env("DEVGAME_S3_QA_PROJECT_ROOT"));
                string stand=Path.GetFullPath(Env("DEVGAME_S3_QA_STAND"));
                string stands=Path.Combine(project,"work","s3-t3-stand","stands")+Path.DirectorySeparatorChar;
                if(!stand.StartsWith(stands,StringComparison.Ordinal)||Path.GetDirectoryName(stand)!=stands.TrimEnd(Path.DirectorySeparatorChar))throw new IOException("STAND_PATH_REJECTED");
                bootStage="CONFIG";var config=S3PrivateFiles.Json(Path.Combine(stand,"private","config.json"),16384);
                if(Text(config,"purpose")!=Purpose||Text(config,"root")!=project||Text(config,"run_id")!=run||Text(config,"server")!=server
                    ||Text(config,"run")!=Path.GetFileName(stand)||(bool?)config["ready"]!=true||(int?)config["common_port"]!=(S4Qa?5380:5280)||(int?)config["world_port"]!=(S4Qa?8077:7977))throw new IOException("STAND_IDENTITY_REJECTED");
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--s3-comms-text-only")>=0)
                {
                    if(!Guid.TryParseExact(Text(config,"foreign_server"),"D",out var foreign)||foreign==Guid.Empty||foreign.ToString("D")!=Text(config,"foreign_server")||
                        foreign.ToString("D")==server||foreign.ToString("D")=="75e6925e-44e7-4786-9a25-6cb21ff6f904")throw new IOException("QA_FOREIGN_WORLD_INVALID");
                    foreignWorld=foreign.ToString("D");
                }

                bootStage="CONTROL_PATH";control=Path.GetFullPath(Arg("--s3-probe-control"));directory=Path.GetDirectoryName(control);
                if(Path.GetFileName(control)!="control.json"||Path.GetDirectoryName(directory)!=Path.Combine(stand,"private")
                    ||!Path.GetFileName(directory).StartsWith("native-",StringComparison.Ordinal)
                    ||!Guid.TryParseExact(Path.GetFileName(directory).Substring(7),"N",out _))throw new IOException("CONTROL_PATH_REJECTED");
                bootStage="CONTROL_IO";S3PrivateFiles.Directory(directory);var initialControl=S3PrivateFiles.Json(control,24000);
                if(initialControl["capture_warning_first_repaint"]!=null&&initialControl["capture_warning_first_repaint"].Type!=JTokenType.Boolean)
                    throw new IOException("WARNING_CAPTURE_FLAG_TYPE");
                automaticWarningCaptureEnabled=(bool?)initialControl["capture_warning_first_repaint"]??false;
                if(Arg("--s3-probe-command-limit").Length>0)commandLimit=int.Parse(Arg("--s3-probe-command-limit"),System.Globalization.CultureInfo.InvariantCulture);
                if(Arg("--s3-probe-status-interval").Length>0)statusInterval=float.Parse(Arg("--s3-probe-status-interval"),System.Globalization.CultureInfo.InvariantCulture);
                bool soakBudget=commandLimit==65536&&Text(config,"run")=="t3-soak-meshy-r1"&&config["sustain_supplies"]?.Type==JTokenType.Boolean&&(bool?)config["sustain_supplies"]==true&&statusInterval<=2;
                if(commandLimit<1||(commandLimit>4096&&!soakBudget)||!float.IsFinite(statusInterval)||statusInterval<.2f||statusInterval>10)throw new IOException("PROBE_LIMIT_INVALID");
                metricsOnly=Environment.GetCommandLineArgs().Contains("--s3-probe-metrics-only");
                sessionDeadline=Time.realtimeSinceStartupAsDouble+8*60*60+10*60;
                bootDeadline=Time.realtimeSinceStartupAsDouble+30;Application.runInBackground=true;
            }
            catch(Exception error){string code=error.Message??"";if(code.Length<3||code.Length>96||code.Any(c=>c!='_'&&(c<'A'||c>'Z')))code=error.GetType().Name;Debug.LogError("S3_PROBE_BOOT_FAILED "+bootStage+" "+code);Destroy(gameObject);}
        }
        string productionBeforeOperation="";byte productionBeforeResult;bool productionTimerSeen;float productionMaxDuration;
        string uiBeforeAck="";
        uint beforeShots;
        string fireBeforeOwnerOperation="";
        bool manualInput;
        int manualFireEdges,manualLoadEdges,manualReloadEdges;
        double manualFireStarted=-1,longestManualFireHold;
        bool Ready()=>game!=null && !game.IsDedicated && game.Network!=null && game.Network.IsConnectedClient
            && player!=null && player==game.LocalPlayer && player.IsSpawned && player.IsOwner && player.IsClient && !player.IsServer
            && player.Avatar!=null && player.PublicId.Value.Length>0 && player.Items!=null && player.BodyHealth.Count==7 && hud!=null;
        void CheckAdmissionEnvelope()
        {
            var envelope=JObject.Parse(System.Text.Encoding.UTF8.GetString(game.Network.NetworkConfig.ConnectionData));
            if(Text(envelope,"server_id")!=server||Text(envelope,"account_id")!=account||Text(envelope,"profile_version")!=S1Game.Version
                ||!SupportedQaProfile||game.S4WorldProfile!=S4Qa||game.Network.NetworkConfig.ProtocolVersion!=S1Game.NetworkProtocol)throw new IOException("ADMISSION_IDENTITY_MISMATCH");
        }
        void CheckAdmission()
        {
            CheckAdmissionEnvelope();
            string current=player.PublicId.Value.ToString();if(owner.Length>0&&current!=owner)throw new IOException("OWNER_CHANGED");owner=current;
        }
        void Neutral(){if(player?.Avatar!=null)player.Avatar.SetDiagnosticInput(Vector2.zero,player.transform.eulerAngles.y,false);}
        void Fail(string reason){failure=reason;status=reason;complete=true;stopped=true;StopVehicleInput();Neutral();}
        void Finish(string result){status=result;complete=true;StopVehicleInput();Neutral();WriteStep();}
        bool vehicleInputOwned;
        double vehicleInputUntil;
        JObject vehicleInputEvidence;
        S4WorldBootstrap movementBootstrap;string movementManifest="";S4SurfaceManifest movementSurface;
        [Serializable]sealed class ProbeWorldBounds{public S4SurfaceManifest Surface;}
        void StopVehicleInput(){if(vehicleInputOwned){try{game?.Presentation?.StopDiagnosticVehicleInput();}finally{vehicleInputOwned=false;}}}
        bool MovementTargetInside(float x,float z)
        {
            if(!S4Qa)return Math.Abs(x)<=10000&&Math.Abs(z)<=10000;
            var bootstrap=game.GetComponent<S4WorldBootstrap>();if(bootstrap==null||!bootstrap.Initialized||bootstrap.Stopping||bootstrap.OriginalManifest==null)return false;
            if(movementBootstrap!=bootstrap||movementManifest!=bootstrap.ManifestSha256)
            {
                movementSurface=JsonUtility.FromJson<ProbeWorldBounds>(bootstrap.OriginalManifest.text)?.Surface;
                if(movementSurface==null||movementSurface.WorldId!=server||movementSurface.Columns!=32||movementSurface.Rows!=32||movementSurface.TileMeters!=640||!float.IsFinite(movementSurface.Origin.x)||!float.IsFinite(movementSurface.Origin.y))throw new IOException("S4_WORLD_BOUNDS_INVALID");
                movementBootstrap=bootstrap;movementManifest=bootstrap.ManifestSha256;
            }
            return x>=movementSurface.Origin.x&&x<movementSurface.Origin.x+movementSurface.Columns*movementSurface.TileMeters&&z>=movementSurface.Origin.y&&z<movementSurface.Origin.y+movementSurface.Rows*movementSurface.TileMeters;
        }
        float VehicleNumber(string key,float minimum,float maximum)
        {
            var token=command[key];if(token==null||token.Type!=JTokenType.Float&&token.Type!=JTokenType.Integer)throw new IOException("VEHICLE_INPUT_NUMBER_REQUIRED");float value=(float)token;if(!float.IsFinite(value)||value<minimum||value>maximum)throw new IOException("VEHICLE_INPUT_RANGE");return value;
        }
        void VehicleInputCommand(string kind)
        {
            if(!S4Qa||!Environment.GetCommandLineArgs().Contains("--s4-probe-vehicle-input")||game.Presentation==null)throw new IOException("VEHICLE_PROBE_DISABLED");
            string[] keys=kind=="vehicle-input"?new[]{"purpose","run_id","server_id","sequence","expected_owner","expires_unix_seconds","kind","throttle","steer","brake","collective","pitch","roll","seconds"}:new[]{"purpose","run_id","server_id","sequence","expected_owner","expires_unix_seconds","kind"};
            if(command.Properties().Any(p=>!keys.Contains(p.Name)))throw new IOException("VEHICLE_INPUT_FIELDS_REJECTED");
            if(kind!="vehicle-input")
            {game.Presentation.StopDiagnosticVehicleInput();vehicleInputEvidence=game.Presentation.ReadDiagnosticVehicleInput();Finish("vehicle_input_stopped");return;}
            if(!submitted)
            {
                float throttle=VehicleNumber("throttle",-1,1),steer=VehicleNumber("steer",-1,1),brake=VehicleNumber("brake",0,1),collective=VehicleNumber("collective",0,1),pitch=VehicleNumber("pitch",-1,1),roll=VehicleNumber("roll",-1,1),seconds=VehicleNumber("seconds",.01f,29);
                if(seconds>deadline-Time.realtimeSinceStartupAsDouble-.01)throw new IOException("VEHICLE_INPUT_DEADLINE");
                if(!game.Presentation.TryDiagnosticVehicleInput(throttle,steer,brake,collective,pitch,roll,seconds)){vehicleInputEvidence=game.Presentation.ReadDiagnosticVehicleInput();Finish("vehicle_input_not_granted");return;}
                vehicleInputOwned=true;submitted=true;vehicleInputUntil=Time.realtimeSinceStartupAsDouble+seconds;status="vehicle_input_queued";
            }
            var state=game.Presentation.ReadDiagnosticVehicleInput();vehicleInputEvidence=state;
            if((bool?)state["input_active"]!=true){Finish(Text(state,"reason")=="deadline_neutral"&&((ulong?)state["input_wire_packets_sent"]??0)>0?"vehicle_input_completed":"vehicle_input_interrupted");return;}
            if(Time.realtimeSinceStartupAsDouble>=vehicleInputUntil)
            {
                game.Presentation.StopDiagnosticVehicleInput();vehicleInputEvidence=game.Presentation.ReadDiagnosticVehicleInput();
                Finish(((ulong?)vehicleInputEvidence["input_wire_packets_sent"]??0)>0?"vehicle_input_completed":"vehicle_input_not_sent");return;
            }
            status=((ulong?)state["input_wire_packets_sent"]??0)>0?"vehicle_input_wire_sent_without_ack":"vehicle_input_queued";
        }
        JObject ContentReadiness()
        {
            var bootstrap=game?.GetComponent<S4WorldBootstrap>();var result=new JObject{["profile_s4"]=S4Qa,["bootstrap_initialized"]=bootstrap?.Initialized??false};if(!S4Qa||bootstrap==null||!bootstrap.Initialized||player?.Avatar==null)return result;
            string space=player.S4WorldSpace.Value.ToString();result["space"]=space;result["revision"]=bootstrap.Revision;result["manifest_sha256"]=bootstrap.ManifestSha256;result["stopping"]=bootstrap.Stopping;result["collision_ready_at_owner"]=bootstrap.CollisionReady(space,player.Avatar.Position.Value,.5f);
            var surface=bootstrap.Surface;result["surface_resident_scenes"]=surface?.ResidentScenes??0;result["surface_failure"]=surface?.Failure??"";result["navigation_ready_at_owner"]=space==S4InterestIndex.Surface&&surface!=null&&surface.IsNavigationReady(player.Avatar.Position.Value,.5f);return result;
        }
        void Receive(JObject value)
        {
            // Public Hud.Receive ниже используется только для явного software replay.
            // Его callback не является новой сетевой доставкой/серверным ACK.
            if(softwareNavigationReplay)return;
            if(Text(value,"server")!=server)return;
            if(System.Text.Encoding.UTF8.GetByteCount(value.ToString(Formatting.None))>S3PrivateFiles.PacketLimit){Fail("SERVER_PACKET_TOO_LARGE");return;}
            lastPacket=(JObject)Redact(value);
            if(Text(value,"type")=="navigation-update")
            {
                actualNavigationSequence++;
                if(Text(command,"kind")=="navigation-capture"&&submitted&&!complete&&actualNavigationSequence>navigationCaptureBaseline)
                {
                    var context=value["navigation"] as JObject;
                    bool own=Text(context,"owner")==owner&&Guid.TryParseExact(Text(context,"scope"),"N",out var scope)&&scope!=Guid.Empty&&
                        Guid.TryParseExact(Text(context,"clientContext"),"N",out var nonce)&&nonce!=Guid.Empty&&((long?)context?["epoch"]??0)>0;
                    if(!own||value.Properties().Any(p=>!new[]{"server","type","map","group","navigation"}.Contains(p.Name))||!(value["map"] is JObject))
                        throw new IOException("OWN_READONLY_NAVIGATION_REQUIRED");
                    capturedNavigation=(JObject)value.DeepClone();navigationCaptureFrame=Time.frameCount;
                    capturedNavigationHash=WeaponHash(Encoding.UTF8.GetBytes(capturedNavigation.ToString(Formatting.None)));
                    response=new JObject{["actual_server_delivery"]=true,["software_replay"]=false,["capture_sequence"]=actualNavigationSequence,
                        ["capture_frame"]=navigationCaptureFrame,["decoded_payload_sha256"]=capturedNavigationHash,["captured_payload"]=Redact(capturedNavigation)};
                    Finish("navigation_captured_actual_server_payload");return;
                }
            }

            if(Text(command,"kind")!="request"||!submitted||complete||operation==Guid.Empty||!Guid.TryParse(Text(value,"operation"),out var actual)||actual!=operation)return;
            responseReceivedUnix=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d;
            response=(JObject)Redact(value);Finish(Text(response,"error").Length>0?"response_error":"response_received");
        }
        static JToken Redact(JToken source)
        {
            if(source is JObject obj)
            {
                var result=new JObject();
                foreach(var property in obj.Properties())
                {
                    string key=property.Name.Replace("_","").Replace("-","").ToLowerInvariant();
                    if(key=="account"||key=="accountid"||key.StartsWith("session",StringComparison.Ordinal)||key=="ticket"||key=="password"
                        ||key=="accesstoken"||key=="refreshtoken"||key=="authorization"||key=="connectionstring"||key=="credentials"||key=="key"||key.StartsWith("devgame",StringComparison.Ordinal))continue;
                    result[property.Name]=Redact(property.Value);
                }
                return result;
            }
            if(source is JArray rows)return new JArray(rows.Select(Redact));
            return source.DeepClone(); // server quote token нужен для отдельного подтверждения; это не launcher credential.
        }
        void Poll()
        {
            if(Time.unscaledTime<nextPoll||stopped)return;nextPoll=Time.unscaledTime+.05f;
            var incoming=S3PrivateFiles.Json(control,24000);
            if(Text(incoming,"purpose")!=Purpose||Text(incoming,"server_id")!=server||Text(incoming,"run_id")!=run)throw new IOException("CONTROL_IDENTITY_MISMATCH");
            int next=(int?)incoming["sequence"]??-1;double expiry=(double?)incoming["expires_unix_seconds"]??0;
            double now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d;
            if(next<sequence||next<0||expiry<now||expiry>now+31)throw new IOException("CONTROL_SEQUENCE_OR_DEADLINE");
            string wire=incoming.ToString(Formatting.None);
            if(next==sequence){if(wire!=activeWire)throw new IOException("CONTROL_MUTATED_SEQUENCE");return;}
            if(!complete&&command!=null)throw new IOException("CONTROL_OVERLAPPED");
            if(++commands>commandLimit)throw new IOException("COMMAND_LIMIT");
            string expected=Text(incoming,"expected_owner");
            if(expected.Length==0&&Text(incoming,"kind")!="snapshot")throw new IOException("OWNER_BINDING_REQUIRED");
            if(expected.Length>0&&expected!=owner)throw new IOException("CONTROL_OWNER_MISMATCH");
            if(incoming["trace_item_dispatch"]!=null&&(incoming["trace_item_dispatch"].Type!=JTokenType.Boolean||Text(incoming,"kind")!="item-action"||!new[]{"Hands","Use"}.Contains(Text(incoming,"action"))))throw new IOException("ITEM_TRACE_INVALID");
            itemDispatchTrace.Clear();itemDispatchTraceDropped=0;
            sequence=next;command=incoming;activeWire=wire;complete=false;submitted=false;response=null;capture=null;operation=Guid.Empty;weaponAckProof=null;responseReceivedUnix=0;vehicleInputEvidence=null;
            started=Time.realtimeSinceStartupAsDouble;deadline=started+Math.Min(30,expiry-now);status="command_ready";
        }
        bool Capturing=>S2SettingsPanel.IsCapturing||(game?.CommunicationOverlay?.IsCapturing??false);
        void Act()
        {
            if(command==null||complete||stopped)return;
            if(Time.realtimeSinceStartupAsDouble>=deadline){Finish("command_timeout");return;}
            string kind=Text(command,"kind");
            if(kind=="vehicle-input"||kind=="vehicle-stop"||kind=="stop"){VehicleInputCommand(kind);return;}
            if(kind=="snapshot"){Finish("snapshot_ready");return;}
            if(kind=="wrong-world-view")
            {
                if(game.Communication?.ReadDiagnosticText()==null||!Guid.TryParseExact(Text(command,"operation"),"D",out operation)||
                    operation==Guid.Empty||operation.ToString("D")!=Text(command,"operation"))throw new IOException("WRONG_WORLD_PROBE_INVALID");
                var payload=new JObject{["server"]=foreignWorld,["operation"]=operation.ToString("D"),["action"]="view",
                    ["args"]=new JObject{["qaNamespaceProbe"]="s3-wrong-world-view-v1",["qaRunId"]=run}};
                string wire=payload.ToString(Formatting.None);int size=Encoding.UTF8.GetByteCount(wire)*2+32;
                if(size>2048)throw new IOException("WRONG_WORLD_PROBE_TOO_LARGE");
                long sent=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                using(var writer=new Unity.Netcode.FastBufferWriter(size,Unity.Collections.Allocator.Temp))
                {writer.WriteValueSafe(wire);game.Network.CustomMessagingManager.SendNamedMessage("s3-command",Unity.Netcode.NetworkManager.ServerClientId,writer,Unity.Netcode.NetworkDelivery.ReliableFragmentedSequenced);}
                response=new JObject{["local_submitted"]=true,["server_ack"]=false,["submitted_unix_ms"]=sent,["payload"]=payload};
                Finish("wrong_world_view_locally_submitted");return;
            }
            if(kind=="navigation-capture")
            {
                if(game.Communication?.ReadDiagnosticText()==null)throw new IOException("COMMS_TEXT_ONLY_HOOK_REQUIRED");
                if(!submitted){submitted=true;capturedNavigation=null;capturedNavigationHash="";navigationCaptureBaseline=actualNavigationSequence;status="awaiting_actual_navigation";}
                return;
            }
            if(kind=="navigation-replay")
            {
                if(game.Communication?.ReadDiagnosticText()==null||capturedNavigation==null||Text(capturedNavigation,"server")!=server||
                    Text(capturedNavigation["navigation"],"owner")!=owner||capturedNavigationHash!=WeaponHash(Encoding.UTF8.GetBytes(capturedNavigation.ToString(Formatting.None))))
                    throw new IOException("CAPTURED_OWN_NAVIGATION_REQUIRED");
                var before=ReadNavigationCache();
                try{softwareNavigationReplay=true;hud.Receive(capturedNavigation.ToString(Formatting.None));}
                finally{softwareNavigationReplay=false;}
                response=new JObject{["software_replay"]=true,["actual_network_reorder"]=false,["new_server_ack"]=false,
                    ["decoded_payload_sha256"]=capturedNavigationHash,["capture_frame"]=navigationCaptureFrame,
                    ["before"]=before,["after"]=ReadNavigationCache()};
                Finish("navigation_software_replay_observed");return;
            }

            if(kind=="communication")
            {
                if(game.Communication==null||game.Communication.ReadDiagnosticText()==null)throw new IOException("COMMS_TEXT_ONLY_HOOK_REQUIRED");
                if(!System.Text.RegularExpressions.Regex.IsMatch(Text(command,"text"),"^qa-s3-[A-Za-z0-9_-]{1,96}$")||
                    !Enum.TryParse(Text(command,"channel"),out DevGame.S2.Communication.S2TextChannel channel)||
                    (byte)channel>(byte)DevGame.S2.Communication.S2TextChannel.Formation)throw new IOException("COMMS_PAYLOAD_INVALID");
                string recipient=Text(command,"recipient");if(recipient.Length>96||recipient.Any(char.IsControl))throw new IOException("COMMS_RECIPIENT_INVALID");
                var before=game.Communication.ReadDiagnosticText();bool accepted=game.Communication.SendText(channel,Text(command,"text"),recipient);
                var after=game.Communication.ReadDiagnosticText();
                response=new JObject{["local_submitted"]=accepted,["sent_sequence_before"]=before.sent_sequence,["sent_sequence_after"]=after.sent_sequence,
                    ["channel"]=channel.ToString(),["text"]=Text(command,"text"),["recipient"]=recipient,["server_ack"]=false};
                Finish(accepted?"communication_locally_submitted":"communication_locally_rejected");return;
            }

            if(kind=="request")
            {
                if(submitted){if(Text(command,"action")=="view"&&Time.unscaledTime>=nextRequest){nextRequest=Time.unscaledTime+1;hud.Request("view",command["args"] as JObject??new JObject(),operation);}return;}
                if(!Guid.TryParse(Text(command,"operation"),out operation)||operation==Guid.Empty)throw new IOException("OPERATION_REQUIRED");
                string action=Text(command,"action");var args=command["args"] as JObject??new JObject();
                if(action.Length==0||action.Length>64||System.Text.Encoding.UTF8.GetByteCount(args.ToString(Formatting.None))>10000)throw new IOException("REQUEST_INVALID");
                submitted=true;nextRequest=Time.unscaledTime+1;status="request_submitted";hud.Request(action,(JObject)args.DeepClone(),operation);return;
            }
            if(kind=="arrival")
            {
                if(!player.ArrivalSelectionAllowed.Value){Finish("arrival_complete");return;}
                // Выбор S3 допустим до Avatar.Ready: свободную безопасную точку подтверждает сервер.
                if(!submitted){submitted=true;operation=Guid.NewGuid();nextRequest=Time.unscaledTime+5;hud.Request("spawn-select",new JObject{["point"]=(int?)command["choice"]==1?"camp":(int?)command["choice"]==2?"backup":"continue",["kit"]="base"},operation);status="arrival_requested";}
                else if(Time.unscaledTime>=nextRequest){nextRequest=Time.unscaledTime+5;hud.Request("spawn-select",new JObject{["point"]=(int?)command["choice"]==1?"camp":(int?)command["choice"]==2?"backup":"continue",["kit"]="base"},operation);}return;
            }
            // Проверка связки uGUI→adapter→real server; не эмуляция аппаратного клика мыши.
            if(kind=="ui-button"){
                if(game.Presentation?.IsActive!=true||!game.Presentation.BlocksInput){Finish("ui_not_presented");return;}
                string label=Text(command,"label"),buttonName=Text(command,"button_name");bool expectAck=(bool?)command["expect_ack"]??false;
                if(label.Length<1||label.Length>128||label.Any(char.IsControl))throw new IOException("UI_LABEL_INVALID");
                if(buttonName.Length>160||buttonName.Any(char.IsControl))throw new IOException("UI_NAME_INVALID");
                if(!submitted){
                    var buttons=FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b=>b.gameObject.activeInHierarchy&&b.IsInteractable()&&(buttonName.Length==0||b.gameObject.name==buttonName)&&b.GetComponentsInChildren<TMP_Text>().Any(s=>(s.text??"").TrimStart('•',' ').StartsWith(label,StringComparison.Ordinal))).ToArray();
                    if(buttons.Length!=1)return;
                    uiBeforeAck=player.LastActionOperation.Value.ToString();submitted=true;buttons[0].onClick.Invoke();
                    if(!expectAck){response=new JObject{["button_binding_invoked"]=true};Finish("ui_button_invoked");}return;
                }
                if(expectAck&&player.LastActionOperation.Value.ToString()!=uiBeforeAck&&Guid.TryParse(player.LastActionOperation.Value.ToString(),out var uiAck)&&uiAck!=Guid.Empty&&(player.LastActionResult.Value==1||player.LastActionResult.Value==2)){
                    response=new JObject{["button_binding_invoked"]=true,["owner_action_ack"]=true,["operation"]=uiAck.ToString("D")};Finish(player.LastActionResult.Value==1?"ui_action_confirmed":"ui_action_rejected");
                }return;
            }
            if(kind=="weapon-action")
            {
                string requested=Text(command,"action");
                if(!new[]{"OpenBolt","CloseBolt","LoadFixedRound","LoadSpareRound","ReloadMagazine","ClearWeaponMalfunction","Fire"}.Contains(requested)||!Enum.TryParse(requested,out ExpeditionAction weaponAction)||
                    !Guid.TryParse(Text(command,"operation"),out operation)||operation==Guid.Empty)throw new IOException("WEAPON_ACTION_INVALID");
                int expected=(int?)command["expect_result"]??1,shotDelta=(int?)command["expect_shots_delta"]??0;
                bool lost=(bool?)command["allow_ack_lost"]??false;
                if(command["owner_nv_commit"]!=null&&command["owner_nv_commit"].Type!=JTokenType.Boolean)throw new IOException("WEAPON_OWNER_NV_FLAG_INVALID");
                bool ownerNvOnly=(bool?)command["owner_nv_commit"]??false;
                if(command["observe_pending"]!=null&&(command["observe_pending"].Type!=JTokenType.Boolean||(requested!="ClearWeaponMalfunction"&&requested!="ReloadMagazine")||!ownerNvOnly||lost))throw new IOException("WEAPON_PENDING_OBSERVATION_FLAG_INVALID");
                bool observePending=(bool?)command["observe_pending"]??false;
                if(ownerNvOnly&&lost)throw new IOException("WEAPON_OWNER_NV_CANNOT_PROVE_LOST_ACK");
                if(expected<1||expected>2||shotDelta<0||shotDelta>1||lost&&(requested!="LoadFixedRound"||expected!=1))throw new IOException("WEAPON_EXPECTATION_INVALID");
                if(!submitted)
                {
                    if(Capturing||(game.Presentation?.BlocksInput??false)||(game.GetComponent<S2Hud>()?.Open??false))throw new IOException("WEAPON_INPUT_BLOCKED");
                    if(ownerNvOnly&&player.LastWeaponOperation.Value.ToString()==operation.ToString("D"))throw new IOException("WEAPON_OWNER_OPERATION_NOT_FRESH");
                    var context=WeaponTraceContext();weaponTraceBase=weaponTraceScan=context==null?0:(int)context["max_sequence"];weaponTraceInstance=context==null?"":Text(context,"instance");
                    var provided=command["aim"] as JObject;
                    if(provided!=null)weaponSentAim=new Vector3((float?)provided["x"]??float.NaN,(float?)provided["y"]??float.NaN,(float?)provided["z"]??float.NaN);
                    else if(weaponAction==ExpeditionAction.Fire){var camera=player.GetComponentInChildren<Camera>();if(camera==null)throw new IOException("FIRE_CAMERA_REQUIRED");weaponSentAim=camera.transform.forward;}
                    else weaponSentAim=Vector3.zero;
                    if(!float.IsFinite(weaponSentAim.sqrMagnitude)||weaponAction==ExpeditionAction.Fire&&(weaponSentAim.sqrMagnitude<.9f||weaponSentAim.sqrMagnitude>1.1f)||weaponAction!=ExpeditionAction.Fire&&weaponSentAim!=Vector3.zero)throw new IOException("WEAPON_PAYLOAD_INVALID");
                    beforeShots=player.Shots.Value;weaponPendingObserved=false;weaponMaximumActionEnd=0;
                    weaponBeforeOwnerOperation=player.LastWeaponOperation.Value.ToString();weaponBeforeOwnerResult=player.LastWeaponResult.Value;weaponOwnerNvChanged=false;
                    submitted=true;weaponOwnerSendCount=1;weaponOwnerNextRetry=Time.realtimeSinceStartupAsDouble+.8;player.Request(weaponAction,weaponSentAim,operation);status="weapon_action_submitted";
                }
                string ownerOperation=player.LastWeaponOperation.Value.ToString();byte ownerResult=player.LastWeaponResult.Value;
                bool ownerChanged=ownerOperation!=weaponBeforeOwnerOperation||ownerResult!=weaponBeforeOwnerResult;weaponOwnerNvChanged|=ownerChanged;
                if(player.ActionEnds.Value>0||player.WeaponAction.Value>=0){weaponPendingObserved=true;weaponMaximumActionEnd=Math.Max(weaponMaximumActionEnd,player.ActionEnds.Value);}
                if(observePending&&player.WeaponAction.Value==(int)weaponAction&&player.ActionDuration.Value>0&&player.ActionEnds.Value>game.Network.ServerTime.Time)
                {
                    bool terminal=ownerChanged&&ownerOperation==operation.ToString("D")&&(ownerResult==1||ownerResult==2);
                    response=new JObject{["operation"]=operation.ToString("D"),["terminal"]=false,["pending_timer_observed"]=true,["terminal_ack_observed"]=terminal,
                        ["remaining_seconds"]=player.ActionEnds.Value-game.Network.ServerTime.Time,["duration"]=player.ActionDuration.Value,["fresh_server_ack_trace"]=false};
                    Finish(terminal?"weapon_premature_terminal_ack":"weapon_action_pending_observed");return;
                }
                if(ownerNvOnly)
                {
                    if(ownerOperation!=operation.ToString("D")||!ownerChanged)
                    {
                        if(ownerOperation!=operation.ToString("D")&&Time.realtimeSinceStartupAsDouble>=weaponOwnerNextRetry)
                        {player.Request(weaponAction,weaponSentAim,operation);weaponOwnerSendCount++;weaponOwnerNextRetry=Time.realtimeSinceStartupAsDouble+.8;}
                        return;
                    }
                    if(ownerResult!=1&&ownerResult!=2)return;
                    if(ownerResult!=expected)throw new IOException("WEAPON_OWNER_RESULT_UNEXPECTED");
                    if(player.Shots.Value<beforeShots)throw new IOException("WEAPON_SHOT_COUNTER_REGRESSED");
                    uint observedShots=player.Shots.Value-beforeShots,expectedShots=(uint)(ownerResult==2?0:shotDelta);
                    if(observedShots>expectedShots)throw new IOException("WEAPON_UNEXPECTED_EXTRA_SHOTS");
                    if(observedShots!=expectedShots)return;
                    response=new JObject{["operation"]=operation.ToString("D"),["result"]=(int)ownerResult,["expected_result"]=expected,
                        ["fresh_owner_nv"]=true,["fresh_server_ack_trace"]=false,["owner_nv_changed"]=true,["request_attempts"]=weaponOwnerSendCount,
                        ["owner_nv_before"]=new JObject{["operation"]=weaponBeforeOwnerOperation,["result"]=(int)weaponBeforeOwnerResult},
                        ["owner_nv_after"]=new JObject{["operation"]=ownerOperation,["result"]=(int)ownerResult},
                        ["new_timer_observed"]=weaponPendingObserved,["maximum_action_end"]=weaponMaximumActionEnd,["shots_delta"]=observedShots,
                        ["sent_aim"]=new JObject{["x"]=weaponSentAim.x,["y"]=weaponSentAim.y,["z"]=weaponSentAim.z}};
                    Finish(ownerResult==1?"weapon_action_owner_confirmed":"weapon_action_owner_rejected");return;
                }
                if(weaponAckProof==null)
                {
                    var context=WeaponTraceContext();
                    if(context==null)return;
                    string instance=Text(context,"instance");if(weaponTraceInstance.Length==0)weaponTraceInstance=instance;else if(instance!=weaponTraceInstance)throw new IOException("WEAPON_TRACE_INSTANCE_CHANGED");
                    int maximum=(int)context["max_sequence"];string payload=WeaponPayloadHash(weaponAction,weaponSentAim);
                    for(int index=weaponTraceScan+1;index<=maximum;index++)
                    {
                        string tracePath=Path.Combine(directory,$"weapon-trace-{index:D4}.json");if(!File.Exists(tracePath))continue;
                        var trace=S3PrivateFiles.Json(tracePath,8192);ValidateWeaponTraceIdentity(trace);
                        if((int?)trace["sequence"]!=index||Text(trace,"instance")!=weaponTraceInstance)throw new IOException("WEAPON_TRACE_SEQUENCE_INVALID");
                        weaponTraceScan=index;
                        string traceKind=Text(trace,"kind");
                        if((traceKind=="weapon_ack"||lost&&traceKind=="weapon_ack_suppressed")&&Text(trace,"operation")==operation.ToString("D")&&
                            (int?)trace["action"]==(int)weaponAction&&Text(trace,"payload_hash")==payload&&((int?)trace["result"]==1||(int?)trace["result"]==2))
                        {weaponAckProof=trace;break;}
                    }
                }
                if(weaponAckProof==null)return;
                int actualResult=(int)weaponAckProof["result"],actualShotDelta=actualResult==2?0:shotDelta;
                if(player.Shots.Value>beforeShots+actualShotDelta)throw new IOException("WEAPON_UNEXPECTED_EXTRA_SHOTS");
                if(player.Shots.Value!=beforeShots+actualShotDelta)return;
                bool suppressed=Text(weaponAckProof,"kind")=="weapon_ack_suppressed";
                bool ownerMatches=ownerOperation==operation.ToString("D")&&ownerResult==actualResult;
                if(!suppressed&&!ownerMatches)return;
                // Same-value NV replay need not cross NGO again. Fresh stdout proves server outcome;
                // only a post-submit owner NV change to this exact outcome proves a new owner transition.
                response=new JObject{["operation"]=operation.ToString("D"),["result"]=actualResult,["expected_result"]=expected,["server_ack_suppressed"]=suppressed,
                    ["fresh_server_ack_trace"]=!suppressed,["fresh_server_ack_suppression_trace"]=suppressed,
                    ["owner_nv_matches"]=ownerMatches,["owner_nv_changed"]=weaponOwnerNvChanged,["transport_transition_observed"]=!suppressed&&ownerMatches&&ownerChanged,
                    ["owner_nv_before"]=new JObject{["operation"]=weaponBeforeOwnerOperation,["result"]=(int)weaponBeforeOwnerResult},["owner_nv_after"]=new JObject{["operation"]=ownerOperation,["result"]=(int)ownerResult},
                    ["new_timer_observed"]=weaponPendingObserved,["maximum_action_end"]=weaponMaximumActionEnd,["trace_sequence"]=(int)weaponAckProof["sequence"],["trace_after_sequence"]=weaponTraceBase,["trace_instance"]=weaponTraceInstance,
                    ["sent_aim"]=new JObject{["x"]=weaponSentAim.x,["y"]=weaponSentAim.y,["z"]=weaponSentAim.z},["shots_delta"]=actualShotDelta};
                Finish(suppressed?"weapon_action_ack_lost":actualResult==1?"weapon_action_confirmed":"weapon_action_rejected");return;
            }
            if(kind=="fire")
            {
                if(!Guid.TryParse(Text(command,"operation"),out operation)||operation==Guid.Empty)throw new IOException("FIRE_OPERATION_REQUIRED");
                if(command["owner_nv_commit"]!=null&&command["owner_nv_commit"].Type!=JTokenType.Boolean)throw new IOException("FIRE_OWNER_NV_FLAG_INVALID");
                bool ownerNv=(bool?)command["owner_nv_commit"]??false;
                if(!submitted)
                {
                    if(Capturing||(game.Presentation?.BlocksInput??false)||(game.GetComponent<S2Hud>()?.Open??false)||player.ArrivalSelectionAllowed.Value||player.S3ControlBlocked.Value||game.S3Blocking)throw new IOException("FIRE_INPUT_BLOCKED");
                    Vector3 aim;
                    if(command["aim"] is JObject provided){
                        if(provided.Count!=3||new[]{"x","y","z"}.Any(k=>provided[k]==null||(provided[k].Type!=JTokenType.Integer&&provided[k].Type!=JTokenType.Float)))throw new IOException("FIRE_AIM_INVALID");
                        aim=new Vector3((float?)provided["x"]??float.NaN,(float?)provided["y"]??float.NaN,(float?)provided["z"]??float.NaN);
                        if(!float.IsFinite(aim.sqrMagnitude)||aim.sqrMagnitude<.9f||aim.sqrMagnitude>1.1f)throw new IOException("FIRE_AIM_INVALID");
                    }else{
                        if(command["aim"]!=null)throw new IOException("FIRE_AIM_INVALID");
                        var camera=player.GetComponentInChildren<Camera>();if(camera==null)throw new IOException("FIRE_CAMERA_REQUIRED");aim=camera.transform.forward;
                    }
                    if(ownerNv){fireBeforeOwnerOperation=player.LastWeaponOperation.Value.ToString();if(fireBeforeOwnerOperation==operation.ToString("D"))throw new IOException("FIRE_OLD_OWNER_OPERATION_NOT_FRESH");}
                    beforeShots=player.Shots.Value;submitted=true;
                    player.Request(ExpeditionAction.Fire,aim,operation);status="fire_submitted";
                }
                if(player.Shots.Value>beforeShots+1)throw new IOException("UNEXPECTED_EXTRA_SHOTS");
                if(ownerNv){
                    bool matches=player.LastWeaponOperation.Value.ToString()==operation.ToString("D");int result=player.LastWeaponResult.Value;
                    if(matches&&result==2){
                        response=new JObject{["operation"]=operation.ToString("D"),["shot_commit_observed"]=false,["owner_NV_observed"]=true,["owner_NV_result"]=result,["ack_observed"]=false};Finish("fire_commit_rejected");return;
                    }
                    if(matches&&result==1&&player.Shots.Value==beforeShots+1){
                        response=new JObject{["operation"]=operation.ToString("D"),["shot_commit_observed"]=true,["shots_delta"]=1,["owner_NV_observed"]=true,["owner_NV_result"]=result,["ack_observed"]=false};Finish("fire_commit_observed");
                    }
                    return;
                }
                if(player.Shots.Value==beforeShots+1)
                {
                    response=new JObject{["operation"]=operation.ToString("D"),["shot_commit_observed"]=true,["shots_delta"]=1,["ack_observed"]=false};Finish("fire_commit_observed");
                }
                return;
            }
            if(kind=="item-action")
            {
                string action=Text(command,"action");
                if(!new[]{"Hands","Equip","Use","Sleep","Wake","Gather","CraftBandage","Aid","Revive","Melee"}.Contains(action)||!Enum.TryParse(action,out S2Action itemAction)
                    ||!Guid.TryParse(Text(command,"operation"),out operation)||operation==Guid.Empty)throw new IOException("ITEM_ACTION_INVALID");
                if(command["melee_owner_commit"]!=null&&(action!="Melee"||command["melee_owner_commit"].Type!=JTokenType.Boolean))throw new IOException("MELEE_OWNER_COMMIT_FLAG_INVALID");
                bool meleeOwner=(bool?)command["melee_owner_commit"]??false;
                bool production=action=="Gather"||action=="CraftBandage",savedReplay=(bool?)command["saved_replay"]??false;
                bool stopAfterPending=(bool?)command["stop_after_pending"]??false;
                if(stopAfterPending&&(action!="CraftBandage"||savedReplay))throw new IOException("PENDING_OBSERVATION_REQUIRES_NEW_CRAFT");
                ulong sourceTarget=ulong.MaxValue;
                bool medical=action=="Aid"||action=="Revive";S2BodyPart medicalPart=S2BodyPart.Chest;
                if(medical){
                    string targetPublic=Text(command,"target_public_id");int part=(int?)command["part"]??-1;
                    if(targetPublic.Length<1||targetPublic.Length>64||command["target_client_id"]?.Type!=JTokenType.Integer
                        ||!ulong.TryParse(command["target_client_id"].ToString(),out sourceTarget)||sourceTarget==ulong.MaxValue||sourceTarget==player.OwnerClientId
                        ||part<0||part>6)throw new IOException("MEDICAL_TARGET_OR_PART_INVALID");
                    var patients=FindObjectsByType<S1Player>(FindObjectsSortMode.None).Where(p=>p.IsSpawned&&p.OwnerClientId==sourceTarget&&p.PublicId.Value.ToString()==targetPublic).ToArray();
                    if(patients.Length!=1)throw new IOException("MEDICAL_ACTUAL_PUBLIC_TARGET_NOT_FOUND");medicalPart=(S2BodyPart)part;
                }else if(command["target_client_id"]!=null||command["target_public_id"]!=null||command["part"]!=null)throw new IOException("UNEXPECTED_MEDICAL_TARGET_FIELDS");
                if(action=="Gather"){int source=(int?)command["source_index"]??-1;if(source<0||source>1||Text(command,"item").Length>0)throw new IOException("GATHER_SOURCE_INVALID");sourceTarget=(ulong)source;}
                else if(command["source_index"]!=null||savedReplay&&!production)throw new IOException("PRODUCTION_REPLAY_OR_SOURCE_INVALID");
                Guid item=Guid.Empty;if(action!="Wake"&&action!="Sleep"&&action!="Gather"&&action!="Melee"&&(!Guid.TryParse(Text(command,"item"),out item)||item==Guid.Empty))throw new IOException("ITEM_UID_REQUIRED");
                if(!submitted){
                    if(medical){uiBeforeAck=player.LastActionOperation.Value.ToString();if(uiBeforeAck==operation.ToString("D"))throw new IOException("MEDICAL_OLD_ACK_NOT_FRESH_ACTION");}
                    if(meleeOwner){uiBeforeAck=player.LastActionOperation.Value.ToString();if(uiBeforeAck==operation.ToString("D"))throw new IOException("MELEE_OLD_ACK_NOT_FRESH_ACTION");}
                    if(production){
                        if(player.ActionEnds.Value>0)throw new IOException("PRODUCTION_ACTION_ALREADY_PENDING");
                        productionBeforeOperation=player.LastActionOperation.Value.ToString();productionBeforeResult=player.LastActionResult.Value;productionTimerSeen=false;productionMaxDuration=0;
                        bool priorMatches=productionBeforeOperation==operation.ToString("D")&&productionBeforeResult==1;
                        if(action=="Gather"?savedReplay!=priorMatches:priorMatches)throw new IOException("PRODUCTION_OPERATION_BASELINE_MISMATCH");
                    }
                    wakeWasSleeping=player.Sleeping.Value;submitted=true;nextRequest=Time.unscaledTime+5;TraceItemDispatch("client-dispatch");player.Request(itemAction,item,target:sourceTarget,bodyPart:medicalPart,operation:operation);status="item_action_submitted";
                    if(itemAction==S2Action.Melee&&!meleeOwner){
                        response=new JObject{["operation"]=operation.ToString("D"),["owner_intent_submitted"]=true,["ack_observed"]=false};
                        Finish("melee_intent_submitted");return;
                    }
                }
                if(production&&player.ActionEnds.Value>0){productionTimerSeen=true;productionMaxDuration=Math.Max(productionMaxDuration,player.ActionDuration.Value);}
                if(stopAfterPending&&productionTimerSeen&&player.ActionEnds.Value>0){
                    bool premature=player.LastActionOperation.Value.ToString()==operation.ToString("D")&&player.LastActionResult.Value==1;
                    response=new JObject{["operation"]=operation.ToString("D"),["terminal"]=false,["pending_timer_observed"]=true,["terminal_success_ack_observed"]=premature,
                        ["remaining_seconds"]=player.ActionEnds.Value-game.Network.ServerTime.Time,["action_duration"]=player.ActionDuration.Value,
                        ["owner_nv_before"]=new JObject{["operation"]=productionBeforeOperation,["result"]=(int)productionBeforeResult},
                        ["owner_nv_after"]=new JObject{["operation"]=player.LastActionOperation.Value.ToString(),["result"]=(int)player.LastActionResult.Value}};
                    Finish(premature?"production_premature_success_ack":"production_pending_observed");return;
                }
                if(action=="Sleep"){
                    if(player.Sleeping.Value){response=new JObject{["ack_observed"]=false,["sleeping_transition_observed"]=!wakeWasSleeping};Finish(wakeWasSleeping?"sleep_already_asleep":"sleep_observed");}else if(Time.unscaledTime>=nextRequest){nextRequest=Time.unscaledTime+5;player.Request(itemAction,item,operation:operation);}return;
                }
                if(action=="Wake")
                {
                    if(!player.Sleeping.Value){response=new JObject{["ack_observed"]=false,["sleeping_transition_observed"]=wakeWasSleeping};Finish(wakeWasSleeping?"wake_observed":"wake_already_awake");}else if(Time.unscaledTime>=nextRequest){nextRequest=Time.unscaledTime+5;player.Request(itemAction,item,operation:operation);}return;
                }
                if(Guid.TryParse(player.LastActionOperation.Value.ToString(),out var receipt)&&receipt==operation&&(player.LastActionResult.Value==1||player.LastActionResult.Value==2))
                {
                    if(production){
                        bool changed=player.LastActionOperation.Value.ToString()!=productionBeforeOperation||player.LastActionResult.Value!=productionBeforeResult;
                        if(player.LastActionResult.Value==1&&!(action=="CraftBandage"&&savedReplay)&&(!productionTimerSeen||player.ActionEnds.Value>0))return;
                        if(action=="CraftBandage"&&savedReplay&&productionTimerSeen)throw new IOException("CRAFT_REPLAY_STARTED_NEW_TIMER");
                        if(player.LastActionResult.Value==1&&(!savedReplay||action=="CraftBandage")&&!changed)throw new IOException("PRODUCTION_FRESH_OWNER_TRANSITION_MISSING");
                        response=new JObject{["operation"]=operation.ToString("D"),["result"]=(int)player.LastActionResult.Value,["source_index"]=action=="Gather"?(JToken)(int)sourceTarget:JValue.CreateNull(),
                            ["owner_nv_matches"]=true,["owner_nv_changed"]=changed,["transport_transition_observed"]=changed,["timer_cycle_observed"]=productionTimerSeen&&player.ActionEnds.Value<=0,["maximum_action_duration"]=productionMaxDuration,["saved_replay"]=savedReplay,
                            ["owner_nv_before"]=new JObject{["operation"]=productionBeforeOperation,["result"]=(int)productionBeforeResult},["owner_nv_after"]=new JObject{["operation"]=player.LastActionOperation.Value.ToString(),["result"]=(int)player.LastActionResult.Value},["elapsed_seconds"]=Time.realtimeSinceStartupAsDouble-started};
                        Finish(player.LastActionResult.Value==1?"item_action_confirmed":"item_action_rejected");return;
                    }
                    TraceItemDispatch("client-ack-observed");
                    response=new JObject{["operation"]=operation.ToString("D"),["ack_observed"]=true,["result"]=(int)player.LastActionResult.Value};
                    if(meleeOwner){response["fresh_owner_ack"]=player.LastActionOperation.Value.ToString()!=uiBeforeAck;response["fresh_server_ack_trace"]=false;response["impact_commit_owner_result"]=player.LastActionResult.Value==1;}
                    if(medical){response["target_public_id"]=Text(command,"target_public_id");response["target_client_id"]=sourceTarget;response["part"]=(int)medicalPart;response["fresh_owner_ack"]=player.LastActionOperation.Value.ToString()!=uiBeforeAck;}
                    Finish(player.LastActionResult.Value==1?"item_action_confirmed":"item_action_rejected");return;
                }
                if(production){
                    if(action=="CraftBandage"&&savedReplay&&Time.realtimeSinceStartupAsDouble-started>=5){
                        response=new JObject{["operation"]=operation.ToString("D"),["fresh_owner_nv_transition"]=false,["timer_cycle_observed"]=productionTimerSeen,
                            ["reason"]="CRAFT_REPLAY_NO_FRESH_ACK_WITHIN_5S",["owner_nv_before"]=new JObject{["operation"]=productionBeforeOperation,["result"]=(int)productionBeforeResult},
                            ["owner_nv_after"]=new JObject{["operation"]=player.LastActionOperation.Value.ToString(),["result"]=(int)player.LastActionResult.Value}};
                        Finish("production_replay_ack_unavailable");
                    }
                    return; // One real production intent, no automatic retry or synthetic completion.
                }
                if(Time.unscaledTime>=nextRequest){nextRequest=Time.unscaledTime+5;TraceItemDispatch("client-dispatch");player.Request(itemAction,item,target:sourceTarget,bodyPart:medicalPart,operation:operation);}return;
            }
            if(kind=="menu")
            {
                if(Capturing){Finish("presentation_capture_active");return;}
                string menu=Text(command,"menu");var presentation=game.Presentation;
                if(menu=="inventory"||menu=="trade")
                {
                    if(presentation?.IsActive!=true){Finish("presentation_unavailable");return;}
                    if(player.ArrivalSelectionAllowed.Value||player.S3ControlBlocked.Value||game.S3Blocking){Finish("presentation_blocked");return;}
                    if(menu=="inventory")presentation.ShowInventory();else presentation.ShowTradeCatalog();
                }
                else if(menu=="f8"){presentation?.CloseAll();game.GetComponent<S2Hud>()?.OpenTab(7);}
                else if(menu=="profile"){var editor=game.GetComponent<S2Hud>();if(editor==null)throw new IOException("PROFILE_EDITOR_UNAVAILABLE");presentation?.CloseAll();editor.OpenTab(5);}

                else if(menu=="close"){presentation?.CloseAll();game.GetComponent<S2Hud>()?.Close();}
                else throw new IOException("MENU_INVALID");
                Finish("presentation_hook_invoked");return;
            }
            if(kind=="capture"){if(!writingFrame){writingFrame=true;StartCoroutine(Capture());}return;}
            if(kind=="wait"){double delay=(double?)command["seconds"]??0;if(delay<0||delay>29)throw new IOException("WAIT_INVALID");if(Time.realtimeSinceStartupAsDouble-started>=delay)Finish("wait_complete");return;}
            if(kind=="manual"){double delay=(double?)command["seconds"]??0;if(delay<0||delay>29)throw new IOException("MANUAL_WINDOW_INVALID");if(Time.realtimeSinceStartupAsDouble-started>=delay)Finish("manual_window_complete");return;}
            if(kind=="move")
            {
                if(!player.Avatar.Ready.Value||Capturing||player.Life.Value!=0||player.Sleeping.Value||player.ArrivalSelectionAllowed.Value||player.S3ControlBlocked.Value||game.S3Blocking||(game.Presentation?.BlocksInput??false)||(game.GetComponent<S2Hud>()?.Open??false)){Finish("movement_blocked");return;}
                float x=(float?)command["x"]??float.NaN,z=(float?)command["z"]??float.NaN,tolerance=(float?)command["tolerance"]??.4f;
                if(!float.IsFinite(x)||!float.IsFinite(z)||!MovementTargetInside(x,z)||!float.IsFinite(tolerance)||tolerance<.05f||tolerance>2)throw new IOException("MOVEMENT_INVALID");
                var stanceProperty=command.Property("stance");
                if(stanceProperty!=null){
                    var stanceToken=stanceProperty.Value;
                    if(stanceToken.Type!=JTokenType.Integer||!int.TryParse(stanceToken.ToString(Formatting.None),System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int posture)||posture<0||posture>2)throw new IOException("MOVEMENT_STANCE_INVALID");
                    player.Avatar.SetDiagnosticLocomotion((DevGame.Prototype.Core.PrototypeStance)posture,false,0,0,false,false);
                }
                var delta=new Vector3(x,player.Avatar.Position.Value.y,z)-player.Avatar.Position.Value;
                if(delta.magnitude<=tolerance){Finish("movement_arrived");return;}
                // Обычный аналоговый ввод замедляет подход к точке при задержке сетевой позиции.
                // Порог прибытия, срок команды и серверная физика остаются прежними.
                var moveStance=player.Avatar.Stance.Value;
                float approachMeters=moveStance==DevGame.Prototype.Core.PrototypeStance.Prone?.5f:moveStance==DevGame.Prototype.Core.PrototypeStance.Crouched?1.5f:2f;
                float amount=Mathf.Clamp01(delta.magnitude/approachMeters);
                player.Avatar.SetDiagnosticInput(Vector2.up*amount,Mathf.Repeat(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,360),(bool?)command["sprint"]??false);status="network_movement_input";return;
            }
            throw new IOException("COMMAND_KIND_INVALID");
        }
        JArray WarningRepaintsInFrame(int frame)
        {
            var rows=hud?.ReadDiagnosticWarningPaints()["entries"] as JArray;
            return new JArray((rows??new JArray()).OfType<JObject>().Where(p=>(int?)p["last_frame"]==frame)
                .Select(p=>p.DeepClone()));
        }
        JObject ReadActualFrame(string file,int expectedWarningFrame=-1,string expectedWarningKey="")
        {
            Texture2D frame=null;
            try
            {
                int currentFrame=Time.frameCount;
                if(expectedWarningFrame>=0&&(currentFrame!=expectedWarningFrame||!Application.isFocused))
                    throw new IOException("WARNING_CAPTURE_FRAME_OR_FOCUS_MISSED");
                var camera=player?.GetComponentsInChildren<Camera>().FirstOrDefault(c=>c.enabled&&c.gameObject.activeInHierarchy);
                if((expectedWarningFrame<0&&camera==null)||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null||Screen.width<16||Screen.height<16||Screen.width>8192||Screen.height>8192)throw new IOException("ACTUAL_FRAME_UNAVAILABLE");
                var repaints=WarningRepaintsInFrame(currentFrame);
                if(expectedWarningFrame>=0&&!repaints.OfType<JObject>().Any(p=>Text(p,"warning_key")==expectedWarningKey
                    &&(int?)p["first_frame"]==currentFrame&&(bool?)p["blocks"]==true))
                    throw new IOException("WARNING_REPAINT_NOT_IN_FRAME");
                frame=new Texture2D(Screen.width,Screen.height,TextureFormat.RGBA32,false);
                frame.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);frame.Apply();
                if(frame.GetRawTextureData<byte>().Length!=(long)Screen.width*Screen.height*4)throw new IOException("RGBA_READBACK_INVALID");
                byte[] png=frame.EncodeToPNG();if(png==null||png.Length<64)throw new IOException("PNG_READBACK_INVALID");
                S3PrivateFiles.Write(Path.Combine(directory,file),png,32*1024*1024);
                using(var sha=SHA256.Create())return new JObject{["file"]=file,["sha256"]=BitConverter.ToString(sha.ComputeHash(png)).Replace("-","").ToLowerInvariant(),
                    ["width"]=Screen.width,["height"]=Screen.height,["format"]="RGBA32",["frame"]=currentFrame,["actual_screen_readback"]=true,
                    ["focused_at_capture"]=Application.isFocused,["graphics_device"]=SystemInfo.graphicsDeviceType.ToString(),
                    ["captured_unix_seconds"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d,
                    ["warning_paint_instance"]=hud?.ReadDiagnosticWarningPaints()["instance"]?.DeepClone(),
                    ["warning_paint_binding_epoch"]=hud?.ReadDiagnosticWarningPaints()["binding_epoch"]?.DeepClone(),
                    ["avatar_camera_present"]=camera!=null,["owner_ready_at_capture"]=Ready(),
                    ["warning_repaints_in_frame"]=repaints};
            }
            finally{if(frame!=null)Destroy(frame);}
        }
        void FirstWarningRepaint(string warningKey,int frame)
        {
            try
            {
                if(!automaticWarningCaptureEnabled||stopped||hud==null||!WarningRepaintsInFrame(frame).OfType<JObject>().Any(p=>Text(p,"warning_key")==warningKey&&(bool?)p["blocks"]==true))return;
                if(game==null||game.IsDedicated||game.Network?.IsConnectedClient!=true
                    ||Text(hud.ReadDiagnosticWarningPaints(),"server_id")!=server){automaticWarningSkipped++;return;}
                CheckAdmissionEnvelope(); // Срабатывает и до Avatar Ready: первый GUI кадр не ждёт poll/ACK.
                if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
                if(automaticWarningWriting||automaticWarningAttempts>=AutomaticWarningFrameLimit)return;
                automaticWarningWriting=true;int attempt=++automaticWarningAttempts;
                StartCoroutine(CaptureFirstWarningFrame(frame,warningKey,attempt));
            }
            catch(Exception){automaticWarningWriting=false;automaticWarningSkipped++;}
        }
        IEnumerator CaptureFirstWarningFrame(int expectedFrame,string warningKey,int attempt)
        {
            // Первый actual OnGUI Repaint → конец ТОГО ЖЕ кадра, независимо от polling/command ACK.
            yield return new WaitForEndOfFrame();
            try
            {
                if(stopped||game.Network?.IsConnectedClient!=true)throw new IOException("WARNING_CAPTURE_STOPPED");
                CheckAdmissionEnvelope();
                var observed=ReadActualFrame($"warning-paint-{attempt:D2}.png",expectedFrame,warningKey);
                observed["trigger_warning_key"]=warningKey;observed["attempt"]=attempt;observed["status"]="captured";automaticWarningFrames.Add(observed);
            }
            catch(Exception)
            {automaticWarningFrames.Add(new JObject{["attempt"]=attempt,["status"]="frame_or_readback_unavailable",
                ["trigger_warning_key"]=warningKey,["expected_frame"]=expectedFrame,["observed_frame"]=Time.frameCount,["actual_screen_readback"]=false});}
            finally{automaticWarningWriting=false;}
        }
        IEnumerator Capture()
        {
            yield return new WaitForEndOfFrame();
            try
            {
                if(complete||stopped||Time.realtimeSinceStartupAsDouble>=deadline)throw new IOException("CAPTURE_DEADLINE");
                capture=ReadActualFrame($"step-{sequence:D4}.png");Finish("capture_written");
            }
            catch(Exception){if(!stopped)Finish("capture_failed");}
            finally{writingFrame=false;}
        }
        JObject ReadOwnProfile()
        {
            string scope=hud.OwnerProfileScope(player);
            var profile=hud.ReadOwnerProfile(player,scope);
            return new JObject{["scope"]=scope,["publicId"]=owner,["loaded"]=profile!=null,["data"]=profile==null?JValue.CreateNull():Redact(profile)};
        }
        JObject ReadProfileEditor()
        {
            var editor=game.GetComponent<S2Hud>();if(editor==null)return null;
            var result=new JObject();
            string[] fields={"profileLoaded","profileConfirm","callsign","biography","appearance","skin","hair"};
            string[] keys={"loaded","confirm","callsign","biography","appearance","skin","hair"};
            for(int i=0;i<fields.Length;i++)
            {
                var field=typeof(S2Hud).GetField(fields[i],System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                var expected=i<2?typeof(bool):i<4?typeof(string):typeof(int);
                if(field==null||field.FieldType!=expected)throw new IOException("PROFILE_EDITOR_SCHEMA_CHANGED");
                var value=field.GetValue(editor);result[keys[i]]=value==null?JValue.CreateNull():JToken.FromObject(value);
            }
            return result; // Только чтение. Поля/Hydrate/ProfileRpc/Save не вызываются и не меняются.
        }
        JObject ReadNavigationCache()
        {
            var value=new JObject();foreach(var key in new[]{"group","map","navigation"})
            {var section=hud.ReadSection(key);if(section!=null)value[key]=Redact(section);}return value;
        }
        JObject Snapshot(bool full=true)
        {
            var result=new JObject{["purpose"]=Purpose,["run_id"]=run,["server_id"]=server,["version"]=S1Game.Version,["protocol"]=S1Game.NetworkProtocol,["sequence"]=sequence,["status"]=status,["failure"]=failure,["complete"]=complete,["ready"]=Ready(),["owner_public_id"]=owner,["unix_seconds"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d,["frame"]=Time.frameCount,["metrics_only"]=!full};
            if((bool?)command?["trace_item_dispatch"]==true){result["qa_item_dispatch_trace"]=itemDispatchTrace.DeepClone();result["qa_item_dispatch_trace_dropped"]=itemDispatchTraceDropped;}
            result["application_focused"]=Application.isFocused;result["graphics_device"]=SystemInfo.graphicsDeviceType.ToString();
            result["warning_capture_enabled"]=automaticWarningCaptureEnabled;
            result["warning_paint_attach_frame"]=warningPaintAttachFrame;result["warning_paint_entries_at_attach"]=warningPaintEntriesAtAttach;
            if(full){result["warning_paint"]=hud?.ReadDiagnosticWarningPaints();result["automatic_warning_frames"]=automaticWarningFrames.DeepClone();
                result["automatic_warning_frame_limit"]=AutomaticWarningFrameLimit;result["automatic_warning_attempts"]=automaticWarningAttempts;
                result["automatic_warning_skipped"]=automaticWarningSkipped;}
            if(player==null){
                // Только локальная QA-диагностика до появления владельца; секреты bootstrap не читаются.
                string connectionStatus=game?.Status??"",disconnectReason=game?.Network?.DisconnectReason??"";
                result["game_connection_status"]=connectionStatus.Length<=256?connectionStatus:connectionStatus.Substring(0,256);
                result["network_disconnect_reason"]=disconnectReason.Length<=256?disconnectReason:disconnectReason.Substring(0,256);
                result["network_listening"]=game?.Network?.IsListening??false;
            }
            result["game_found"]=game!=null;result["network_connected"]=game?.Network?.IsConnectedClient??false;result["player_found"]=player!=null;result["avatar_ready"]=player?.Avatar?.Ready.Value??false;result["body_count"]=player?.BodyHealth?.Count??0;
            if(full){result["comms_route_protocol"]=3;result["response_received_unix_seconds"]=responseReceivedUnix;
                result["server_packet"]=lastPacket.DeepClone();result["response"]=response?.DeepClone();result["capture"]=capture?.DeepClone();
                Vector3 pointer=Input.mousePosition;var pointerInfo=new JObject{["x"]=pointer.x,["y"]=pointer.y,["width"]=Screen.width,["height"]=Screen.height,["focused"]=Application.isFocused,["lock"]=Cursor.lockState.ToString()};
                var events=UnityEngine.EventSystems.EventSystem.current;
                if(events!=null){var hits=new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();events.RaycastAll(new UnityEngine.EventSystems.PointerEventData(events){position=pointer},hits);pointerInfo["hit"]=hits.Count>0?hits[0].gameObject.name:"";pointerInfo["selected"]=events.currentSelectedGameObject==null?"":events.currentSelectedGameObject.name;}
                result["ui_pointer"]=pointerInfo;
            }
            if(S4Qa)
            {
                result["s4_content"]=ContentReadiness();result["vehicle_control"]=game?.Presentation?.ReadDiagnosticVehicleInput();result["vehicle_command"]=vehicleInputEvidence?.DeepClone();
            }
            if(!Ready())return result;
            var avatar=player.Avatar;var diagnostic=avatar.NativeDiagnostics;
            result["owner_network_object_id"]=player.NetworkObjectId;result["avatar_network_object_id"]=avatar.NetworkObjectId;result["detector_active"]=player.DetectorActive.Value;
            if(full){
                result["owner_client_id"]=player.OwnerClientId;
                var bodyHealth=new JArray();for(int i=0;i<player.BodyHealth.Count;i++)bodyHealth.Add(player.BodyHealth[i]);
                var bodyBleeding=new JArray();for(int i=0;i<player.BodyBleeding.Count;i++)bodyBleeding.Add((int)player.BodyBleeding[i]);
                result["medical"]=new JObject{["shock"]=player.Shock.Value,["pain"]=player.Pain.Value,["body_health"]=bodyHealth,["body_bleeding"]=bodyBleeding,["fractures"]=player.Fractures.Value,["stabilized_fractures"]=player.StabilizedFractures.Value};
                result["mutant_projection"]=new JObject{["ready"]=game.MutantProjectionReady,["health"]=game.MutantProjectionReady?(JToken)game.MutantProjectedHealth:JValue.CreateNull(),["position"]=game.MutantProjectionReady?(JToken)new JObject{["x"]=game.MutantProjectedPosition.x,["y"]=game.MutantProjectedPosition.y,["z"]=game.MutantProjectedPosition.z}:JValue.CreateNull()};
                bool FiniteAim(Vector3 v)=>float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z);
                JToken AimVector(Vector3 v)=>FiniteAim(v)?(JToken)new JObject{["x"]=v.x,["y"]=v.y,["z"]=v.z}:JValue.CreateNull();
                JToken AimNumber(float v)=>float.IsFinite(v)?(JToken)v:JValue.CreateNull();
                var capsule=avatar.GetComponent<CharacterController>();var ownCamera=player.GetComponentInChildren<Camera>();
                Vector3 eye=capsule!=null?avatar.ServerEyePosition:new Vector3(float.NaN,float.NaN,float.NaN);float yaw=avatar.Yaw.Value;
                var aimProjection=new JObject{["kind"]="client_derived_own_avatar_pose",["derivation"]="local_capsule_plus_replicated_stance_yaw_lean",["remote_authoritative"]=false,["server_eye_position"]=AimVector(eye),["yaw_degrees"]=AimNumber(yaw),["stance"]=(int)avatar.Stance.Value,["lean"]=AimNumber(avatar.Lean.Value),
                    ["player_position"]=AimVector(player.transform.position),["player_local_scale"]=AimVector(player.transform.localScale),["camera_position"]=ownCamera!=null?AimVector(ownCamera.transform.position):JValue.CreateNull(),["camera_forward"]=ownCamera!=null?AimVector(ownCamera.transform.forward):JValue.CreateNull(),
                    ["capsule_center"]=capsule!=null?AimVector(capsule.center):JValue.CreateNull(),["capsule_height"]=capsule!=null?AimNumber(capsule.height):JValue.CreateNull()};
                var ray=new JObject{["ready"]=false,["geometry_only"]=true,["remote_authoritative"]=false};
                if(FiniteAim(eye)&&float.IsFinite(yaw)&&game.MutantProjectionReady&&FiniteAim(game.MutantProjectedPosition)){
                    Vector3 baseMuzzle=eye-Vector3.up*.205f+(Quaternion.Euler(0,yaw,0)*Vector3.right)*.22f,target=game.MutantProjectedPosition+Vector3.up*.65f,delta=target-baseMuzzle;float reach=delta.magnitude;
                    if(float.IsFinite(reach)&&reach>1.37f){
                        Vector3 direction=delta/reach,from=baseMuzzle+direction*1.37f;float distance=reach-1.37f;
                        bool hit=Physics.Raycast(from,direction,out RaycastHit obstacle,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                        ray["ready"]=true;ray["base_muzzle"]=AimVector(baseMuzzle);ray["from"]=AimVector(from);ray["target"]=AimVector(target);ray["distance"]=AimNumber(distance);ray["clear"]=!hit;
                        ray["hit"]=hit?(JToken)new JObject{["collider_name"]=obstacle.collider.name,["layer"]=obstacle.collider.gameObject.layer,["point"]=AimVector(obstacle.point),["distance"]=AimNumber(obstacle.distance)}:JValue.CreateNull();
                    }
                }
                aimProjection["ray_diagnostic"]=ray;result["owner_aim_projection"]=aimProjection;
            }
            result["life"]=player.Life.Value;result["arrival_selection_allowed"]=player.ArrivalSelectionAllowed.Value;result["s3_control_blocked"]=player.S3ControlBlocked.Value;
            result["actor_message"]=player.Message.Value.ToString(); // Получение NV не означает показ на экране.
            result["money"]=player.Money.Value;result["shots"]=player.Shots.Value;result["level"]=player.Level.Value;result["skills"]=new JObject{["medicine"]=player.MedicineSkill.Value,["repair"]=player.RepairSkill.Value,["crafting"]=player.CraftingSkill.Value};
            result["fatigue"]=player.Fatigue.Value;result["hunger"]=player.Hunger.Value;result["thirst"]=player.Thirst.Value;result["sleeping"]=player.Sleeping.Value;result["stamina"]=player.Stamina.Value;result["blood"]=player.Blood.Value;
            result["last_weapon_operation"]=player.LastWeaponOperation.Value.ToString();result["last_weapon_result"]=(int)player.LastWeaponResult.Value;result["weapon_action"]=player.WeaponAction.Value;result["weapon_template"]=player.WeaponTemplate.Value;result["weapon_bolt"]=(int)player.WeaponBolt.Value;result["weapon_chamber"]=(int)player.WeaponChamber.Value;
            result["last_action_operation"]=player.LastActionOperation.Value.ToString();result["last_action_result"]=(int)player.LastActionResult.Value;result["action_ends"]=player.ActionEnds.Value;
            result["current_position"]=new JObject{["x"]=avatar.Position.Value.x,["y"]=avatar.Position.Value.y,["z"]=avatar.Position.Value.z};
            result["network_input"]=new JObject{["source"]=diagnostic.source,["sent"]=diagnostic.lastSentSequence,["accepted"]=avatar.LastAcceptedInputSequence.Value,["rejected"]=avatar.RejectedInputCount.Value,["server_time"]=game.Network.ServerTime.Time};
            result["client_metrics"]=new JObject{["frame_delta_seconds"]=Time.unscaledDeltaTime,["managed_bytes"]=GC.GetTotalMemory(false),["transport_rtt_ms"]=game.Network.NetworkConfig.NetworkTransport.GetCurrentRtt(Unity.Netcode.NetworkManager.ServerClientId)};
            var workshopScene=game.GetComponent<S3ApprovedRenderProfile>()?.WorkshopScene??default;
            result["workshop_wall_repair_count"]=game.GetComponent<S3ApprovedRenderProfile>()?.WorkshopWallRepairCount??0;
            result["workshop_scene"]=workshopScene.IsValid()?workshopScene.name:"";result["game_root_scene"]=game.gameObject.scene.name;
            result["workshop_lights"]=new JArray((workshopScene.IsValid()&&workshopScene.isLoaded?workshopScene.GetRootGameObjects():Array.Empty<GameObject>()).SelectMany(r=>r.GetComponentsInChildren<Light>(true)).Where(l=>l.type==LightType.Point&&(l.name=="Workshop light"||l.name=="Door daylight bounce")).Take(4).Select(l=>new JObject{["name"]=l.name,["enabled"]=l.enabled,["active"]=l.gameObject.activeInHierarchy,["shadow_bias"]=l.shadowBias,["shadow_normal_bias"]=l.shadowNormalBias,["intensity"]=l.intensity,["shadows"]=(int)l.shadows}));
            if(full&&game.Communication!=null){var observed=game.Communication.ReadDiagnosticText();if(observed!=null)result["communication"]=JObject.FromObject(observed);}
            if(full){result["owner_profile"]=ReadOwnProfile();result["profile_editor"]=ReadProfileEditor();}
            if(!full)return result;
            var meleeView=player.GetComponent<S5MeleePresentation>();
            result["firearm_motion"]=PublicFirearmProjection(player);
            result["s9_projection"]=new JObject{["owner_ready"]=game.MountedWeaponTemplate==S1ItemTemplate.S9&&(game.MountedWeapon?.GetComponent<S5S9OwnerPose>()?.Ready??false),["aiming"]=player.WeaponAiming.Value,["public_held"]=S5PublicEquipmentRules.HeldFirearmTemplate(player.EquipmentFlags.Value)==S1ItemTemplate.S9};
            result["qa_weapon_input"]=new JObject{["manual"]=manualInput,["focused"]=Application.isFocused,["verification_owns_input"]=game.VerificationOwnsGameplayInput,
                ["armed"]=(bool?)typeof(S1Game).GetField("actionsArmed",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)?.GetValue(game)??false,
                ["fire_key"]=(int)S2Controls.Current.Fire,["aim_key"]=(int)S2Controls.Current.Aim,["load_key"]=(int)S2Controls.Current.LoadRound,["reload_key"]=(int)S2Controls.Current.Reload,
                ["focused_manual_fire_down_edges"]=manualFireEdges,["focused_manual_load_down_edges"]=manualLoadEdges,["focused_manual_reload_down_edges"]=manualReloadEdges,["longest_focused_manual_fire_hold_seconds"]=longestManualFireHold};
            result["p9_projection"]=new JObject{["owner_ready"]=game.MountedWeaponTemplate==S1ItemTemplate.P9&&(game.MountedWeapon?.GetComponent<S5P9OwnerPose>()?.Ready??false),["aiming"]=player.WeaponAiming.Value,["public_held"]=S5PublicEquipmentRules.HeldFirearmTemplate(player.EquipmentFlags.Value)==S1ItemTemplate.P9};
            result["knife_projection"]=new JObject{["visible"]=player.GetComponent<S5KnifePresentation>()?.Visible??false,["public_held"]=S5PublicEquipmentRules.HoldsKnife(player.EquipmentFlags.Value)};
            result["melee_motion"]=new JObject{["sequence"]=player.MeleeMotion.Value.Sequence,["started"]=player.MeleeMotion.Value.Started,["style"]=player.MeleeMotion.Value.Style,["owner_rig_ready"]=meleeView!=null&&meleeView.OwnerRigReady,["owner_visible"]=meleeView!=null&&meleeView.OwnerVisible,["cosmetic_attempt_not_damage_receipt"]=true};
            result["inventory_count"]=player.Items.Count;result["inventory_has_more"]=player.Items.Count>512;
            var inventory=new JArray();foreach(var item in player.ItemViews.Take(512))inventory.Add(new JObject{["id"]=item.Id.ToString(),["parent"]=item.Parent.ToString(),["template"]=(int)item.Template,["slot"]=(int)item.Slot,["quantity"]=item.Quantity,["condition"]=item.Condition,["maximum"]=item.Maximum,["charge"]=item.Charge});result["inventory"]=inventory;
            var view=new JObject();foreach(var key in new[]{"self","progress","skills","group","groups","map","traders","lots","questDefinitions","runs","rewards","contacts","contactRequests","documents","nearbyDocuments","navigation","points","bunkers","equipment","containers","warnings","pages","inventory","spawns","groupAvailability","storageAvailability"}){var section=hud.ReadSection(key);if(section!=null)view[key]=Redact(section);}result["owner_view"]=view;
            if(full){
                var names=new[]{"MeshyJacket","MeshyTrousers","MeshyBoots","BaseTorso","BasePants","BaseBoots"};var peers=new JArray();int remaining=24;bool namesOverrun=false;
                var remote=FindObjectsByType<S1Player>(FindObjectsInactive.Include,FindObjectsSortMode.None).Where(p=>p.IsSpawned&&p.IsClient&&!p.IsOwner&&p.NetworkManager==game.Network).OrderBy(p=>p.PublicId.Value.ToString(),StringComparer.Ordinal).ThenBy(p=>p.OwnerClientId).ToArray();
                foreach(var peer in remote.Take(2)){
                    var visual=peer.GetComponent<DevGame.V01.Presentation.RemoteCharacterPresentation>();bool created=visual!=null&&visual.VisualCreated;
                    string RenderPath(Renderer r){string path=r.name+"#"+r.transform.GetSiblingIndex();for(var t=r.transform.parent;t!=null&&t!=peer.transform;t=t.parent)path=t.name+"#"+t.GetSiblingIndex()+"/"+path;return path;}
                    var matches=created?peer.GetComponentsInChildren<Renderer>(true).Where(r=>r!=null&&names.Contains(r.name,StringComparer.Ordinal)&&r.GetComponentInParent<Camera>(true)==null).OrderBy(r=>r.name,StringComparer.Ordinal).ThenBy(RenderPath,StringComparer.Ordinal).ToArray():Array.Empty<Renderer>();
                    var selected=matches.Take(remaining).ToArray();remaining-=selected.Length;var renders=new JArray();
                    foreach(var r in selected){string parentName=r.transform.parent!=null?r.transform.parent.name:"";if(parentName.Length>128||RenderPath(r).Length>128){namesOverrun=true;break;}renders.Add(new JObject{["name"]=r.name,["enabled"]=r.enabled,["active_in_hierarchy"]=r.gameObject.activeInHierarchy,["parent_name"]=parentName,["local_model_derived"]=true});}
                    string error=peer.PublicId.Value.Length==0?"public_id_missing":!created?"visual_missing":matches.Length==0?"named_renderers_missing":selected.Length<matches.Length?"renderer_limit":"";
                    peers.Add(new JObject{["kind"]="client_local_model_readback",["public_id"]=peer.PublicId.Value.ToString(),["owner_client_id"]=peer.OwnerClientId,["equipment_flags"]=peer.EquipmentFlags.Value,["flags_source"]="existing_public_EquipmentFlags_NV",["raw_ack_observed"]=false,
                        ["melee_sequence"]=peer.MeleeMotion.Value.Sequence,["melee_style"]=peer.MeleeMotion.Value.Style,["melee_remote_rig_ready"]=peer.GetComponent<S5MeleePresentation>()?.RemoteRigReady??false,
                        ["held_weapon"]=new JObject{["public_template"]=(int)S5PublicEquipmentRules.HeldFirearmTemplate(peer.EquipmentFlags.Value),["visible"]=peer.GetComponent<S5RemoteHeldWeapon>()?.Visible??false,["shown_template"]=(int)(peer.GetComponent<S5RemoteHeldWeapon>()?.ShownTemplate??default(S1ItemTemplate))},
                        ["firearm_motion"]=PublicFirearmProjection(peer),
                        ["s9"]=new JObject{["public_held"]=S5PublicEquipmentRules.HeldFirearmTemplate(peer.EquipmentFlags.Value)==S1ItemTemplate.S9,["visible"]=peer.GetComponent<S5S9RemotePose>()?.Visible??false},
                        ["p9"]=new JObject{["public_held"]=S5PublicEquipmentRules.HeldFirearmTemplate(peer.EquipmentFlags.Value)==S1ItemTemplate.P9,["visible"]=peer.GetComponent<S5P9RemotePose>()?.Visible??false},
                        ["knife"]=new JObject{["public_held"]=S5PublicEquipmentRules.HoldsKnife(peer.EquipmentFlags.Value),["visible"]=peer.GetComponent<S5KnifePresentation>()?.Visible??false},
                        ["visual_created"]=created,["presentation_mode"]=visual==null?"missing":visual.Mode.ToString(),["avatar_ready"]=peer.Avatar!=null&&peer.Avatar.Ready.Value,["life"]=peer.Life.Value,["physical_body_projection"]=visual!=null&&visual.KeepPhysicalBodyVisible,["holding_unsupported_pose"]=visual!=null&&visual.HoldingUnsupportedPose,["error"]=error,["matching_renderers"]=matches.Length,["renderers_truncated"]=selected.Length<matches.Length,["renderers"]=renders});
                }
                var clothing=new JObject{["kind"]="client_local_clothing_readback",["owner_equipment_flags"]=player.EquipmentFlags.Value,["flags_source"]="existing_public_EquipmentFlags_NV",["raw_ack_observed"]=false,
                    ["remote_player_limit"]=2,["renderer_record_limit"]=24,["remote_players_truncated"]=remote.Length>2,["error"]=remote.Length==0?"remote_players_missing":"",["remote_players"]=peers};
                if(namesOverrun||Encoding.UTF8.GetByteCount(clothing.ToString(Formatting.None))>12288)clothing=new JObject{["kind"]="client_local_clothing_readback",["owner_equipment_flags"]=player.EquipmentFlags.Value,["raw_ack_observed"]=false,["truncated"]=true,["error"]=namesOverrun?"diagnostic_path_limit":"diagnostic_12k_limit",["remote_players"]=new JArray()};
                result["clothing_projection"]=clothing;
            }
            return result;
        }
        static JObject PublicFirearmProjection(S1Player actor)
        {
            var m=actor.FirearmMotion.Value;var remote=actor.GetComponent<S5S9RemotePose>();var geometry=remote?.Model;
            var muzzle=geometry!=null?geometry.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Muzzle"):null;
            return new JObject{["public_template"]=(int)m.Template,["aiming"]=m.Aiming,["bolt_open"]=m.BoltOpen,["pitch_degrees"]=m.Pitch*.01f,["action"]=(int)m.Action,["action_started"]=m.ActionStarted,["action_duration"]=m.ActionDuration,["shot_sequence"]=m.ShotSequence,["shot_started"]=m.ShotStarted,
                ["s9_muzzle"]=muzzle==null?null:new JObject{["x"]=muzzle.position.x,["y"]=muzzle.position.y,["z"]=muzzle.position.z}};
        }
        static string WeaponHash(byte[] value){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(value)).Replace("-","").ToLowerInvariant();}
        static string WeaponPayloadHash(ExpeditionAction action,Vector3 aim)
        {using(var s=new MemoryStream())using(var w=new BinaryWriter(s)){w.Write((int)action);w.Write(aim.x);w.Write(aim.y);w.Write(aim.z);w.Flush();return WeaponHash(s.ToArray());}}
        void ValidateWeaponTraceIdentity(JObject row)
        {
            if(Text(row,"purpose")!=Purpose||Text(row,"run_id")!=run||Text(row,"server_id")!=server||Text(row,"version")!=S1Game.Version||
                (int?)row["protocol"]!=(int)game.Network.NetworkConfig.ProtocolVersion||Text(row,"actor_hash")!=WeaponHash(Encoding.UTF8.GetBytes("s3-qa-actor:"+account))||
                !Guid.TryParseExact(Text(row,"instance"),"N",out var instance)||instance==Guid.Empty)throw new IOException("WEAPON_TRACE_IDENTITY_INVALID");
        }
        JObject WeaponTraceContext()
        {
            string file=Path.Combine(directory,"weapon-trace-context.json");if(!File.Exists(file))return null;
            var row=S3PrivateFiles.Json(file,8192);ValidateWeaponTraceIdentity(row);int count=(int?)row["max_sequence"]??-1;
            if(count<1||count>4096)throw new IOException("WEAPON_TRACE_BUDGET_INVALID");return row;
        }
        void WriteStep(){if(sequence>=0){string kind=Text(command,"kind");bool full=!metricsOnly||kind=="snapshot"||kind=="request"||kind=="item-action"||kind=="weapon-action"||kind=="ui-button"||kind=="capture"||kind=="vehicle-input"||kind=="vehicle-stop"||kind=="stop";S3PrivateFiles.Json(Path.Combine(directory,$"step-{sequence:D4}.json"),Snapshot(full));}}
        void Update()
        {
            if(stopped)return;
            try
            {
                if(!Enabled())throw new IOException("PROBE_AUTHORIZATION_LOST");
                if(Time.realtimeSinceStartupAsDouble>=sessionDeadline)throw new IOException("SESSION_DEADLINE");
                if(game==null)game=FindFirstObjectByType<S1Game>();
                bool manual=!complete&&Text(command,"kind")=="manual";
                if(game!=null)game.VerificationOwnsGameplayInput=!manual;
                if(game!=null&&!selected)selected=game.TrySelectSyntheticWorld();
                player=game?.LocalPlayer;
                if(manual!=manualInput){manualInput=manual;if(manual)player?.Avatar?.ClearDiagnosticInput();}
                // Only whitelisted gameplay buttons while this owned QA window is focused; no text or other-app input.
                bool focusedManual=manual&&Application.isFocused;
                if(focusedManual)
                {
                    var bindings=S2Controls.Current;
                    if(Input.GetKeyDown(bindings.Fire))manualFireEdges++;
                    if(Input.GetKeyDown(bindings.LoadRound))manualLoadEdges++;
                    if(Input.GetKeyDown(bindings.Reload))manualReloadEdges++;
                    if(Input.GetKey(bindings.Fire))
                    {if(manualFireStarted<0)manualFireStarted=Time.realtimeSinceStartupAsDouble;longestManualFireHold=Math.Max(longestManualFireHold,Time.realtimeSinceStartupAsDouble-manualFireStarted);}
                    else manualFireStarted=-1;
                }
                else manualFireStarted=-1;
                if(!manual&&(complete||Text(command,"kind")!="move"))Neutral();
                var next=game?.GetComponent<S3Hud>();if(next!=hud)
                {
                    if(hud!=null){hud.ResponseReceived-=Receive;hud.DiagnosticWarningFirstRepaint-=FirstWarningRepaint;}
                    hud=next;warningPaintAttachFrame=Time.frameCount;warningPaintEntriesAtAttach=-1;
                    if(hud!=null){hud.ResponseReceived+=Receive;if(automaticWarningCaptureEnabled)hud.DiagnosticWarningFirstRepaint+=FirstWarningRepaint;
                        warningPaintEntriesAtAttach=(int?)hud.ReadDiagnosticWarningPaints()["history_count"]??-1;}
                }
                if(!Ready()){if(owner.Length>0)throw new IOException("OWNER_CONNECTION_LOST");if(Time.realtimeSinceStartupAsDouble>bootDeadline)throw new IOException("OWNER_READY_TIMEOUT");}
                else {CheckAdmission();Poll();Act();}
                if(Time.unscaledTime>=nextStatus){nextStatus=Time.unscaledTime+statusInterval;S3PrivateFiles.Json(Path.Combine(directory,"status.json"),Snapshot(!metricsOnly));}
            }
            catch(Exception exception)
            {
                // Внешние exception.Message/JSON/credentials никогда не попадают в log/evidence.
                string reason=exception is IOException&&System.Text.RegularExpressions.Regex.IsMatch(exception.Message,"^[A-Z_]{3,64}$")?exception.Message:"PROBE_INTERNAL_ERROR";
                Fail(reason);try{WriteStep();S3PrivateFiles.Json(Path.Combine(directory,"status.json"),Snapshot());}catch(Exception){}
            }
        }
        void OnDisable(){StopVehicleInput();if(player?.Avatar!=null)player.Avatar.ClearDiagnosticInput();if(game!=null)game.VerificationOwnsGameplayInput=false;}
        void OnDestroy(){StopVehicleInput();if(player?.Avatar!=null)player.Avatar.ClearDiagnosticInput();if(game!=null)game.VerificationOwnsGameplayInput=false;if(hud!=null){hud.ResponseReceived-=Receive;hud.DiagnosticWarningFirstRepaint-=FirstWarningRepaint;}}
    }
}
#endif
