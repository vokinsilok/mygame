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
        static readonly HashSet<string> S4MenuCommands=new HashSet<string>(StringComparer.Ordinal){"territory-declare","territory-cancel",
            "territory-ally-invite","territory-ally-confirm","territory-ally-withdraw","territory-renounce","territory-claim-items"};
        static bool IsS4MenuCommand(string action)=>action!=null&&S4MenuCommands.Contains(action);

        // Caller — только RunS3Request, уже владеющий той же s3Lane и учитывающий s3Queued.
        // Ни отдельного transport/кошелька, ни второго transaction/receipt format здесь нет.
        async Task RunS4MenuCommand(Session actor,Guid operation,JObject request)
        {
            S3Work work=null;bool commitStarted=false,commitReturned=false,verifiedReceipt=false,replayed=false;
            var ownerScope=S4MenuOwnerScope(actor);
            string disposition="retry",reason="Операция не подтверждена. Повторите с тем же идентификатором";
            try
            {
                string action=(string)request["action"];
                ValidateS4MenuReplayScope(actor,S3Args(request));
                if(request.Properties().Any(p=>p.Name.StartsWith("_",StringComparison.Ordinal)))throw new S4MenuRejected("Недопустимое поле команды");
                string intent=S3Hash(request.ToString(Formatting.None));
                try{RejectS3DocumentOperationReuse(operation,action);}catch(InvalidOperationException){throw new S4MenuRejected("Идентификатор операции уже принадлежит другому действию");}
                var previous=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);
                if(previous!=null)
                {
                    ValidateS4MenuReplayScope(actor,S3Args(request));
                    var receipt=JObject.Parse(Encoding.UTF8.GetString(previous.Result));
                    if(previous.ActorCharacterId!=actor.Character||(string)receipt["kind"]!="S3_INTENT_1"||(string)receipt["intent"]!=intent)
                        throw new S4MenuRejected("Идентификатор операции уже принадлежит другому действию");
                    // До TTL/cache/admission условий. Scope выше запрещает resolution через новый вход/тело/context.
                    verifiedReceipt=true;replayed=true;disposition="committed";reason=(string)receipt["message"]??"Действие сохранено миром";
                }
                else
                {
                    // Эти семь команд затрагивают только actor и общие realm documents. Чужие character GUID не принимаются.
                    work=await LockS3Work(actor.Character,operation,(JObject)request.DeepClone(),new[]{actor.Character});
                    try{await ApplyS3Command(work);}
                    catch(InvalidOperationException error) when(IsS4MenuKnownBusinessRefusal(error))
                    {throw new S4MenuRejected(error is S4MenuRejected?error.Message:S4MenuChanged);}
                    if(!CurrentS3Admission(actor))throw new S4MenuRejected("Сессия завершена до подтверждения");
                    commitStarted=true;
                    await CommitS3Work(work,intent);
                    commitReturned=true;
                    disposition="committed";reason=work.Message;
                }
            }
            catch(S4MenuRejected error)
            {
                if(!commitStarted&&!verifiedReceipt){disposition="rejected";reason=error.Message;}
            }
            catch(S4MenuUnresolved error){reason=error.Message;}
            catch(DBConcurrencyException){reason="Объект изменился. Повторите с тем же идентификатором; мир проверит сохранённый исход";}
            catch(OperationCanceledException){reason="Ответ мира пока не подтверждён. Повторите с тем же идентификатором";}
            catch(Exception error){Debug.LogWarning("S4_MENU_REQUEST_PENDING "+error.GetType().Name);}
            finally
            {
                // После ACK предложение и версии уже доказаны; никакой повторной Apply/позы/транзакции.
                // Нельзя освобождать Busy со старым item state/version после позднего presentation exception.
                if(work?.S4MenuDurableAcknowledged==true&&!commitReturned)
                {
                    bool adopted=false;
                    try{adopted=AdoptS4MenuAcknowledgedState(work);}catch(Exception error){Debug.LogWarning("S4_MENU_ACK_ADOPTION_FAILED "+error.GetType().Name);}
                    if(!adopted)QuarantineS4MenuAcknowledgedState(work);
                }
                // Unlock тоже может затронуть presentation; его ошибка не отменяет durable ACK.
                try{UnlockS3Work(work);}catch(Exception error){Debug.LogWarning("S4_MENU_UNLOCK_FAILED "+error.GetType().Name);}
            }
            if(verifiedReceipt||work?.S4MenuDurableAcknowledged==true)
            {disposition="committed";reason=work?.Message??reason;}
            var reply=S4MenuTerminalReply(actor,operation,disposition,reason,replayed,ownerScope);
            if(disposition=="committed")
            {
                try
                {
                    var projection=ProjectS3(actor,operation);
                    // ProjectS3 может вернуть собственный error: status всё равно committed и не находится внутри territory.
                    projection["territoryCommand"]=reply["territoryCommand"].DeepClone();projection["replayed"]=replayed;
                    projection["message"]=reason;reply=projection;
                }
                catch(Exception){ /* Минимальный typed committed reply уже сформирован. */ }
            }
            try{SendS3(actor,reply);}catch(Exception error){Debug.LogWarning("S4_MENU_REPLY_PENDING "+error.GetType().Name);}
        }

        static bool IsS4MenuKnownBusinessRefusal(InvalidOperationException error)
        {
            if(error is S4MenuRejected)return true;
            if(error.Message=="Персонаж сейчас не может действовать"||error.Message=="Сначала завершите текущее действие"||
                error.Message=="Сначала дождитесь доставки предупреждения аукциона")return true;
            const string prefix="S4_TERRITORY_";
            if(!error.Message.StartsWith(prefix,StringComparison.Ordinal))return false;
            int end=error.Message.IndexOf(": ",StringComparison.Ordinal);if(end<0)return false;
            string code=error.Message.Substring(prefix.Length,end-prefix.Length);
            return new[]{"START_TIME","START_OCCUPIED","OWN_TERRITORY","DUPLICATE_ATTACK","OWNERSHIP_LIMIT","TREASURY_FUNDS",
                "CANCEL_STARTED","STARTED","GROUP","TERRITORY","BATTLE","PERMISSION","ABANDON_BUSY","MAIN_SIDE","ALLIANCE_LOCKED",
                "ALLIANCE_ACTIVE","ALLIANCE_INVITATION","ALLIANCE","REWARD_RIGHT","CLAIM_COMBAT","CLAIM_CHOICE","CLAIM_ITEM","CLAIM_COUNT","CLAIM_CAPACITY"}.Contains(code);
        }

        bool AdoptS4MenuAcknowledgedState(S3Work work)
        {
            var result=work.S4MenuDurableResult;if(result==null)return false;
            // Сначала проверить shape результата, затем только простые RAM assignments без Unity hooks/I/O.
            foreach(var live in work.Sessions)
                if(!work.Characters.ContainsKey(live.Character)||!result.Characters.Any(c=>c.Id==live.Character&&c.Version>0))return false;
            s3Realm=work.Realm;s3WeaponCatalogPending=false;
            foreach(var name in S3DocumentNames)
            {
                var version=result.Entities.FirstOrDefault(v=>v.Id==S3Entity(name));
                if(version!=null)s3Versions[name]=version.Version;
            }
            foreach(var live in work.Sessions)
            {
                var next=work.Characters[live.Character];var saved=result.Characters.First(c=>c.Id==live.Character);
                live.State=next;live.Version=saved.Version;live.SimulationDirty=false;live.NextSnapshot=0;live.DetectorChargedAt=live.CapturedAt;
                live.Detector=next.HandsId!=Guid.Empty&&next.HandsId==next.DetectorId&&next.DetectorChargeSeconds>0;
            }
            s4CommitRevision++;
            if(work.S4AdvancedThrough>=0)
            {
                long through=work.S4AdvancedThrough;s4Observations.RemoveAll(f=>f.ToUptimeMilliseconds<=through);
                if(s4Observations.Count>0&&s4Observations[0].FromUptimeMilliseconds<through)s4Observations[0].FromUptimeMilliseconds=through;
            }
            // Эти семь intent не меняют pose. Штатный Unlock делает visual Project отдельно, под catch.
            return true;
        }
        void QuarantineS4MenuAcknowledgedState(S3Work work)
        {
            // Только нарушение shape trusted store result. Durable данные остаются в store/work.
            // State=null блокирует SavePose/симуляцию до штатного Close и нового Load при входе.
            Debug.LogError("S4_MENU_ACK_RESULT_INVALID_SESSION_RELOAD_REQUIRED");
            foreach(var live in work.Sessions)
            {
                live.State=null;live.Authority?.Revoke();
                if(live.Player!=null)
                {try{Close(live.Player.OwnerClientId,live);}catch(Exception error){Debug.LogWarning("S4_MENU_CLOSE_PENDING "+error.GetType().Name);}}
            }
        }

        JObject S4MenuTerminalReply(Session actor,Guid operation,string disposition,string reason,bool replayed=false,JObject ownerScope=null)
        {
            reason=S3ProjectionText(reason,400);
            return new JObject{["server"]=serverId,["operation"]=operation.ToString("D"),["replayed"]=replayed,
                ["error"]=disposition=="committed"?"":reason,["message"]=disposition=="committed"?reason:"",
                ["territoryCommand"]=new JObject{["schema"]=1,["operation"]=operation.ToString("D"),["state"]=disposition,
                    ["retryable"]=disposition=="retry",["reason"]=reason,["ownerScope"]=(ownerScope??S4MenuOwnerScope(actor)).DeepClone()}};
        }
        JObject S4MenuQueueReply(Session actor,Guid operation,JObject request,string reason)
        {
            return IsS4MenuCommand((string)request?["action"])?S4MenuTerminalReply(actor,operation,"retry",reason):
                new JObject{["operation"]=operation.ToString("D"),["error"]=reason};
        }
        JObject S4MenuTerminalOnly(JObject source)
        {
            // Уже проверенный header нельзя пересчитывать по новому состоянию после ошибки serialization/sanitizer.
            return new JObject{["server"]=serverId,["operation"]=source["operation"]?.DeepClone(),
                ["territoryCommand"]=source["territoryCommand"].DeepClone(),["replayed"]=source["replayed"]?.DeepClone()??new JValue(false)};
        }
    }
}
