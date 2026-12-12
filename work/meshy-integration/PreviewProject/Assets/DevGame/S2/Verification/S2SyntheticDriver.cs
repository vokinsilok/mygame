#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
using System;
using System.Linq;
using System.IO;
using DevGame.S1;
using DevGame.S2.Communication;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.Scripting;
namespace DevGame.S2.Verification
{
    [Preserve]
    public sealed class S2SyntheticDriver : MonoBehaviour
    {
        S1Game game; S1Player player; NetworkTransport observedTransport;
        bool selected, waiting; int frames, replication, actionAttempts, route, phase;
        float nextSample, nextAction, pauseUntil;
        double joined; float travelled;
        Vector3 rescueFireSpot=new Vector3(-8,.03f,-12), rescueSpotNpc;bool rescueTangent;
        string expectedPeer="", rescueStatus="waiting";int rescueStage,rescueStep,rescueBefore;bool rescuePending;float rescueWait;
        int Count(S1ItemTemplate type)=>player==null?0:player.ItemViews.Where(i=>(S1ItemTemplate)i.Template==type).Sum(i=>i.Quantity);
        S1Player RescuePeer()=>FindObjectsByType<S1Player>(FindObjectsSortMode.None).FirstOrDefault(p=>p!=player&&p.IsSpawned&&p.PublicId.Value.ToString()==expectedPeer);
        string scenarioPath, role, scenarioPhase="rendezvous"; int scenarioStep, scenarioShots; float scenarioPoll, scenarioAction;
        string scenarioKind, useStatus="waiting", expectedOwner="";
        bool useAborted, usePairReady, useAidRequested;
        int useAttempts, useAidAttempts;
        double useDue;
        Guid useWater;
        int loadOrdinal=-1,loadWaypoint,loadDetours,loadWaypointDetours;
        bool loadStarted,loadInitialWork=true,loadTransit=true,loadDetouring,loadWorkTimedOut;
        Vector3 loadProgressPosition,loadDetour;
        float loadReadyAt=-1,loadProgressAt,loadDetourUntil,loadNextText;
        readonly Vector3[] loadTransitPoints={new Vector3(-4,0,4),new Vector3(-10.5f,0,13.8f),new Vector3(-6,0,13.8f),new Vector3(8,0,12),new Vector3(8,0,26),new Vector3(16,0,44)};
        string Arg(string key){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,key);return i>=0&&i+1<a.Length?a[i+1]:null;}
        [Preserve, RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if(!Enabled()||FindFirstObjectByType<S2SyntheticDriver>()!=null)return;
            var go=new GameObject("S2SyntheticDriver"); DontDestroyOnLoad(go); go.AddComponent<S2SyntheticDriver>();
        }
        static bool Enabled()=>Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST")=="1"&&Environment.GetCommandLineArgs().Contains("--s2-synthetic-driver")&&Environment.GetCommandLineArgs().Contains("--s1-client")&&!Environment.GetCommandLineArgs().Contains("--s1-server");
        void Awake(){if(!Enabled()){Destroy(this);return;} Application.runInBackground=true;scenarioPath=Arg("--s2-scenario-control");role=Arg("--s2-scenario-role");scenarioKind=Arg("--s2-scenario-kind");if(role=="medic")expectedPeer=Arg("--s2-peer-public-id");if(scenarioPath!=null&&(role!="attacker"&&role!="patient"&&role!="medic")||scenarioKind!=null&&(scenarioKind!="use-interruption"||scenarioPath==null||role=="medic")){Destroy(this);return;}if(scenarioPath==null&&role!="medic"&&scenarioKind==null&&(!int.TryParse(Arg("--s2-load-ordinal"),out loadOrdinal)||loadOrdinal<0||loadOrdinal>9)){Destroy(this);return;}}
        void Update()
        {
            if(!Enabled())return; frames++;
            if(game==null)game=FindFirstObjectByType<S1Game>();
            if(observedTransport==null&&game?.Network?.NetworkConfig?.NetworkTransport!=null){observedTransport=game.Network.NetworkConfig.NetworkTransport;observedTransport.OnTransportEvent+=ObserveTransport;}
            if(!selected&&game!=null)selected=game.TrySelectSyntheticWorld();
            if(player==null)
            {
                player=FindObjectsByType<S1Player>(FindObjectsSortMode.None).FirstOrDefault(p=>p.IsOwner&&p.IsClient&&p.IsSpawned&&!p.IsServer);
                if(player!=null){joined=Time.realtimeSinceStartupAsDouble;player.Avatar.Position.OnValueChanged+=PositionChanged;player.Hunger.OnValueChanged+=ReplicatedFloat;player.Thirst.OnValueChanged+=ReplicatedFloat;player.Stamina.OnValueChanged+=ReplicatedFloat;player.Items.OnListChanged+=ItemsChanged;}
            }
            if(player!=null&&player.IsSpawned)
            {
                if(player.ArrivalSelectionAllowed.Value&&Time.unscaledTime>=nextAction){player.Request(S2Action.ChooseArrival,target:0);nextAction=Time.unscaledTime+1;}
                if(scenarioKind=="use-interruption")UseInterruption();else if(role=="medic")Medic();else if(scenarioPath!=null) Scenario();else LoadRoute();
            }
            if(Time.unscaledTime>=nextSample)
            {
                nextSample=Time.unscaledTime+(scenarioKind=="use-interruption"?.2f:2);
                var avatar=player!=null&&player.IsSpawned?player.Avatar:null;
                var diagnostic=avatar!=null?avatar.NativeDiagnostics:null;
                Debug.Log("S2DRIVER "+JsonUtility.ToJson(new Sample {load_ordinal=loadOrdinal,load_waypoint_index=loadWaypoint,load_waypoint_count=LoadPointCount,load_stage=loadOrdinal<0?"scenario":loadWorkTimedOut?"work-timeout":loadInitialWork?"spawn-work":loadTransit?"transit":"lanes",stuck_detours=loadDetours,use_status=useStatus,use_pair_ready=usePairReady,use_attempts=useAttempts,aid_attempts=useAidAttempts,hunger=player==null?-1:player.Hunger.Value,thirst=player==null?-1:player.Thirst.Value,health=OwnHealth(),bleeding_total=BleedingTotal(),action_ends=player==null?0:player.ActionEnds.Value,action_duration=player==null?0:player.ActionDuration.Value,server_time=game?.Network==null?0:game.Network.ServerTime.Time,weight_grams=player==null?0:player.Weight.Value,water_ml=WaterMl(),selected_water_ml=SelectedWaterMl(),water_in_hands=player!=null&&useWater!=Guid.Empty&&player.Hands.Value.ToString()==useWater.ToString("D"),rifle_in_hands=InHands(S1ItemTemplate.Rifle),rescue_status=rescueStatus,rescue_stage=rescueStage,rescue_step=rescueStep,peer_life=role=="medic"?(RescuePeer()?.Life.Value??-1):-1,mutant_ready=game!=null&&game.MutantProjectionReady,mutant_health=game==null?-1:game.MutantProjectedHealth,money=player==null?0:player.Money.Value,sedatives=Count(S1ItemTemplate.Sedative),medkits=Count(S1ItemTemplate.Medkit),owner_public_id=scenarioPath==null?null:player?.PublicId.Value.ToString(),respawn_denied=player!=null&&player.Message.Value.ToString()=="Возрождение недоступно",scenario_phase=scenarioPhase,scenario_step=scenarioStep,scenario_shots=scenarioShots,chest_health=player!=null&&player.BodyHealth.Count==7?player.BodyHealth[1]:-1,chest_bleeding=player!=null&&player.BodyBleeding.Count==7?player.BodyBleeding[1]:-1,blood=player==null?0:player.Blood.Value,respawn_at=player==null?0:player.RespawnAt.Value,loaded_ammo=player==null?0:player.LoadedAmmo.Value,bandages=player==null?0:player.ItemViews.Where(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Bandage).Sum(i=>i.Quantity),shots=player==null?0:player.Shots.Value,avatar_ready=avatar!=null&&avatar.Ready.Value,sent_sequence=diagnostic==null?0:diagnostic.lastSentSequence,accepted_sequence=avatar==null?0:avatar.LastAcceptedInputSequence.Value,rejected_inputs=avatar==null?0:avatar.RejectedInputCount.Value,current_position=avatar==null?Vector3.zero:avatar.Position.Value,desired=diagnostic==null?Vector2.zero:diagnostic.desired,last_sent_move=diagnostic==null?Vector2.zero:diagnostic.lastSentMove,input_source=diagnostic==null?"not-client":diagnostic.source,streaming_ready=avatar!=null&&avatar.StreamingReadyFor(avatar.Position.Value,.5f),waiting=waiting,route_index=route,life=player==null?-1:player.Life.Value,max_frames=frames,replication_changes=replication,movement_metres=travelled,action_attempts=actionAttempts,connected=player!=null&&player.IsSpawned,elapsed_connected=player==null?0:Time.realtimeSinceStartupAsDouble-joined}));
            }
        }
        int LoadPointCount=>loadTransit?loadTransitPoints.Length+1:4;
        Vector3 LoadLanePoint(int corner)
        {
            float x=-33+7*loadOrdinal;
            switch(corner){case 1:return new Vector3(x,0,70);case 2:return new Vector3(x+2,0,70);case 3:return new Vector3(x+2,0,50);default:return new Vector3(x,0,50);}
        }
        Vector3 LoadTarget=>loadTransit?(loadWaypoint<loadTransitPoints.Length?loadTransitPoints[loadWaypoint]:LoadLanePoint(0)):LoadLanePoint(loadWaypoint);
        void LoadResetProgress()
        {loadProgressPosition=player.Avatar.Position.Value;loadProgressAt=Time.unscaledTime;loadWaypointDetours=0;loadDetouring=false;}
        void LoadWork()
        {waiting=true;pauseUntil=Time.unscaledTime+8;phase=0;nextAction=Time.unscaledTime+.1f;loadNextText=Time.unscaledTime+15;}
        void LoadText()
        {
            // Штатный запрос; стартовая рация не выдаётся, успех радио не предполагается.
            player.Request(S2Action.Radio,target:(ulong)S2RadioCatalog.MinFrequencyKhz);actionAttempts++;
            var comm=FindFirstObjectByType<S2Communication>();if(comm!=null)comm.SendText(S2TextChannel.Local,"Синтетический T2: проверка связи");
        }
        void TryLoadDetour(Vector3 delta)
        {
            if(loadWaypointDetours>=4||Time.unscaledTime-loadProgressAt<1.5f)return;
            Vector3 position=player.Avatar.Position.Value,direction=delta.normalized;
            var blocker=FindObjectsByType<S1Player>(FindObjectsSortMode.None).Where(p=>p!=player&&p.IsSpawned)
                .FirstOrDefault(p=>{var offset=p.Avatar.Position.Value-position;offset.y=0;return offset.magnitude<1.5f&&Vector3.Dot(offset,direction)>.05f;});
            if(blocker!=null&&player.OwnerClientId<blocker.OwnerClientId)return;
            loadDetour=position+Vector3.Cross(Vector3.up,direction)+direction*.25f;
            loadDetourUntil=Time.unscaledTime+1.5f;loadDetouring=true;loadDetours++;loadWaypointDetours++;
        }
        void LoadRoute()
        {
            var avatar=player.Avatar;
            if(!avatar.Ready.Value||player.ArrivalSelectionAllowed.Value||player.Life.Value!=0||player.Items.Count==0)
            {avatar.SetDiagnosticInput(Vector2.zero,avatar.Yaw.Value,false);return;}
            if(loadWorkTimedOut){avatar.SetDiagnosticInput(Vector2.zero,avatar.Yaw.Value,false);return;}
            if(!loadStarted)
            {
                avatar.SetDiagnosticInput(Vector2.zero,avatar.Yaw.Value,false);
                if(loadReadyAt<0)loadReadyAt=Time.unscaledTime;
                if(Time.unscaledTime<loadReadyAt+.5f+loadOrdinal*.3f)return;
                loadStarted=true;LoadResetProgress();LoadWork();return;
            }
            if(waiting)
            {
                avatar.SetDiagnosticInput(Vector2.zero,avatar.Yaw.Value,false);
                bool active=player.ActionEnds.Value>game.Network.ServerTime.Time;
                if(Time.unscaledTime>=pauseUntil+6&&active)
                {loadWorkTimedOut=true;Debug.LogError("S2_LOAD_WORK_FAILED");return;}
                if(Time.unscaledTime<pauseUntil||active)
                {
                    if(phase<3&&Time.unscaledTime>=nextAction&&player.ActionEnds.Value<=game.Network.ServerTime.Time)
                    {
                        if(phase==2&&Time.unscaledTime<pauseUntil-1)nextAction=pauseUntil-1;
                        else{Act();nextAction=Time.unscaledTime+.25f;}
                    }
                    return;
                }
                if(phase==2)Act();
                waiting=false;
                if(loadInitialWork){loadInitialWork=false;loadWaypoint=0;}else loadWaypoint=(loadWaypoint+1)%4;
                LoadResetProgress();
            }
            Vector3 position=avatar.Position.Value,delta=LoadTarget-position;delta.y=0;
            bool stopPoint=!loadTransit||loadWaypoint==loadTransitPoints.Length;
            if(delta.magnitude<(stopPoint?.18f:.6f))
            {
                if(stopPoint){if(loadTransit){loadTransit=false;loadWaypoint=0;}route=loadWaypoint;avatar.SetDiagnosticInput(Vector2.zero,avatar.Yaw.Value,false);LoadWork();return;}
                loadWaypoint++;LoadResetProgress();delta=LoadTarget-position;delta.y=0;
                stopPoint=loadWaypoint==loadTransitPoints.Length;
            }
            route=loadWaypoint;
            if(loadTransit&&Time.unscaledTime>=loadNextText){LoadText();loadNextText=Time.unscaledTime+15;}
            var progress=position-loadProgressPosition;progress.y=0;
            if(progress.magnitude>.2f){loadProgressPosition=position;loadProgressAt=Time.unscaledTime;}
            if(loadDetouring)
            {var detour=loadDetour-position;detour.y=0;if(detour.magnitude<.2f||Time.unscaledTime>=loadDetourUntil){loadDetouring=false;loadProgressAt=Time.unscaledTime;}else delta=detour;}
            else TryLoadDetour(delta);
            float amount=stopPoint||loadDetouring?Mathf.Clamp01(delta.magnitude/1.4f):1;
            avatar.SetDiagnosticInput(Vector2.up*amount,Mathf.Repeat(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,360),false);
        }
        [Serializable] sealed class PhaseCommand {public string phase,attacker,patient;public double use_due;}
        void Scenario()
        {
            if(Time.unscaledTime>=scenarioPoll){scenarioPoll=Time.unscaledTime+.5f;try{var file=new FileInfo(scenarioPath);if(file.Exists&&file.Length<=512){var command=JsonUtility.FromJson<PhaseCommand>(File.ReadAllText(scenarioPath));if(command!=null&&new[]{"rendezvous","wound","aid","kill","dead","early_respawn","wait_respawn","respawn","done"}.Contains(command.phase)){expectedPeer=role=="attacker"?command.patient:command.attacker;if(command.phase!=scenarioPhase){scenarioPhase=command.phase;scenarioStep=0;scenarioAction=Time.unscaledTime+1;}}}}catch(IOException){}catch(ArgumentException){} }
            var other=FindObjectsByType<S1Player>(FindObjectsSortMode.None).Where(p=>p!=player&&p.IsSpawned&&p.IsClient).ToArray();
            // Abort combat in a nonisolated world: never select an unrelated third player.
            if(other.Length!=1){player.Avatar.SetDiagnosticInput(Vector2.zero,0,false);return;}
            if(string.IsNullOrEmpty(expectedPeer)||expectedPeer==player.PublicId.Value.ToString()||other[0].PublicId.Value.ToString()!=expectedPeer){player.Avatar.SetDiagnosticInput(Vector2.zero,0,false);return;}
            var peer=other[0];var target=new Vector3(-8,.03f,role=="patient"?-19:-12);
            if(scenarioPhase=="aid"&&role=="attacker")target=peer.Avatar.Position.Value+Vector3.forward*2;
            bool move=scenarioPhase=="rendezvous"||scenarioPhase=="aid"&&role=="attacker"||scenarioPhase=="kill"&&role=="attacker";
            var delta=target-player.Avatar.Position.Value;delta.y=0;
            var look=peer.Avatar.Position.Value-player.Avatar.Position.Value;look.y=0;
            float yaw=Mathf.Repeat(Mathf.Atan2(move&&delta.magnitude>.35f?delta.x:look.x,move&&delta.magnitude>.35f?delta.z:look.z)*Mathf.Rad2Deg,360);
            player.Avatar.SetDiagnosticInput(move&&delta.magnitude>.35f?Vector2.up:Vector2.zero,yaw,false);
            if(Time.unscaledTime<scenarioAction||player.ActionEnds.Value>game.Network.ServerTime.Time)return;
            if(role=="patient"){
                if((scenarioPhase=="early_respawn"||scenarioPhase=="respawn")&&scenarioStep==0){player.Request(S2Action.Respawn,target:1);scenarioStep++;actionAttempts++;}
                return;
            }
            if(scenarioPhase=="wound"||scenarioPhase=="kill"){
                if(scenarioPhase=="kill"&&delta.magnitude>.5f)return;
                var rifle=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Rifle);
                if(!Guid.TryParse(rifle.Id.ToString(),out var uid))return;
                if(player.Hands.Value.ToString()!=rifle.Id.ToString()){player.Request(S2Action.Hands,uid);actionAttempts++;scenarioAction=Time.unscaledTime+2;return;}
                if(scenarioPhase=="wound"&&scenarioStep>0||scenarioPhase=="kill"&&scenarioStep>=8||peer.Life.Value==(int)S2LifeState.Dead)return;
                // Chest centre matches authoritative HitPart; aim includes the ordinary muzzle offset.
                var aim=(peer.Avatar.Position.Value+Vector3.up*1.27f-player.Avatar.ServerEyePosition+Vector3.up*.205f-Quaternion.Euler(0,yaw,0)*Vector3.right*.22f).normalized;
                player.Request(ExpeditionAction.Fire,aim);scenarioShots++;scenarioStep++;actionAttempts++;scenarioAction=Time.unscaledTime+4;
            }
            if(scenarioPhase=="aid"&&Vector3.Distance(player.Avatar.Position.Value,peer.Avatar.Position.Value)<2.4f&&delta.magnitude<.5f){
                var bandage=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Bandage);
                if(!Guid.TryParse(bandage.Id.ToString(),out var uid))return;
                if(player.Hands.Value.ToString()!=bandage.Id.ToString()){player.Request(S2Action.Hands,uid);actionAttempts++;scenarioAction=Time.unscaledTime+2;return;}
                if(scenarioStep==0){player.Request(S2Action.Aid,uid,peer.InteractionClient.Value,S2BodyPart.Chest);scenarioStep++;actionAttempts++;scenarioAction=Time.unscaledTime+8;}
            }
        }
        int WaterMl()=>player==null?0:player.ItemViews.Where(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Water).Sum(i=>Mathf.RoundToInt(i.Charge));
        int SelectedWaterMl()=>player==null||useWater==Guid.Empty?0:player.ItemViews.Where(i=>i.Id.ToString()==useWater.ToString("D")&&(S1ItemTemplate)i.Template==S1ItemTemplate.Water).Sum(i=>Mathf.RoundToInt(i.Charge));
        bool InHands(S1ItemTemplate type)=>player!=null&&player.ItemViews.Any(i=>(S1ItemTemplate)i.Template==type&&i.Id.ToString()==player.Hands.Value.ToString());
        int BleedingTotal(){if(player==null||player.BodyBleeding.Count!=7)return -1;int total=0;for(int i=0;i<7;i++)total+=player.BodyBleeding[i];return total;}
        float OwnHealth(){if(player==null||player.BodyHealth.Count!=7)return -1;float total=0;for(int i=0;i<7;i++)total+=player.BodyHealth[i];return total/5;}
        void AbortUse(string status){useAborted=true;useStatus=status;player.Avatar.SetDiagnosticInput(Vector2.zero,player.Avatar.Yaw.Value,false);}
        bool HoldForUse(S1ItemTemplate type)
        {
            var item=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==type);
            if(!Guid.TryParse(item.Id.ToString(),out var uid)){AbortUse("use_item_unavailable_abort");return false;}
            if(InHands(type))return true;
            player.Request(S2Action.Hands,uid);actionAttempts++;scenarioAction=Time.unscaledTime+1;return false;
        }
        void UseInterruption()
        {
            usePairReady=false;
            player.Avatar.SetDiagnosticInput(Vector2.zero,player.Avatar.Yaw.Value,false);
            if(Time.unscaledTime>=scenarioPoll){
                scenarioPoll=Time.unscaledTime+.1f;
                try{
                    var file=new FileInfo(scenarioPath);
                    if(file.Exists&&file.Length<=512){
                        var command=JsonUtility.FromJson<PhaseCommand>(File.ReadAllText(scenarioPath));
                        if(command!=null&&new[]{"rendezvous","use_prepare","use_start","use_fire","use_observe","use_aid","use_retry","done"}.Contains(command.phase)){
                            string owner=role=="attacker"?command.attacker:command.patient, peer=role=="attacker"?command.patient:command.attacker;
                            if(!string.IsNullOrEmpty(expectedOwner)&&owner!=expectedOwner||!string.IsNullOrEmpty(expectedPeer)&&peer!=expectedPeer){AbortUse("use_identity_changed_abort");return;}
                            expectedOwner=owner;expectedPeer=peer;useDue=command.use_due;
                            if(command.phase!=scenarioPhase){scenarioPhase=command.phase;scenarioStep=0;scenarioAction=Time.unscaledTime+.1f;}
                        }
                    }
                }catch(IOException){}catch(ArgumentException){}
            }
            if(scenarioPhase=="done"){if(!useAborted)useStatus="done";return;}
            if(useAborted)return;
            var other=FindObjectsByType<S1Player>(FindObjectsSortMode.None).Where(p=>p!=player&&p.IsSpawned&&p.IsClient).ToArray();
            if(string.IsNullOrEmpty(expectedOwner)||string.IsNullOrEmpty(expectedPeer)){useStatus="use_identity_wait";return;}
            if(other.Length!=1||expectedOwner!=player.PublicId.Value.ToString()||expectedPeer==expectedOwner||other[0].PublicId.Value.ToString()!=expectedPeer){AbortUse("use_identity_or_isolation_abort");return;}
            var peerPlayer=other[0];
            if(!game.MutantProjectionReady){useStatus="use_npc_projection_wait";return;}
            if(game.MutantProjectedHealth>0){AbortUse("use_npc_alive_abort");return;}
            if(player.Life.Value!=0||peerPlayer.Life.Value!=0){AbortUse("use_life_precondition_abort");return;}
            usePairReady=true;
            var target=new Vector3(-8,.03f,role=="patient"?-19:-12);
            if(scenarioPhase=="use_aid"&&role=="attacker")target=peerPlayer.Avatar.Position.Value+Vector3.forward*2;
            var delta=target-player.Avatar.Position.Value;delta.y=0;
            bool move=scenarioPhase=="rendezvous"||scenarioPhase=="use_aid"&&role=="attacker";
            var look=peerPlayer.Avatar.Position.Value-player.Avatar.Position.Value;look.y=0;
            var direction=move&&delta.magnitude>.35f?delta:look;
            float yaw=Mathf.Repeat(Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg,360);
            player.Avatar.SetDiagnosticInput(move&&delta.magnitude>.35f?Vector2.up:Vector2.zero,yaw,false);
            if(scenarioPhase=="rendezvous"){useStatus="use_rendezvous";return;}
            if(Time.unscaledTime<scenarioAction||player.ActionEnds.Value>game.Network.ServerTime.Time)return;
            if(scenarioPhase=="use_prepare"){
                if(player.BodyHealth.Count!=7||player.BodyHealth[1]<90||player.Blood.Value<4500||BleedingTotal()!=0){AbortUse("use_health_precondition_abort");return;}
                if(role=="attacker"){
                    if(player.LoadedAmmo.Value<1||Count(S1ItemTemplate.Bandage)<1){AbortUse("use_supply_precondition_abort");return;}
                    if(HoldForUse(S1ItemTemplate.Rifle))useStatus="use_prepared";else if(!useAborted)useStatus="use_hands_wait";return;
                }
                if(useWater==Guid.Empty){var water=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Water&&i.Charge>=250);if(!Guid.TryParse(water.Id.ToString(),out useWater)){AbortUse("use_water_unavailable_abort");return;}}
                if(SelectedWaterMl()<250){AbortUse("use_water_unavailable_abort");return;}
                if(player.Hands.Value.ToString()!=useWater.ToString("D")){player.Request(S2Action.Hands,useWater);actionAttempts++;scenarioAction=Time.unscaledTime+1;useStatus="use_hands_wait";return;}
                useStatus="use_prepared";return;
            }
            if(role=="patient"){
                int expectedAttempts=scenarioPhase=="use_start"?0:scenarioPhase=="use_retry"?1:-1;
                if(expectedAttempts<0||useAttempts!=expectedAttempts)return;
                if(SelectedWaterMl()<250||player.Hands.Value.ToString()!=useWater.ToString("D")){AbortUse("use_same_water_unavailable_abort");return;}
                if(BleedingTotal()!=0){AbortUse("use_patient_bleeding_abort");return;}
                player.Request(S2Action.Use,useWater);useAttempts++;scenarioStep++;actionAttempts++;useStatus="use_requested";return;
            }
            if(scenarioPhase=="use_fire"&&scenarioShots==0){
                if(double.IsNaN(useDue)||double.IsInfinity(useDue)||useDue-game.Network.ServerTime.Time<2.5){AbortUse("use_fire_window_expired_abort");return;}
                var peerSpot=peerPlayer.Avatar.Position.Value;var ownSpot=player.Avatar.Position.Value;
                if(Mathf.Abs(ownSpot.x+8)>.6f||Mathf.Abs(ownSpot.z+12)>.6f||Mathf.Abs(peerSpot.x+8)>.6f||Mathf.Abs(peerSpot.z+19)>.6f||S2WorldLayout.TraderDistance(ownSpot)<=12||S2WorldLayout.TraderDistance(peerSpot)<=12){AbortUse("use_fire_position_abort");return;}
                if(!InHands(S1ItemTemplate.Rifle)||player.LoadedAmmo.Value<1){AbortUse("use_fire_supply_abort");return;}
                if(Mathf.Abs(Mathf.DeltaAngle(player.Avatar.Yaw.Value,yaw))>3)return;
                var aim=(peerSpot+Vector3.up*1.27f-player.Avatar.ServerEyePosition+Vector3.up*.205f-Quaternion.Euler(0,yaw,0)*Vector3.right*.22f).normalized;
                player.Request(ExpeditionAction.Fire,aim);scenarioShots++;scenarioStep++;actionAttempts++;useStatus="use_single_shot_requested";return;
            }
            if(scenarioPhase=="use_aid"&&!useAidRequested&&delta.magnitude<.35f&&Vector3.Distance(player.Avatar.Position.Value,peerPlayer.Avatar.Position.Value)<2.4f){
                if(!HoldForUse(S1ItemTemplate.Bandage))return;
                var bandage=player.ItemViews.First(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Bandage);
                if(!Guid.TryParse(bandage.Id.ToString(),out var uid)){AbortUse("use_bandage_unavailable_abort");return;}
                player.Request(S2Action.Aid,uid,peerPlayer.InteractionClient.Value,S2BodyPart.Chest);useAidRequested=true;useAidAttempts++;scenarioStep++;actionAttempts++;useStatus="use_aid_requested";
            }
        }
        void Medic()
        {
            var peers=FindObjectsByType<S1Player>(FindObjectsSortMode.None).Where(p=>p!=player&&p.IsSpawned&&p.IsClient).ToArray();
            player.Avatar.SetDiagnosticInput(Vector2.zero,player.Avatar.Yaw.Value,false);
            if(peers.Length!=1||string.IsNullOrEmpty(expectedPeer)||peers[0].PublicId.Value.ToString()!=expectedPeer){rescueStatus="identity_or_isolation_wait";return;}
            var peer=peers[0];
            if(player.Life.Value!=0||peer.Life.Value==2){rescueStatus="life_precondition_failed";return;}
            if(!game.MutantProjectionReady){rescueStatus="npc_projection_wait";return;}
            if(rescueStage>0&&game.MutantProjectedHealth>0){rescueStatus="npc_alive_abort";return;}
            if(rescueStage==0){
                rescueStatus="npc";
                if(game.MutantProjectedHealth<=0){rescueStage=1;return;}
                if(rescueTangent&&Vector3.Distance(rescueSpotNpc,game.MutantProjectedPosition)>.5f){if(!ChooseRescueAngle(peer)){rescueStatus="safe_angle_unavailable";return;}}
                if(Vector3.Distance(player.Avatar.Position.Value,rescueFireSpot)>.35f){rescueStatus="moving_safe_angle";Walk(rescueFireSpot);return;}
                if(Time.unscaledTime<scenarioAction||player.ActionEnds.Value>game.Network.ServerTime.Time)return;
                if(!Hold(S1ItemTemplate.Rifle))return;
                var point=game.MutantProjectedPosition+Vector3.up*.65f;
                var delta=point-player.Avatar.ServerEyePosition;float yaw=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
                player.Avatar.SetDiagnosticInput(Vector2.zero,Mathf.Repeat(yaw,360),false);
                var origin=player.Avatar.ServerEyePosition-Vector3.up*.205f+Quaternion.Euler(0,yaw,0)*Vector3.right*.22f;
                var aim=(point-origin).normalized;var patient=peer.Avatar.Position.Value;
                // Conservative capsule corridor, including space beyond NPC; never shoot along the patient.
                var flat=point-origin;flat.y=0;var near=patient-origin;near.y=0;float along=Vector3.Dot(near,flat.normalized);
                if(along>0&&(near-flat.normalized*along).magnitude<1.5f){rescueStatus=ChooseRescueAngle(peer)?"moving_safe_angle":"safe_angle_unavailable";return;}
                if(Mathf.Abs(Mathf.DeltaAngle(player.Avatar.Yaw.Value,yaw))>3){rescueStatus="npc_aim_settling";return;}
                if(scenarioShots>=8||player.LoadedAmmo.Value<=0){rescueStatus="npc_shot_budget_exhausted";return;}
                player.Request(ExpeditionAction.Fire,aim);scenarioShots++;actionAttempts++;scenarioAction=Time.unscaledTime+1;return;
            }
            if(rescueStage==1){
                rescueStatus="shop";var trader=new Vector3(0,.05f,6.7f);if(Vector3.Distance(player.Avatar.Position.Value,trader)>1.5f){Walk(trader);return;}
                if(Time.unscaledTime<scenarioAction||player.ActionEnds.Value>game.Network.ServerTime.Time)return;
                var purchases=new[]{S1ItemTemplate.Bandage,S1ItemTemplate.Sedative,S1ItemTemplate.Sedative,S1ItemTemplate.Sedative,S1ItemTemplate.Medkit,S1ItemTemplate.Medkit};
                if(rescueStep>=purchases.Length){rescueStage=2;rescueStep=0;return;}
                var type=purchases[rescueStep];
                if(rescuePending){if(Count(type)!=rescueBefore+1){rescueStatus="purchase_unconfirmed";return;}rescuePending=false;rescueStep++;return;}
                rescueBefore=Count(type);player.Request(S2Action.Purchase,target:(ulong)type);rescuePending=true;actionAttempts++;scenarioAction=Time.unscaledTime+2;return;
            }
            if(rescueStage==2){
                rescueStatus="treatment";var spot=peer.Avatar.Position.Value+Vector3.right*2;
                if(Vector3.Distance(player.Avatar.Position.Value,spot)>.35f){Walk(spot);return;}
                if(Vector3.Distance(player.Avatar.Position.Value,peer.Avatar.Position.Value)>2.4f)return;
                if(Time.unscaledTime<scenarioAction||player.ActionEnds.Value>game.Network.ServerTime.Time)return;
                if(rescueStep>=6){rescueStage=3;return;}
                var type=rescueStep==0?S1ItemTemplate.Bandage:rescueStep<=3?S1ItemTemplate.Sedative:S1ItemTemplate.Medkit;
                if(rescuePending){if(Count(type)!=rescueBefore-1){rescueStatus="treatment_unconfirmed";return;}rescuePending=false;rescueStep++;return;}
                if(!Hold(type))return;
                var item=player.ItemViews.First(i=>(S1ItemTemplate)i.Template==type);if(!Guid.TryParse(item.Id.ToString(),out var uid))return;
                rescueBefore=Count(type);player.Request(rescueStep==4?S2Action.Revive:S2Action.Aid,uid,peer.InteractionClient.Value,S2BodyPart.LeftLeg);rescuePending=true;actionAttempts++;scenarioAction=Time.unscaledTime+(rescueStep==4?17:7);return;
            }
            rescueStatus=peer.Life.Value==0?"rescued":"revive_unconfirmed";
        }
        bool ChooseRescueAngle(S1Player peer)
        {
            var npc=game.MutantProjectedPosition;var radial=peer.Avatar.Position.Value-npc;radial.y=0;
            if(radial.sqrMagnitude<.01f)return false;
            var tangent=Vector3.Cross(Vector3.up,radial.normalized)*8;float best=1.5f;bool found=false;Vector3 chosen=default;
            foreach(var candidate in new[]{npc+tangent,npc-tangent}){
                var spot=new Vector3(candidate.x,player.Avatar.Position.Value.y,candidate.z);
                if(S2WorldLayout.TraderDistance(spot)<=12)continue;
                var eye=spot+(player.Avatar.ServerEyePosition-player.Avatar.Position.Value);
                var point=npc+Vector3.up*.65f;var look=point-eye;float yaw=Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg;
                var origin=eye-Vector3.up*.205f+Quaternion.Euler(0,yaw,0)*Vector3.right*.22f;
                var flat=point-origin;flat.y=0;var near=peer.Avatar.Position.Value-origin;near.y=0;
                float along=Vector3.Dot(near,flat.normalized);float clearance=along<=0?near.magnitude:(near-flat.normalized*along).magnitude;
                if(clearance>=best){best=clearance;chosen=spot;found=true;}
            }
            if(!found)return false;rescueFireSpot=chosen;rescueSpotNpc=npc;rescueTangent=true;return true;
        }
        void Walk(Vector3 target){var d=target-player.Avatar.Position.Value;d.y=0;player.Avatar.SetDiagnosticInput(Vector2.up,Mathf.Repeat(Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg,360),false);}
        bool Hold(S1ItemTemplate type){var item=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==type);if(!Guid.TryParse(item.Id.ToString(),out var uid)){rescueStatus="item_unavailable";return false;}if(player.Hands.Value.ToString()==item.Id.ToString())return true;player.Request(S2Action.Hands,uid);actionAttempts++;scenarioAction=Time.unscaledTime+2;return false;}
        void ObserveTransport(NetworkEvent kind,ulong client,ArraySegment<byte> payload,float time){if(kind==NetworkEvent.Disconnect){Debug.Log("S2_TLS_PROBE_DISCONNECT_CODE="+(int)observedTransport.DisconnectEvent);if(observedTransport.DisconnectEvent==NetworkTransport.DisconnectEvents.AuthenticationFailure)Debug.Log("S2_TLS_PROBE_DISCONNECT=AuthenticationFailure;CODE=6");}}
        void Act()
        {
            bool sent=false;
            switch(phase++)
            {
                case 0:
                    var preferred=player.Thirst.Value<player.Hunger.Value?S1ItemTemplate.Water:S1ItemTemplate.Food;
                    var food=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==preferred);
                    if(food.Id.Length==0)food=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Water||(S1ItemTemplate)i.Template==S1ItemTemplate.Food);
                    if(Guid.TryParse(food.Id.ToString(),out var item)){player.Request(S2Action.Hands,item);sent=true;}break;
                case 1:
                    if(Guid.TryParse(player.Hands.Value.ToString(),out var hand)&&hand!=Guid.Empty&&player.ItemViews.Any(i=>i.Id.ToString()==hand.ToString("D")&&((S1ItemTemplate)i.Template==S1ItemTemplate.Water||(S1ItemTemplate)i.Template==S1ItemTemplate.Food))){player.Request(S2Action.Use,hand);sent=true;}break;
                case 2:LoadText();return;
                default:return;
            }
            if(sent)actionAttempts++;
        }
        void PositionChanged(Vector3 oldValue,Vector3 newValue){replication++;travelled+=Vector3.Distance(oldValue,newValue);}
        void ReplicatedFloat(float oldValue,float newValue){replication++;}
        void ItemsChanged(Unity.Netcode.NetworkListEvent<S2ItemView> change){replication++;}
        void OnDestroy(){if(observedTransport!=null)observedTransport.OnTransportEvent-=ObserveTransport;if(player==null)return;player.Avatar.Position.OnValueChanged-=PositionChanged;player.Hunger.OnValueChanged-=ReplicatedFloat;player.Thirst.OnValueChanged-=ReplicatedFloat;player.Stamina.OnValueChanged-=ReplicatedFloat;player.Items.OnListChanged-=ItemsChanged;player.Avatar.ClearDiagnosticInput();}
        [Serializable] sealed class Sample {public string load_stage;public int load_ordinal,load_waypoint_index,load_waypoint_count,stuck_detours;public string use_status;public bool use_pair_ready,water_in_hands,rifle_in_hands;public int use_attempts,aid_attempts,bleeding_total,weight_grams,water_ml,selected_water_ml;public float hunger,thirst,health,action_ends,action_duration;public double server_time;public string rescue_status;public int rescue_stage,rescue_step,peer_life,money,sedatives,medkits;public bool mutant_ready;public float mutant_health;public string owner_public_id;public bool respawn_denied;public string scenario_phase;public int scenario_step,scenario_shots,chest_bleeding,loaded_ammo,bandages;public uint shots;public float chest_health,blood;public long respawn_at;public uint sent_sequence,accepted_sequence,rejected_inputs;public Vector3 current_position;public Vector2 desired,last_sent_move;public string input_source;public bool avatar_ready,streaming_ready,waiting;public int route_index,life;public int max_frames,replication_changes,action_attempts;public float movement_metres;public bool connected;public double elapsed_connected;}
    }
}
#endif
