#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
using System;
using System.IO;
using System.Linq;
using DevGame.S1;
using DevGame.Prototype.Core;
using UnityEngine;
using UnityEngine.Scripting;

namespace DevGame.S2.Verification
{
    // Ограниченный QA ввод. Только обычные owner requests; gameplay state не записывает.
    [Preserve]
    public sealed class S2GameplayProbe : MonoBehaviour
    {
        const string Purpose="devgame-s2-isolated-synthetic-v1";
        S1Game game; S1Player player;
        string control, expectedOwner, phase="hold", status="waiting";
        int sequence=-1, step, frames, attempts, replication;
        float pollAt, sampleAt, actionAt, locomotionAt, pulseAt;
        double joined, expiresAt; bool selected, aborted;
        float movement;
        float phaseMinStamina=100;
        Guid selectedWater, selectedFood, selectedTool;
        Command command;
        bool workbenchOpen,captureRequested;
        double pulseSent,closeSent,closeAck;
        string captureFile="";
        DateTime captureUtc;

        [Preserve, RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if(!Enabled()||FindFirstObjectByType<S2GameplayProbe>()!=null)return;
            var obj=new GameObject("S2GameplayProbe");DontDestroyOnLoad(obj);obj.AddComponent<S2GameplayProbe>();
        }
        static bool Enabled()
        {
            var arguments=Environment.GetCommandLineArgs();
            return Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST")=="1"
                &&Environment.GetEnvironmentVariable("DEVGAME_S2_QA_PURPOSE")==Purpose
                &&Environment.GetEnvironmentVariable("DEVGAME_COMMON_URL")=="http://127.0.0.1:5180"
                &&Guid.TryParse(Environment.GetEnvironmentVariable("DEVGAME_S2_QA_SERVER_ID"),out var id)
                &&id!=Guid.Empty&&id.ToString("D")!="75e6925e-44e7-4786-9a25-6cb21ff6f904"
                &&arguments.Contains("--s2-gameplay-probe")&&arguments.Contains("--s1-client")
                &&!arguments.Contains("--s2-synthetic-driver")&&!arguments.Contains("--s1-server");
        }
        string Arg(string name){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,name);return i>=0&&i+1<a.Length?a[i+1]:null;}
        void Awake()
        {
            control=Arg("--s2-probe-control");
            if(!Enabled()||string.IsNullOrEmpty(control)||!Path.IsPathRooted(control)){Destroy(this);return;}
            Application.runInBackground=true;
        }
        void Abort(string reason){aborted=true;status=reason;if(player!=null)player.Avatar.SetDiagnosticInput(Vector2.zero,player.Avatar.Yaw.Value,false);}
        void PositionChanged(Vector3 before,Vector3 after){movement+=Vector3.Distance(before,after);replication++;}
        void Changed(float before,float after){replication++;}
        void StaminaChanged(float before,float after){replication++;phaseMinStamina=Math.Min(phaseMinStamina,after);}
        void ActionChanged(float before,float after){replication++;if(closeSent>0&&before>0&&after==0&&closeAck==0)closeAck=Time.realtimeSinceStartupAsDouble;}
        void ItemsChanged(Unity.Netcode.NetworkListEvent<S2ItemView> change){replication++;}
        [Serializable] sealed class Command {public string phase,expected_owner;public int sequence,stance;public double expires_unix_seconds;public bool walk,sprint,jump,vault;public float lean,vertical,yaw,move_forward,destination_x,destination_z,tolerance;}
        void Poll()
        {
            if(Time.unscaledTime<pollAt)return;pollAt=Time.unscaledTime+.05f;
            try
            {
                var info=new FileInfo(control);
                if(!info.Exists||info.Length<2||info.Length>1024||(info.Attributes&FileAttributes.ReparsePoint)!=0){Abort("control_invalid_abort");return;}
                var incoming=JsonUtility.FromJson<Command>(File.ReadAllText(control));
                if(incoming==null||incoming.expires_unix_seconds<DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d){Abort("control_expired_abort");return;}
                expiresAt=incoming.expires_unix_seconds;
                if(!new[]{"hold","craft","water","food","move","cancel","restart","done","repair-rifle","repair-armor","medkit","close-pulse","navigate","locomotion","capture"}.Contains(incoming.phase)){Abort("phase_invalid_abort");return;}
                if(incoming.stance<0||incoming.stance>2||!float.IsFinite(incoming.lean)||Mathf.Abs(incoming.lean)>1||!float.IsFinite(incoming.vertical)||Mathf.Abs(incoming.vertical)>1||!float.IsFinite(incoming.yaw)||!float.IsFinite(incoming.move_forward)||Mathf.Abs(incoming.move_forward)>1||!float.IsFinite(incoming.destination_x)||!float.IsFinite(incoming.destination_z)){Abort("locomotion_invalid_abort");return;}
                if(incoming.sequence<sequence){Abort("sequence_regressed_abort");return;}
                if(string.IsNullOrEmpty(incoming.expected_owner))return;
                if(expectedOwner!=null&&expectedOwner!=incoming.expected_owner){Abort("owner_changed_abort");return;}
                expectedOwner=incoming.expected_owner;
                command=incoming;
                if(command.sequence!=sequence){phase=command.phase;sequence=command.sequence;step=0;actionAt=Time.unscaledTime+.15f;status="phase_ready";phaseMinStamina=player==null?100:player.Stamina.Value;workbenchOpen=phase=="repair-rifle"||phase=="repair-armor"||phase=="medkit";if(phase=="close-pulse"){pulseSent=closeSent=closeAck=0;} }
            }
            catch(IOException){/* Atomic replacement может совпасть с чтением; прежний ввод zero. */}
            catch(ArgumentException){Abort("control_invalid_abort");}
        }
        bool HoldItem(S1ItemTemplate type,ref Guid uid)
        {
            if(uid==Guid.Empty){var view=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==type);if(!Guid.TryParse(view.Id.ToString(),out uid)||uid==Guid.Empty){Abort("item_missing_abort");return false;}}
            string bound=uid.ToString("D");
            if(!player.ItemViews.Any(i=>i.Id.ToString()==bound)){Abort("bound_item_missing_abort");return false;}
            if(player.Hands.Value.ToString()==uid.ToString("D"))return true;
            player.Request(S2Action.Hands,uid);attempts++;actionAt=Time.unscaledTime+1;status="hands_requested";return false;
        }
        void Act()
        {
            player.Avatar.SetDiagnosticInput(Vector2.zero,player.Avatar.Yaw.Value,false);
            if(aborted)return;
            if(expectedOwner==null)return;
            if(!ProjectionReady()){status="owner_projection_wait";return;}
            if(player.PublicId.Value.ToString()!=expectedOwner){Abort("owner_mismatch_abort");return;}
            if(FindObjectsByType<S1Player>(FindObjectsSortMode.None).Any(p=>p!=player&&p.IsSpawned)){Abort("unexpected_peer_abort");return;}
            if(player.Life.Value!=(int)S2LifeState.Conscious){Abort("life_changed_abort");return;}
            if(player.ArrivalSelectionAllowed.Value)
            {
                if(Time.unscaledTime>=actionAt){player.Request(S2Action.ChooseArrival,target:0);attempts++;actionAt=Time.unscaledTime+1;status="continue_requested";}
                return;
            }
            if(workbenchOpen&&Time.unscaledTime>=pulseAt){player.Request(S2Action.WorkbenchWindow,target:1);attempts++;pulseAt=Time.unscaledTime+.5f;}
            if(phase=="navigate"||phase=="locomotion")
            {
                Vector2 input=new Vector2(0,command.move_forward);float yaw=command.yaw;
                if(phase=="navigate"){var delta=new Vector3(command.destination_x,player.Avatar.Position.Value.y,command.destination_z)-player.Avatar.Position.Value;float tolerance=Mathf.Clamp(command.tolerance,.15f,1);input=delta.magnitude>tolerance?Vector2.up:Vector2.zero;if(input!=Vector2.zero)yaw=Mathf.Repeat(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,360);status=input==Vector2.zero?"navigation_arrived":"ordinary_navigation_input";}
                else status="ordinary_locomotion_input";
                player.Avatar.SetDiagnosticInput(input,yaw,command.sprint);
                if(Time.unscaledTime>=locomotionAt){player.Avatar.SetDiagnosticLocomotion((PrototypeStance)command.stance,command.walk,command.lean,command.vertical,command.jump&&step==0,command.vault&&step==0);locomotionAt=Time.unscaledTime+.05f;if(command.jump||command.vault)step=1;}
                return;
            }
            if(Time.unscaledTime>=locomotionAt){player.Avatar.SetDiagnosticLocomotion(PrototypeStance.Standing,false,0,0,false,false);locomotionAt=Time.unscaledTime+.05f;}
            if(phase=="close-pulse")
            {
                if(step==0){player.Request(S2Action.WorkbenchWindow,target:1);attempts++;pulseSent=Time.realtimeSinceStartupAsDouble;step=1;status="close_test_pulse_sent";}
                else if(step==1&&Time.realtimeSinceStartupAsDouble-pulseSent>=.04){closeSent=Time.realtimeSinceStartupAsDouble;player.Request(S2Action.WorkbenchWindow,target:0);attempts++;step=2;status="close_test_close_sent";}
                return;
            }
            if(phase=="capture")
            {
                if(step==0){FindFirstObjectByType<S2Hud>()?.PresentVerificationTab(1);actionAt=Time.unscaledTime+.4f;step=1;}
                else if(step==1&&Time.unscaledTime>=actionAt){captureUtc=DateTime.UtcNow;game.CaptureVerificationFrame();captureRequested=true;step=2;actionAt=Time.unscaledTime+.5f;}
                else if(step==2&&Time.unscaledTime>=actionAt){try{captureFile=Directory.GetFiles(Application.persistentDataPath,"S1-"+S1Game.Version+"-*.png").Where(p=>File.GetLastWriteTimeUtc(p)>=captureUtc).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()??"";}catch(IOException){}status=captureFile.Length>0?"capture_written":"capture_pending";}
                return;
            }
            if(phase=="move"){player.Avatar.SetDiagnosticInput(Vector2.up,90,false);status="ordinary_move_input";return;}
            if(phase=="restart"){status="restart_stage_ready";return;}
            if(phase=="hold"||phase=="done"){status=phase;return;}
            if(step>0||Time.unscaledTime<actionAt||player.ActionEnds.Value>game.Network.ServerTime.Time)return;
            if(phase=="craft")
            {
                var cloth=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Cloth&&i.Quantity>=2);
                if(!Guid.TryParse(cloth.Id.ToString(),out var id)||id==Guid.Empty){Abort("cloth_missing_abort");return;}
                player.Request(S2Action.CraftBandage,id);attempts++;step++;status="craft_requested";
            }
            else if(phase=="repair-rifle"||phase=="repair-armor")
            {
                if(selectedTool!=Guid.Empty&&!player.ItemViews.Any(i=>i.Id.ToString()==selectedTool.ToString("D")))selectedTool=Guid.Empty;
                if(!HoldItem(S1ItemTemplate.RepairKit,ref selectedTool))return;
                var target=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==(phase=="repair-rifle"?S1ItemTemplate.Rifle:S1ItemTemplate.ArmorVest));
                if(!Guid.TryParse(target.Id.ToString(),out var id)||id==Guid.Empty){Abort("repair_target_missing_abort");return;}
                player.Request(S2Action.ProfessionalRepair,id);attempts++;step++;status="professional_repair_requested";
            }
            else if(phase=="medkit")
            {
                var cloth=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Cloth&&i.Quantity>=2);
                if(!Guid.TryParse(cloth.Id.ToString(),out var id)||id==Guid.Empty){Abort("cloth_missing_abort");return;}
                player.Request(S2Action.CraftMedkit,id);attempts++;step++;status="medkit_recipe_requested";
            }
            else if(phase=="cancel"){player.Request(S2Action.CancelCraft);attempts++;step++;status="cancel_requested";}
            else if(phase=="water"||phase=="food")
            {
                bool held=phase=="water"?HoldItem(S1ItemTemplate.Water,ref selectedWater):HoldItem(S1ItemTemplate.Food,ref selectedFood);
                if(!held)return;
                player.Request(S2Action.Use,phase=="water"?selectedWater:selectedFood);attempts++;step++;status="use_requested";
            }
        }
        void Update()
        {
            if(!Enabled()){Destroy(this);return;}frames++;
            if(game==null)game=FindFirstObjectByType<S1Game>();
            if(!selected&&game!=null)selected=game.TrySelectSyntheticWorld();
            if(player==null)
            {
                player=FindObjectsByType<S1Player>(FindObjectsSortMode.None).FirstOrDefault(p=>p.IsOwner&&p.IsClient&&p.IsSpawned&&!p.IsServer);
                if(player!=null){joined=Time.realtimeSinceStartupAsDouble;player.Avatar.Position.OnValueChanged+=PositionChanged;player.Hunger.OnValueChanged+=Changed;player.Thirst.OnValueChanged+=Changed;player.Stamina.OnValueChanged+=StaminaChanged;player.Items.OnListChanged+=ItemsChanged;player.ActionEnds.OnValueChanged+=ActionChanged;}
            }
            Poll();
            if(expiresAt>0&&expiresAt<DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d)Abort("control_expired_abort");
            if(player!=null&&player.IsSpawned)Act();
            if(Time.unscaledTime<sampleAt)return;sampleAt=Time.unscaledTime+(phase=="close-pulse"?.02f:phase=="locomotion"||phase=="navigate"?.05f:.2f);
            var avatar=player!=null&&player.IsSpawned?player.Avatar:null;
            var diagnostic=avatar?.NativeDiagnostics;
            Debug.Log("S2DRIVER "+JsonUtility.ToJson(new Sample{
                probe_kind="isolated-hunger-craft-use",probe_scenario=Arg("--s2-probe-scenario")??"h0",phase=phase,phase_status=status,sequence=sequence,phase_step=step,
                owner_public_id=player==null?null:player.PublicId.Value.ToString(),connected=avatar!=null,projection_ready=ProjectionReady(),
                life=player==null?-1:player.Life.Value,hunger=player==null?-1:player.Hunger.Value,thirst=player==null?-1:player.Thirst.Value,
                health=Health(),
                body_health=BodyHealth(),stance=avatar==null?-1:(int)avatar.Stance.Value,lean=avatar==null?0:avatar.Lean.Value,
                stamina=player==null?0:player.Stamina.Value,phase_min_stamina=phaseMinStamina,oxygen=player==null?0:player.Oxygen.Value,wetness=player==null?0:player.Wetness.Value,
                repair_skill=player==null?0:player.RepairSkill.Value,crafting_skill=player==null?0:player.CraftingSkill.Value,
                rifle_h=Condition(S1ItemTemplate.Rifle,false),rifle_m=Condition(S1ItemTemplate.Rifle,true),armor_h=Condition(S1ItemTemplate.ArmorVest,false),armor_m=Condition(S1ItemTemplate.ArmorVest,true),
                repair_kits=Count(S1ItemTemplate.RepairKit),metal=Count(S1ItemTemplate.Metal),medkits=Count(S1ItemTemplate.Medkit),
                denial_code=Denial(),pulse_to_close_ms=closeSent>0?(closeSent-pulseSent)*1000:-1,close_ack_ms=closeAck>0?(closeAck-closeSent)*1000:-1,
                capture_requested=captureRequested,capture_path=captureFile,
                blood=player==null?-1:player.Blood.Value,bleeding_total=Bleeding(),
                money=player==null?0:player.Money.Value,weight_grams=player==null?0:player.Weight.Value,
                water_ml=player==null?0:player.ItemViews.Where(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Water).Sum(i=>Mathf.RoundToInt(i.Charge)),
                food=Count(S1ItemTemplate.Food),cloth=Count(S1ItemTemplate.Cloth),bandages=Count(S1ItemTemplate.Bandage),
                action_ends=player==null?0:player.ActionEnds.Value,action_duration=player==null?0:player.ActionDuration.Value,
                server_time=game?.Network==null?0:game.Network.ServerTime.Time,
                avatar_ready=avatar!=null&&avatar.Ready.Value,current_position=avatar==null?Vector3.zero:avatar.Position.Value,
                streaming_ready=avatar!=null&&avatar.StreamingReadyFor(avatar.Position.Value,.5f),
                sent_sequence=diagnostic==null?0:diagnostic.lastSentSequence,accepted_sequence=avatar==null?0:avatar.LastAcceptedInputSequence.Value,
                rejected_inputs=avatar==null?0:avatar.RejectedInputCount.Value,input_source=diagnostic==null?"not-client":diagnostic.source,
                max_frames=frames,replication_changes=replication,movement_metres=movement,action_attempts=attempts,
                elapsed_connected=player==null?0:Time.realtimeSinceStartupAsDouble-joined,
                arrival_selection_allowed=player!=null&&player.ArrivalSelectionAllowed.Value
            }));
        }
        bool ProjectionReady()=>player!=null&&player.IsSpawned&&player.Avatar.Ready.Value&&player.BodyHealth.Count==7&&player.BodyBleeding.Count==7&&player.Items.Count>0&&player.PublicId.Value.Length>0;
        int Count(S1ItemTemplate type)=>player==null?0:player.ItemViews.Where(i=>(S1ItemTemplate)i.Template==type).Sum(i=>i.Quantity);
        float Health(){if(player==null||player.BodyHealth.Count!=7)return -1;float sum=0;for(int i=0;i<7;i++)sum+=player.BodyHealth[i];return sum/5;}
        float[] BodyHealth(){if(player==null)return Array.Empty<float>();var parts=new float[player.BodyHealth.Count];for(int i=0;i<parts.Length;i++)parts[i]=player.BodyHealth[i];return parts;}
        float Condition(S1ItemTemplate type,bool maximum){if(player==null)return -1;var item=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==type);return item.Id.Length==0?-1:maximum?item.Maximum:item.Condition;}
        string Denial(){if(player==null)return "";var message=player.Message.Value.ToString();if(message=="Недостаточный навык профессионального ремонта")return "repair_skill_denied";if(message=="Недостаточный навык изготовления")return "crafting_skill_denied";return "";}
        int Bleeding(){if(player==null)return 0;int sum=0;for(int i=0;i<player.BodyBleeding.Count;i++)sum+=player.BodyBleeding[i];return sum;}
        void OnDestroy(){if(player==null)return;player.Avatar.Position.OnValueChanged-=PositionChanged;player.Hunger.OnValueChanged-=Changed;player.Thirst.OnValueChanged-=Changed;player.Stamina.OnValueChanged-=StaminaChanged;player.Items.OnListChanged-=ItemsChanged;player.ActionEnds.OnValueChanged-=ActionChanged;player.Avatar.ClearDiagnosticInput();}
        [Serializable] sealed class Sample
        {
            public string probe_kind,probe_scenario,phase,phase_status,owner_public_id,input_source,denial_code,capture_path;
            public int sequence,phase_step,life,money,weight_grams,water_ml,food,cloth,metal,repair_kits,medkits,bandages,bleeding_total,max_frames,replication_changes,action_attempts,stance,repair_skill,crafting_skill;
            public bool connected,projection_ready,avatar_ready,streaming_ready,arrival_selection_allowed,capture_requested;
            public float hunger,thirst,health,blood,action_ends,action_duration,movement_metres,lean,stamina,phase_min_stamina,oxygen,wetness,rifle_h,rifle_m,armor_h,armor_m;
            public float[] body_health;
            public double server_time,elapsed_connected,pulse_to_close_ms,close_ack_ms;
            public uint sent_sequence,accepted_sequence,rejected_inputs;
            public Vector3 current_position;
        }
    }
}
#endif
