#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !UNITY_SERVER
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DevGame.S1;
using DevGame.S2.Communication;
using UnityEngine;
using UnityEngine.Scripting;

namespace DevGame.S2.Verification
{
    // Нативный клиент с обычным launcher IPC, admission и коммуникацией. Ни микрофона, ни server hooks.
    public sealed class S2CommsProbe : MonoBehaviour
    {
        S1Game game;
        string controlPath, command = "", marker = "";
        bool selected, hold;
        float nextPoll, nextSample;
        int sent, stored, refused;
        S2Communication bound;
        [Serializable] sealed class Control { public string command, marker, recipient_public_id; }
        [Serializable] sealed class Sample
        {
            public bool connected, ready, hold_ack;
            public string owner_public_id, inventory_digest;
            public int send_attempts, stored_notices, refused_notices, matching_private, life, bleeding, money, ammo, item_count, weight_grams;
            public uint accepted_sequence;
            public S2Communication.VerificationCounters counters;
        }
        static bool Enabled => Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST") == "1" &&
            Environment.GetCommandLineArgs().Contains("--s2-comms-probe") && Environment.GetCommandLineArgs().Contains("--s1-client") &&
            !Environment.GetCommandLineArgs().Contains("--s1-server");
        static string Arg(string name) { var values=Environment.GetCommandLineArgs();int i=Array.IndexOf(values,name);return i>=0&&i+1<values.Length?values[i+1]:null; }
        [Preserve, RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Enabled || FindFirstObjectByType<S2CommsProbe>() != null) return;
            var go=new GameObject("S2CommsProbe");DontDestroyOnLoad(go);go.AddComponent<S2CommsProbe>();
        }
        void Awake()
        {
            controlPath=Arg("--s2-comms-control");
            if (!Enabled || string.IsNullOrEmpty(controlPath)) { Destroy(this);return; }
            hold=Environment.GetCommandLineArgs().Contains("--s2-comms-allow-ack-hold");
            Application.runInBackground=true;
        }
        void Notice(string value)
        {
            if (value=="PM сохранено для доставки.") stored=Math.Min(1000000,stored+1);
            else if (value=="PM не сохранено: адресат недоступен или лимит заполнен." || value=="Офлайн-PM сейчас недоступно.") refused=Math.Min(1000000,refused+1);
        }
        static bool ValidMarker(string value) => value!=null && value.Length==37 && value.StartsWith("S2QA-",StringComparison.Ordinal) && value.Skip(5).All(c=>c>='0'&&c<='9'||c>='a'&&c<='f');
        void Update()
        {
            if (!Enabled) return;
            if (game==null) game=FindFirstObjectByType<S1Game>();
            if (game==null) return;
            if (!selected) selected=game.TrySelectSyntheticWorld();
            var module=game.Communication;
            if (module!=null && module!=bound) { if(bound!=null)bound.Notice-=Notice;bound=module;bound.Notice+=Notice; }
            var player=game.LocalPlayer;
            // Только неподвижный обычный input; никаких игровых предметных операций.
            if (player!=null && player.IsSpawned) player.Avatar.SetDiagnosticInput(Vector2.zero,0,false);
            if (Time.unscaledTime>=nextPoll) {
                nextPoll=Time.unscaledTime+.1f;
                try {
                    var file=new FileInfo(controlPath);
                    if (file.Exists && file.Length<=4096) {
                        var value=JsonUtility.FromJson<Control>(File.ReadAllText(controlPath));
                        if (value!=null && ValidMarker(value.marker)) {
                            marker=value.marker;
                            if (value.command=="hold_ack") hold=true;
                            else if(value.command=="release_ack" || value.command=="observe") hold=false;
                            else if(value.command=="send_private" && command!="send_private" && player!=null && player.IsSpawned && module!=null &&
                                value.recipient_public_id!=null && value.recipient_public_id.Length<=96 && value.recipient_public_id!=player.PublicId.Value.ToString()) {
                                if(module.SendText(S2TextChannel.Private,marker,value.recipient_public_id)){sent++;command="send_private";}
                            }
                            if(value.command!="send_private")command=value.command;
                        }
                    }
                } catch(IOException){} catch(ArgumentException){}
            }
            if(module!=null)module.VerificationSetAckHold(hold);
            if(Time.unscaledTime<nextSample)return;
            nextSample=Time.unscaledTime+.2f;
            bool ready=player!=null&&player.IsSpawned&&player.IsOwner&&player.IsClient&&player.Avatar.Ready.Value&&player.Items.Count>0&&player.BodyHealth.Count==7&&player.BodyBleeding.Count==7&&player.PublicId.Value.Length>0;
            Debug.Log("S2COMMS "+JsonUtility.ToJson(new Sample {
                connected=game.Network!=null&&game.Network.IsConnectedClient,ready=ready,hold_ack=hold,
                owner_public_id=ready?player.PublicId.Value.ToString():"",inventory_digest=ready?InventoryDigest(player):"",
                send_attempts=sent,stored_notices=stored,refused_notices=refused,
                matching_private=module==null?0:module.History.Count(x=>x.Channel==S2TextChannel.Private&&x.Text==marker),
                life=ready?player.Life.Value:-1,bleeding=ready?Enumerable.Range(0,player.BodyBleeding.Count).Sum(i=>(int)player.BodyBleeding[i]):0,
                money=ready?player.Money.Value:0,ammo=ready?player.Ammo.Value:0,item_count=ready?player.Items.Count:0,
                weight_grams=ready?player.Weight.Value:0,accepted_sequence=ready?player.Avatar.LastAcceptedInputSequence.Value:0,
                counters=module==null?null:module.Verification
            }));
        }
        static string InventoryDigest(S1Player player)
        {
            var entries=player.ItemViews.OrderBy(x=>x.Id.ToString(),StringComparer.Ordinal).Select(x=>string.Join("|",x.Id.ToString(),x.Parent.ToString(),x.Template,x.Slot,x.Quantity,x.Condition.ToString("R",CultureInfo.InvariantCulture),x.Maximum.ToString("R",CultureInfo.InvariantCulture),x.Charge.ToString("R",CultureInfo.InvariantCulture)));
            using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",entries))));
        }
        void OnDestroy(){if(bound!=null)bound.Notice-=Notice;}
    }
}
#endif
