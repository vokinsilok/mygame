#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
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
        Guid operation;int sequence=-1,commands;
        bool complete,submitted,selected,stopped,writingFrame,metricsOnly,wakeWasSleeping;
        int commandLimit=256;float statusInterval=.2f;
        double deadline,started,bootDeadline,sessionDeadline;
        float nextPoll,nextStatus,nextRequest;
        string activeWire="";
        static string Env(string name)=>Environment.GetEnvironmentVariable(name)??"";
        static string Arg(string name){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,name);return i>=0&&i+1<a.Length?a[i+1]:"";}
        static string Text(JToken value,string key)=>(string)value?[key]??"";
        static bool Enabled()
        {
            var flags=Environment.GetCommandLineArgs();
            return S3PrivateFiles.Supported && Env("DEVGAME_SYNTHETIC_TEST")=="1" && Env("DEVGAME_S3_QA_PURPOSE")==Purpose
                && Env("DEVGAME_COMMON_URL")=="http://127.0.0.1:5280" && flags.Contains("--s3-gameplay-probe")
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
                    ||Text(config,"run")!=Path.GetFileName(stand)||(bool?)config["ready"]!=true||(int?)config["common_port"]!=5280||(int?)config["world_port"]!=7977)throw new IOException("STAND_IDENTITY_REJECTED");
                bootStage="CONTROL_PATH";control=Path.GetFullPath(Arg("--s3-probe-control"));directory=Path.GetDirectoryName(control);
                if(Path.GetFileName(control)!="control.json"||Path.GetDirectoryName(directory)!=Path.Combine(stand,"private")
                    ||!Path.GetFileName(directory).StartsWith("native-",StringComparison.Ordinal)
                    ||!Guid.TryParseExact(Path.GetFileName(directory).Substring(7),"N",out _))throw new IOException("CONTROL_PATH_REJECTED");
                bootStage="CONTROL_IO";S3PrivateFiles.Directory(directory);S3PrivateFiles.Json(control,24000);
                if(Arg("--s3-probe-command-limit").Length>0)commandLimit=int.Parse(Arg("--s3-probe-command-limit"),System.Globalization.CultureInfo.InvariantCulture);
                if(Arg("--s3-probe-status-interval").Length>0)statusInterval=float.Parse(Arg("--s3-probe-status-interval"),System.Globalization.CultureInfo.InvariantCulture);
                if(commandLimit<1||commandLimit>4096||!float.IsFinite(statusInterval)||statusInterval<.2f||statusInterval>10)throw new IOException("PROBE_LIMIT_INVALID");
                metricsOnly=Environment.GetCommandLineArgs().Contains("--s3-probe-metrics-only");
                sessionDeadline=Time.realtimeSinceStartupAsDouble+8*60*60+10*60;
                bootDeadline=Time.realtimeSinceStartupAsDouble+30;Application.runInBackground=true;
            }
            catch(Exception error){string code=error.Message??"";if(code.Length<3||code.Length>96||code.Any(c=>c!='_'&&(c<'A'||c>'Z')))code=error.GetType().Name;Debug.LogError("S3_PROBE_BOOT_FAILED "+bootStage+" "+code);Destroy(gameObject);}
        }
        string uiBeforeAck="";
        uint beforeShots;
        bool manualInput;
        bool Ready()=>game!=null && !game.IsDedicated && game.Network!=null && game.Network.IsConnectedClient
            && player!=null && player==game.LocalPlayer && player.IsSpawned && player.IsOwner && player.IsClient && !player.IsServer
            && player.Avatar!=null && player.PublicId.Value.Length>0 && player.Items!=null && player.BodyHealth.Count==7 && hud!=null;
        void CheckAdmission()
        {
            var envelope=JObject.Parse(System.Text.Encoding.UTF8.GetString(game.Network.NetworkConfig.ConnectionData));
            if(Text(envelope,"server_id")!=server||Text(envelope,"account_id")!=account||Text(envelope,"profile_version")!="s3.0.0-dev"
                ||game.Network.NetworkConfig.ProtocolVersion!=204)throw new IOException("ADMISSION_IDENTITY_MISMATCH");
            string current=player.PublicId.Value.ToString();if(owner.Length>0&&current!=owner)throw new IOException("OWNER_CHANGED");owner=current;
        }
        void Neutral(){if(player?.Avatar!=null)player.Avatar.SetDiagnosticInput(Vector2.zero,player.transform.eulerAngles.y,false);}
        void Fail(string reason){failure=reason;status=reason;complete=true;stopped=true;Neutral();}
        void Finish(string result){status=result;complete=true;Neutral();WriteStep();}
        void Receive(JObject value)
        {
            if(Text(value,"server")!=server)return;
            if(System.Text.Encoding.UTF8.GetByteCount(value.ToString(Formatting.None))>S3PrivateFiles.PacketLimit){Fail("SERVER_PACKET_TOO_LARGE");return;}
            lastPacket=(JObject)Redact(value);
            if(Text(command,"kind")!="request"||!submitted||complete||operation==Guid.Empty||!Guid.TryParse(Text(value,"operation"),out var actual)||actual!=operation)return;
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
            sequence=next;command=incoming;activeWire=wire;complete=false;submitted=false;response=null;capture=null;operation=Guid.Empty;
            started=Time.realtimeSinceStartupAsDouble;deadline=started+Math.Min(30,expiry-now);status="command_ready";
        }
        bool Capturing=>S2SettingsPanel.IsCapturing||(game?.CommunicationOverlay?.IsCapturing??false);
        void Act()
        {
            if(command==null||complete||stopped)return;
            if(Time.realtimeSinceStartupAsDouble>=deadline){Finish("command_timeout");return;}
            string kind=Text(command,"kind");
            if(kind=="snapshot"){Finish("snapshot_ready");return;}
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
            if(kind=="fire")
            {
                if(!Guid.TryParse(Text(command,"operation"),out operation)||operation==Guid.Empty)throw new IOException("FIRE_OPERATION_REQUIRED");
                if(!submitted)
                {
                    if(Capturing||(game.Presentation?.BlocksInput??false)||(game.GetComponent<S2Hud>()?.Open??false)||player.ArrivalSelectionAllowed.Value||player.S3ControlBlocked.Value||game.S3Blocking)throw new IOException("FIRE_INPUT_BLOCKED");
                    var camera=player.GetComponentInChildren<Camera>();if(camera==null)throw new IOException("FIRE_CAMERA_REQUIRED");
                    beforeShots=player.Shots.Value;submitted=true;
                    player.Request(ExpeditionAction.Fire,camera.transform.forward,operation);status="fire_submitted";
                }
                if(player.Shots.Value>beforeShots+1)throw new IOException("UNEXPECTED_EXTRA_SHOTS");
                if(player.Shots.Value==beforeShots+1)
                {
                    response=new JObject{["operation"]=operation.ToString("D"),["shot_commit_observed"]=true,["shots_delta"]=1,["ack_observed"]=false};Finish("fire_commit_observed");
                }
                return;
            }
            if(kind=="item-action")
            {
                string action=Text(command,"action");
                if(!new[]{"Hands","Equip","Use","Sleep","Wake"}.Contains(action)||!Enum.TryParse(action,out S2Action itemAction)
                    ||!Guid.TryParse(Text(command,"operation"),out operation)||operation==Guid.Empty)throw new IOException("ITEM_ACTION_INVALID");
                Guid item=Guid.Empty;if(action!="Wake"&&action!="Sleep"&&(!Guid.TryParse(Text(command,"item"),out item)||item==Guid.Empty))throw new IOException("ITEM_UID_REQUIRED");
                if(!submitted){wakeWasSleeping=player.Sleeping.Value;submitted=true;nextRequest=Time.unscaledTime+5;player.Request(itemAction,item,operation:operation);status="item_action_submitted";}
                if(action=="Sleep"){
                    if(player.Sleeping.Value){response=new JObject{["ack_observed"]=false,["sleeping_transition_observed"]=!wakeWasSleeping};Finish(wakeWasSleeping?"sleep_already_asleep":"sleep_observed");}else if(Time.unscaledTime>=nextRequest){nextRequest=Time.unscaledTime+5;player.Request(itemAction,item,operation:operation);}return;
                }
                if(action=="Wake")
                {
                    if(!player.Sleeping.Value){response=new JObject{["ack_observed"]=false,["sleeping_transition_observed"]=wakeWasSleeping};Finish(wakeWasSleeping?"wake_observed":"wake_already_awake");}else if(Time.unscaledTime>=nextRequest){nextRequest=Time.unscaledTime+5;player.Request(itemAction,item,operation:operation);}return;
                }
                if(Guid.TryParse(player.LastActionOperation.Value.ToString(),out var receipt)&&receipt==operation&&(player.LastActionResult.Value==1||player.LastActionResult.Value==2))
                {
                    response=new JObject{["operation"]=operation.ToString("D"),["ack_observed"]=true,["result"]=(int)player.LastActionResult.Value};Finish(player.LastActionResult.Value==1?"item_action_confirmed":"item_action_rejected");return;
                }
                if(Time.unscaledTime>=nextRequest){nextRequest=Time.unscaledTime+5;player.Request(itemAction,item,operation:operation);}return;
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
                if(!float.IsFinite(x)||!float.IsFinite(z)||Math.Abs(x)>10000||Math.Abs(z)>10000||!float.IsFinite(tolerance)||tolerance<.15f||tolerance>2)throw new IOException("MOVEMENT_INVALID");
                var delta=new Vector3(x,player.Avatar.Position.Value.y,z)-player.Avatar.Position.Value;
                if(delta.magnitude<=tolerance){Finish("movement_arrived");return;}
                player.Avatar.SetDiagnosticInput(Vector2.up,Mathf.Repeat(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,360),(bool?)command["sprint"]??false);status="network_movement_input";return;
            }
            throw new IOException("COMMAND_KIND_INVALID");
        }
        IEnumerator Capture()
        {
            yield return new WaitForEndOfFrame();
            Texture2D frame=null;
            try
            {
                if(complete||stopped||Time.realtimeSinceStartupAsDouble>=deadline)throw new IOException("CAPTURE_DEADLINE");
                var camera=player.GetComponentsInChildren<Camera>().FirstOrDefault(c=>c.enabled&&c.gameObject.activeInHierarchy);
                if(camera==null||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null||Screen.width<16||Screen.height<16||Screen.width>8192||Screen.height>8192)throw new IOException("ACTUAL_FRAME_UNAVAILABLE");
                frame=new Texture2D(Screen.width,Screen.height,TextureFormat.RGBA32,false);
                frame.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);frame.Apply();
                if(frame.GetRawTextureData<byte>().Length!=(long)Screen.width*Screen.height*4)throw new IOException("RGBA_READBACK_INVALID");
                byte[] png=frame.EncodeToPNG();if(png==null||png.Length<64)throw new IOException("PNG_READBACK_INVALID");
                string file=$"step-{sequence:D4}.png";S3PrivateFiles.Write(Path.Combine(directory,file),png,32*1024*1024);
                using(var sha=SHA256.Create())capture=new JObject{["file"]=file,["sha256"]=BitConverter.ToString(sha.ComputeHash(png)).Replace("-","").ToLowerInvariant(),["width"]=Screen.width,["height"]=Screen.height,["format"]="RGBA32",["frame"]=Time.frameCount,["actual_screen_readback"]=true};
                Finish("capture_written");
            }
            catch(Exception){if(!stopped)Finish("capture_failed");}
            finally {if(frame!=null)Destroy(frame);writingFrame=false;}
        }
        JObject Snapshot(bool full=true)
        {
            var result=new JObject{["purpose"]=Purpose,["run_id"]=run,["server_id"]=server,["version"]=S1Game.Version,["protocol"]=204,["sequence"]=sequence,["status"]=status,["failure"]=failure,["complete"]=complete,["ready"]=Ready(),["owner_public_id"]=owner,["unix_seconds"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d,["frame"]=Time.frameCount,["metrics_only"]=!full};
            result["game_found"]=game!=null;result["network_connected"]=game?.Network?.IsConnectedClient??false;result["player_found"]=player!=null;result["avatar_ready"]=player?.Avatar?.Ready.Value??false;result["body_count"]=player?.BodyHealth?.Count??0;
            if(full){result["server_packet"]=lastPacket.DeepClone();result["response"]=response?.DeepClone();result["capture"]=capture?.DeepClone();
                Vector3 pointer=Input.mousePosition;var pointerInfo=new JObject{["x"]=pointer.x,["y"]=pointer.y,["width"]=Screen.width,["height"]=Screen.height,["focused"]=Application.isFocused,["lock"]=Cursor.lockState.ToString()};
                var events=UnityEngine.EventSystems.EventSystem.current;
                if(events!=null){var hits=new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();events.RaycastAll(new UnityEngine.EventSystems.PointerEventData(events){position=pointer},hits);pointerInfo["hit"]=hits.Count>0?hits[0].gameObject.name:"";pointerInfo["selected"]=events.currentSelectedGameObject==null?"":events.currentSelectedGameObject.name;}
                result["ui_pointer"]=pointerInfo;
            }
            if(!Ready())return result;
            var avatar=player.Avatar;var diagnostic=avatar.NativeDiagnostics;
            result["life"]=player.Life.Value;result["arrival_selection_allowed"]=player.ArrivalSelectionAllowed.Value;result["s3_control_blocked"]=player.S3ControlBlocked.Value;
            result["money"]=player.Money.Value;result["shots"]=player.Shots.Value;result["level"]=player.Level.Value;result["skills"]=new JObject{["medicine"]=player.MedicineSkill.Value,["repair"]=player.RepairSkill.Value,["crafting"]=player.CraftingSkill.Value};
            result["fatigue"]=player.Fatigue.Value;result["hunger"]=player.Hunger.Value;result["thirst"]=player.Thirst.Value;result["sleeping"]=player.Sleeping.Value;result["stamina"]=player.Stamina.Value;result["blood"]=player.Blood.Value;
            result["last_action_operation"]=player.LastActionOperation.Value.ToString();result["last_action_result"]=(int)player.LastActionResult.Value;result["action_ends"]=player.ActionEnds.Value;
            result["current_position"]=new JObject{["x"]=avatar.Position.Value.x,["y"]=avatar.Position.Value.y,["z"]=avatar.Position.Value.z};
            result["network_input"]=new JObject{["source"]=diagnostic.source,["sent"]=diagnostic.lastSentSequence,["accepted"]=avatar.LastAcceptedInputSequence.Value,["rejected"]=avatar.RejectedInputCount.Value,["server_time"]=game.Network.ServerTime.Time};
            result["client_metrics"]=new JObject{["frame_delta_seconds"]=Time.unscaledDeltaTime,["managed_bytes"]=GC.GetTotalMemory(false),["transport_rtt_ms"]=game.Network.NetworkConfig.NetworkTransport.GetCurrentRtt(Unity.Netcode.NetworkManager.ServerClientId)};
            if(!full)return result;
            result["inventory_count"]=player.Items.Count;result["inventory_has_more"]=player.Items.Count>512;
            var inventory=new JArray();foreach(var item in player.ItemViews.Take(512))inventory.Add(new JObject{["id"]=item.Id.ToString(),["parent"]=item.Parent.ToString(),["template"]=(int)item.Template,["slot"]=(int)item.Slot,["quantity"]=item.Quantity,["condition"]=item.Condition,["maximum"]=item.Maximum,["charge"]=item.Charge});result["inventory"]=inventory;
            var view=new JObject();foreach(var key in new[]{"self","progress","skills","group","groups","map","traders","lots","questDefinitions","runs","rewards","contacts","contactRequests","points","bunkers","equipment","containers","warnings","pages","inventory","spawns","groupAvailability","storageAvailability"}){var section=hud.ReadSection(key);if(section!=null)view[key]=Redact(section);}result["owner_view"]=view;
            return result;
        }
        void WriteStep(){if(sequence>=0){string kind=Text(command,"kind");bool full=!metricsOnly||kind=="snapshot"||kind=="request"||kind=="item-action"||kind=="ui-button"||kind=="capture";S3PrivateFiles.Json(Path.Combine(directory,$"step-{sequence:D4}.json"),Snapshot(full));}}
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
                if(!manual&&(complete||Text(command,"kind")!="move"))Neutral();
                var next=game?.GetComponent<S3Hud>();if(next!=hud){if(hud!=null)hud.ResponseReceived-=Receive;hud=next;if(hud!=null)hud.ResponseReceived+=Receive;}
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
        void OnDestroy(){if(player?.Avatar!=null)player.Avatar.ClearDiagnosticInput();if(game!=null)game.VerificationOwnsGameplayInput=false;if(hud!=null)hud.ResponseReceived-=Receive;}
    }
}
#endif
