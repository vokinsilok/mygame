using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        static readonly HashSet<string> S4ZoneCommands=new HashSet<string>(StringComparer.Ordinal){"zone-detector","zone-bolt","zone-pickup","zone-artifact","zone-equip","zone-medicine","zone-recharge"};
        static bool IsS4ZoneCommand(string action)=>action!=null&&S4ZoneCommands.Contains(action);
        static S4ZoneIntent ParseS4ZoneIntent(Guid request,JObject message)
        {
            var args=S3Args(message);string action=(string)message["action"];
            string[] keys;
            switch(action){case "zone-detector":keys=new[]{"enabled","boltOffhand","offhand"};break;case "zone-bolt":keys=new[]{"aim"};break;
                case "zone-pickup":keys=new[]{"item"};break;case "zone-artifact":keys=new[]{"item","parent","index"};break;
                case "zone-equip":keys=new[]{"item","enabled","protection"};break;case "zone-medicine":keys=new[]{"item","psi"};break;
                case "zone-recharge":keys=new[]{"item"};break;default:throw new InvalidOperationException("S4_ZONE_COMMAND");}
            if(args.Properties().Any(p=>!keys.Contains(p.Name)))throw new InvalidOperationException("S4_ZONE_INTENT_FIELDS");
            bool Flag(string name){var token=args[name];if(token==null)return false;if(token.Type!=JTokenType.Boolean)throw new InvalidOperationException("S4_ZONE_BOOLEAN");return (bool)token;}
            var r=new S4ZoneIntent{RequestId=request};
            switch(action)
            {
                case "zone-detector":r.Kind=S4ZoneIntentKind.Detector;r.Enabled=Flag("enabled");r.BoltOffhand=Flag("boltOffhand");r.OffhandUid=S3Id(args,"offhand",true);break;
                case "zone-bolt":r.Kind=S4ZoneIntentKind.ThrowBolt;var aim=args["aim"] as JArray;
                    if(aim==null||aim.Count!=3||aim.Any(v=>v.Type!=JTokenType.Float&&v.Type!=JTokenType.Integer))throw new InvalidOperationException("S4_ZONE_AIM");
                    r.Aim=new Vector3((float)aim[0],(float)aim[1],(float)aim[2]);break;
                case "zone-pickup":r.Kind=S4ZoneIntentKind.PickupArtifact;r.ItemUid=S3Id(args,"item");break;
                case "zone-artifact":r.Kind=S4ZoneIntentKind.MountArtifact;r.ItemUid=S3Id(args,"item");r.ParentUid=S3Id(args,"parent",true);
                    if(args["index"]?.Type!=JTokenType.Integer)throw new InvalidOperationException("S4_ZONE_SLOT");r.ActiveIndex=(int)args["index"];break;
                case "zone-equip":r.Kind=Flag("protection")?S4ZoneIntentKind.EquipProtection:S4ZoneIntentKind.EquipBelt;r.ItemUid=S3Id(args,"item");r.Enabled=Flag("enabled");break;
                case "zone-medicine":r.Kind=Flag("psi")?S4ZoneIntentKind.UsePsiMedicine:S4ZoneIntentKind.UseRadiationMedicine;r.ItemUid=S3Id(args,"item");break;
                case "zone-recharge":r.Kind=S4ZoneIntentKind.RechargeBattery;r.ItemUid=S3Id(args,"item");break;
            }
            return r;
        }
        async Task RunS4ZoneRequest(Session session,Guid request,JObject message)
        {
            // Capture before the first await: queued intent can never apply to a later body.
            var player=session.Player;var authority=session.Authority;Guid queuedBody=session.State?.BodyId??Guid.Empty;
            ulong client=player==null?ulong.MaxValue:player.OwnerClientId;
            bool ownsBusy=false,replayed=false,accepted=false,gateHeld=false,receiptChecked=false,commitEntered=false,retry=false;
            string error=null;
            try
            {
                await s4WorldGate.WaitAsync(lifetime.Token);gateHeld=true;
                if(!S4WorldEnabled||s4ZoneBridge==null||s4WorldFailed||!IntentSessionActive(session,player,client,authority))return;
                var intent=ParseS4ZoneIntent(request,message);Guid operation=S4ZoneServerBridge.Operation(worldId,session.Character,request);
                string binding=JsonConvert.SerializeObject(new {version=1,kind="s4-zone-intent",actor=session.Character,intent.RequestId,payload=S4ZoneServerBridge.Payload(intent)});
                // Receipt проверяется до mutable hands/life/position/charge/body gates; reconnect не меняет operation ID.
                var prior=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);receiptChecked=true;
                if(!IntentSessionActive(session,player,client,authority))return;
                if(prior!=null)
                {
                    if(prior.ActorCharacterId!=session.Character||Encoding.UTF8.GetString(prior.Result)!=binding)throw new InvalidOperationException("S4_ZONE_REQUEST_REUSED");
                    replayed=true;accepted=true;await ReloadS3EventCommit(prior.Characters.Select(v=>v.Id),prior,operation);return;
                }
                if(queuedBody==Guid.Empty||session.State?.BodyId!=queuedBody)throw new InvalidOperationException("Тело персонажа изменилось; проверьте состояние перед новым действием");
                if(session.Busy||HasQueuedCombat(session)||session.Freezing)throw new InvalidOperationException("Мир занят. Повторите действие");
                if(!s3Realm.Zone.Bodies.ContainsKey(session.State.BodyId))throw new InvalidOperationException("Дождитесь подготовки тела в мире");
                // Не позволять intent перепрыгнуть pending dose/заряд предыдущего accepted world frame.
                if(s3Realm.Zone.Bodies[session.State.BodyId].LastTickMilliseconds!=s3Realm.Zone.RunningMilliseconds)throw new InvalidOperationException("S4_ZONE_BODY_CLOCK_PENDING");
                if(!IntentSessionActive(session,player,client,authority))return;
                var position=player.transform.position;
                var before=s3Realm.Zone;var proposal=s4ZoneBridge.Intent(before,session.Character,intent);long version=session.Version;
                session.Busy=true;ownsBusy=true;s4WorldCaptureOwners.Add(session);
                commitEntered=true;
                var result=await CommitS4ZoneCatalogIntentAsync(session,before,s3Versions["zone"],intent,proposal,
                    ()=>IntentSessionActive(session,player,client,authority)&&session.State.BodyId==proposal.BodyId&&session.Version==version&&(player.transform.position-position).sqrMagnitude<=.0225f);
                accepted=true;replayed=result.Replayed; // Durable ACK precedes fallible live projection.
                AcceptSurvivor(session,result.Characters[session.Character],result.Versions[session.Character],"Действие в Зоне сохранено");
            }
            catch(S3CommittedRecoveryRequired e){accepted=true;replayed=e.Replayed;retry=false;error=e.Message;}
            catch(DBConcurrencyException){retry=true;error="Объект изменился. Повторите действие с тем же идентификатором";await ReloadS4WorldDocuments();}
            catch(InvalidOperationException e){error=e.Message;retry=commitEntered||!receiptChecked||e.Message=="Мир занят. Повторите действие"||e.Message=="Дождитесь подготовки тела в мире"||e.Message=="S4_ZONE_BODY_CLOCK_PENDING";}
            catch(OperationCanceledException){retry=true;}
            catch(Exception e){retry=true;Debug.LogWarning("S4_ZONE_REQUEST_UNCONFIRMED "+e.GetType().Name);error="Операция не подтверждена. Повторите с тем же идентификатором";}
            finally
            {
                if(ownsBusy&&!s3AcknowledgementQuarantined){s4WorldCaptureOwners.Remove(session);session.Busy=false;}
                try
                {
                    if(IntentSessionActive(session,player,client,authority)||accepted&&ReferenceEquals(session.Player,player)&&player!=null&&player.OwnerClientId==client)
                    {
                        string outcome=accepted?"committed":retry?"retry":"rejected";
                        SendS3(session,new JObject{["operation"]=request.ToString("D"),["type"]="zone-command",["accepted"]=accepted,["replayed"]=replayed,
                            ["outcome"]=outcome,["error"]=error==null?JValue.CreateNull():new JValue(error)});
                        if(accepted&&!session.Busy&&!s3AcknowledgementQuarantined)SendS4WorldProjection(session);
                    }
                }
                catch(Exception e) when(accepted){QuarantineS3Acknowledgement(S4ZoneServerBridge.Operation(worldId,session.Character,request),e);}
                finally{if(gateHeld&&!s3AcknowledgementQuarantined)s4WorldGate.Release();s3Queued--;}

            }
        }
    }
}
