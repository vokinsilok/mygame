#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DevGame.S1;
using UnityEngine;
using UnityEngine.Scripting;

namespace DevGame.S2.Verification
{
    // QA owner input only: no state writes, server RPC additions, microphone or transport shortcuts.
    [Preserve]
    public sealed class S2BoundaryProbe : MonoBehaviour
    {
        const string Purpose="devgame-s2-isolated-synthetic-v1";
        S1Game game; S1Player player,peer;
        Command command;
        string path,owner,peerId,phase="hold",status="waiting",beforeNotice="";
        int sequence=-1,step,attempts,frames;
        bool selected,aborted,joined,peerJoined,noticeChanged;
        float pollAt,sampleAt,arrivalAt;
        double expiresAt,requestedAt;
        [Serializable] sealed class Command
        {
            public string phase,expected_owner,expected_peer,item_uid;
            public int sequence;
            public double expires_unix_seconds,fire_at_server_time;
        }
        [Serializable] sealed class Sample
        {
            public string probe_kind,owner_public_id,peer_public_id,phase,phase_status,denial_code,inventory_digest;
            public bool connected,projection_ready,peer_ready,sleeping,arrival_selection_allowed;
            public int sequence,phase_step,action_attempts,peer_count,life,bleeding,bandages,water_ml,money,ammo,loaded_ammo,weight_grams,frames;
            public float health,chest_health,blood,fatigue,action_ends,action_duration;
            public double server_time,requested_at_server_time;
        }
        static string Arg(string name){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,name);return i>=0&&i+1<a.Length?a[i+1]:null;}
        static bool Enabled()
        {
            var a=Environment.GetCommandLineArgs();
            return Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST")=="1"
                &&Environment.GetEnvironmentVariable("DEVGAME_S2_QA_PURPOSE")==Purpose
                &&Environment.GetEnvironmentVariable("DEVGAME_S2_QA_TEST_ONLY")=="1"
                &&Environment.GetEnvironmentVariable("DEVGAME_COMMON_URL")=="http://127.0.0.1:5180"
                &&Guid.TryParse(Environment.GetEnvironmentVariable("DEVGAME_S2_QA_SERVER_ID"),out var id)
                &&id!=Guid.Empty&&id.ToString("D")!="75e6925e-44e7-4786-9a25-6cb21ff6f904"
                &&a.Contains("--s2-boundary-probe")&&a.Contains("--s1-client")
                &&!a.Contains("--s1-server")&&!a.Contains("--s2-synthetic-driver");
        }
        [Preserve,RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if(!Enabled()||FindFirstObjectByType<S2BoundaryProbe>()!=null)return;
            var go=new GameObject("S2BoundaryProbe");DontDestroyOnLoad(go);go.AddComponent<S2BoundaryProbe>();
        }
        void Awake()
        {
            path=Arg("--s2-boundary-control");
            if(!Enabled()||string.IsNullOrEmpty(path)||!Path.IsPathRooted(path)){Destroy(this);return;}
            Application.runInBackground=true;
        }
        void Abort(string reason){aborted=true;status=reason;if(player!=null)player.Avatar.SetDiagnosticInput(Vector2.zero,player.Avatar.Yaw.Value,false);}
        bool Ready(S1Player p)=>p!=null&&p.IsSpawned&&p.Avatar.Ready.Value&&p.BodyHealth.Count==7&&p.BodyBleeding.Count==7&&p.Items.Count>0&&p.PublicId.Value.Length>0;
        bool PeerReady(S1Player p)=>p!=null&&p.IsSpawned&&p.Avatar.Ready.Value&&p.PublicId.Value.Length>0&&p.InteractionClient.Value!=ulong.MaxValue;
        void Poll()
        {
            if(Time.unscaledTime<pollAt)return;pollAt=Time.unscaledTime+.05f;
            try
            {
                var info=new FileInfo(path);
                if(!info.Exists||info.Length<2||info.Length>2048||(info.Attributes&FileAttributes.ReparsePoint)!=0){Abort("control_invalid_abort");return;}
                var value=JsonUtility.FromJson<Command>(File.ReadAllText(path));
                if(value==null||value.expires_unix_seconds<DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d
                    ||!double.IsFinite(value.fire_at_server_time)||value.fire_at_server_time<0){Abort("control_expired_abort");return;}
                if(!new[]{"hold","craft-missing","purchase-overweight","gather","sleep","wake-peer","process"}.Contains(value.phase)
                    ||string.IsNullOrEmpty(value.expected_owner)||value.sequence<sequence){Abort("control_invalid_abort");return;}
                if(owner!=null&&(owner!=value.expected_owner||peerId!=(value.expected_peer??""))){Abort("identity_changed_abort");return;}
                owner=value.expected_owner;peerId=value.expected_peer??"";expiresAt=value.expires_unix_seconds;
                if(value.sequence!=sequence){phase=value.phase;sequence=value.sequence;step=0;requestedAt=0;noticeChanged=false;status="phase_ready";}
                command=value;
            }
            catch(IOException){}catch(ArgumentException){Abort("control_invalid_abort");}
        }
        void Act()
        {
            player.Avatar.SetDiagnosticInput(Vector2.zero,player.Avatar.Yaw.Value,false);
            if(aborted||owner==null)return;
            if(!Ready(player)){if(joined)Abort("projection_lost_abort");else status="projection_wait";return;}
            if(player.PublicId.Value.ToString()!=owner){Abort("owner_mismatch_abort");return;}
            joined=true;
            var others=FindObjectsByType<S1Player>(FindObjectsSortMode.None).Where(p=>p!=player&&p.IsSpawned).ToArray();
            if(peerId.Length==0){if(others.Length!=0){Abort("unexpected_peer_abort");return;}}
            else
            {
                if(others.Length>1){Abort("unexpected_peer_abort");return;}
                if(others.Length!=1||!PeerReady(others[0])){if(peerJoined)Abort("peer_projection_lost_abort");else status="peer_wait";return;}
                peer=others[0];if(peer.PublicId.Value.ToString()!=peerId){Abort("peer_mismatch_abort");return;}peerJoined=true;
            }
            if(player.Life.Value!=0||Enumerable.Range(0,7).Any(i=>player.BodyBleeding[i]!=0)){Abort("life_or_bleeding_abort");return;}
            if(player.ArrivalSelectionAllowed.Value){if(Time.unscaledTime>=arrivalAt){player.Request(S2Action.ChooseArrival,target:0);attempts++;arrivalAt=Time.unscaledTime+1;}status="arrival_wait";return;}
            if(phase=="hold"){status="hold";return;}
            if(step>0||game.Network.ServerTime.Time<command.fire_at_server_time)return;
            if(player.ActionEnds.Value>game.Network.ServerTime.Time){Abort("unexpected_active_action_abort");return;}
            beforeNotice=player.Message.Value.ToString();requestedAt=game.Network.ServerTime.Time;
            if(phase=="craft-missing")
            {
                var item=player.ItemViews.FirstOrDefault(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Cloth&&i.Quantity==1);
                if(!Guid.TryParse(item.Id.ToString(),out var uid)){Abort("cloth_missing_abort");return;}
                player.Request(S2Action.CraftBandage,uid);
            }
            else if(phase=="purchase-overweight")player.Request(S2Action.Purchase,target:(ulong)S1ItemTemplate.Saline);
            else if(phase=="gather")player.Request(S2Action.Gather,target:3);
            else if(phase=="sleep")player.Request(S2Action.Sleep);
            else if(phase=="wake-peer")
            {
                if(peer==null||Vector3.Distance(player.Avatar.Position.Value,peer.Avatar.Position.Value)>2.5f){Abort("peer_range_abort");return;}
                player.Request(S2Action.Wake,target:peer.InteractionClient.Value);
            }
            else if(phase=="process")
            {
                if(!Guid.TryParse(command.item_uid,out var uid)||!player.ItemViews.Any(i=>i.Id.ToString()==uid.ToString("D")&&(S1ItemTemplate)i.Template==S1ItemTemplate.Water)){Abort("water_uid_abort");return;}
                player.Request(S2Action.ProcessNutrition,uid);
            }
            step=1;attempts++;status="ordinary_request_sent";
        }
        string Denial()
        {
            if(!noticeChanged)return "";
            string message=player.Message.Value.ToString();
            if(message=="Нужно две единицы ткани")return "insufficient_cloth";
            if(message=="Превышен допустимый вес")return "overweight";
            if(message=="Источник занят")return "source_busy";
            if(message=="Источник исчерпан; восстановление через30 рабочих минут")return "source_empty";
            if(message=="Для сна нужно безопасное место на заставе")return "unsafe_sleep";
            if(message=="Пища или вода обработана")return "processed";
            return "";
        }
        static string InventoryDigest(S1Player p)
        {
            var entries=p.ItemViews.OrderBy(i=>i.Id.ToString(),StringComparer.Ordinal).Select(i=>string.Join("|",i.Id.ToString(),i.Parent.ToString(),i.Template,i.Slot,i.Quantity,i.Condition.ToString("R",CultureInfo.InvariantCulture),i.Maximum.ToString("R",CultureInfo.InvariantCulture),i.Charge.ToString("R",CultureInfo.InvariantCulture)));
            using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",entries))));
        }
        void Update()
        {
            if(!Enabled())return;frames++;Poll();
            if(expiresAt>0&&expiresAt<DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d)Abort("control_expired_abort");
            if(game==null)game=FindFirstObjectByType<S1Game>();if(game==null)return;
            if(!selected)selected=game.TrySelectSyntheticWorld();
            if(player==null)player=game.LocalPlayer;
            if(player!=null&&player.IsSpawned){Act();if(step>0&&player.Message.Value.ToString()!=beforeNotice)noticeChanged=true;}
            if(Time.unscaledTime<sampleAt)return;sampleAt=Time.unscaledTime+.1f;
            bool ready=Ready(player);
            Debug.Log("S2BOUNDARY "+JsonUtility.ToJson(new Sample {
                probe_kind="isolated-boundary-v1",connected=game.Network!=null&&game.Network.IsConnectedClient,
                projection_ready=ready,peer_ready=peerId==""||peerJoined,owner_public_id=ready?player.PublicId.Value.ToString():"",
                peer_public_id=PeerReady(peer)?peer.PublicId.Value.ToString():"",peer_count=FindObjectsByType<S1Player>(FindObjectsSortMode.None).Count(p=>p!=player&&p.IsSpawned),
                phase=phase,phase_status=status,sequence=sequence,phase_step=step,action_attempts=attempts,frames=frames,
                inventory_digest=ready?InventoryDigest(player):"",denial_code=ready?Denial():"",life=ready?player.Life.Value:-1,
                bleeding=ready?Enumerable.Range(0,7).Sum(i=>(int)player.BodyBleeding[i]):-1,
                health=ready?Enumerable.Range(0,7).Sum(i=>player.BodyHealth[i])/5:-1,chest_health=ready?player.BodyHealth[1]:-1,
                blood=ready?player.Blood.Value:-1,fatigue=ready?player.Fatigue.Value:-1,sleeping=ready&&player.Sleeping.Value,
                arrival_selection_allowed=ready&&player.ArrivalSelectionAllowed.Value,money=ready?player.Money.Value:0,
                ammo=ready?player.Ammo.Value:0,loaded_ammo=ready?player.LoadedAmmo.Value:0,weight_grams=ready?player.Weight.Value:0,
                bandages=ready?player.ItemViews.Where(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Bandage).Sum(i=>i.Quantity):0,
                water_ml=ready?player.ItemViews.Where(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.Water).Sum(i=>Mathf.RoundToInt(i.Charge)):0,
                action_ends=ready?player.ActionEnds.Value:0,action_duration=ready?player.ActionDuration.Value:0,
                server_time=game.Network==null?0:game.Network.ServerTime.Time,requested_at_server_time=requestedAt
            }));
        }
        void OnDestroy(){if(player!=null)player.Avatar.ClearDiagnosticInput();}
    }
}
#endif
