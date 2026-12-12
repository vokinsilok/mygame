using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DevGame.World.Server;
using Newtonsoft.Json.Linq;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        async Task<JObject> RequireNlrRestriction(WorldEntityRecord record,Guid character)
        {
            if(record==null||record.Tombstone||record.Kind!="world-ban"||record.FormatVersion!=1||!record.ExpiresAt.HasValue)
                throw new InvalidOperationException("Активное ограничение NLR не найдено");
            JObject receipt;
            try{receipt=JObject.Parse(new UTF8Encoding(false,true).GetString(record.Payload));}
            catch(Exception e)when(e is DecoderFallbackException||e is Newtonsoft.Json.JsonException)
            {throw new InvalidOperationException("Запись ограничения требует отдельной проверки",e);}
            if(!Guid.TryParse((string)receipt["operation_id"],out var operation)||operation==Guid.Empty||
                !Guid.TryParse((string)receipt["body_id"],out var body)||body==Guid.Empty)
                throw new InvalidOperationException("Запись ограничения не подтверждена санкцией NLR");
            var prior=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);
            if(prior==null)throw new InvalidOperationException("Исходная санкция не найдена в этом мире");
            Guid ban=S1InventoryCatalog.DeterministicId(character,"s2-nlr-ban"),corpse=S1InventoryCatalog.DeterministicId(operation,"corpse");
            RequireNlrSanctionReceipt(prior,character,character,body,operation,corpse,ban);
            if(record.EntityId!=ban||!prior.Result.SequenceEqual(record.Payload)||!prior.Entities.Any(e=>e.Id==ban&&e.Version==record.Version)||
                record.ExpiresAt.Value.ToUnixTimeSeconds()!=(long)receipt["ban_until_unix"])
                throw new InvalidOperationException("Ограничение изменилось после исходной санкции");
            return receipt;
        }
        Guid NlrRestrictionRecipient(S3Work work,JObject args)
        {
            if(!S3Administration.Has(work.Realm.Administration,worldId,work.Actor,S3WorldPermission.Moderation))
                throw new InvalidOperationException("Нет локального права модерации");
            S3EditorText(args,"recipient",1,64);
            if(!Guid.TryParse((string)work.Request["_recipient"],out var character)||!work.Characters.ContainsKey(character))
                throw new InvalidOperationException("Игрок не найден в этом мире");
            return character;
        }
        async Task ProjectNlrRestriction(S3Work work,JObject args)
        {
            if(args.Properties().Count()!=1||args.Property("recipient")==null)throw new InvalidOperationException("Укажите публичный ID игрока");
            Guid character=NlrRestrictionRecipient(work,args),key=S1InventoryCatalog.DeterministicId(character,"s2-nlr-ban");
            var record=await store.ReadEntityAsync(worldId,key,lifetime.Token);
            var page=new JObject{["recipient"]=S3EditorText(args,"recipient",1,64),["revision"]=work.Realm.Administration.Revision,["active"]=false};
            if(record!=null&&!record.Tombstone&&record.ExpiresAt.HasValue&&record.ExpiresAt.Value.ToUnixTimeSeconds()>work.Now)
            {
                var receipt=await RequireNlrRestriction(record,character);page["active"]=true;page["version"]=record.Version;
                page["operation"]=receipt["operation_id"];page["until"]=receipt["ban_until_unix"];page["death"]=receipt["death_unix"];
            }
            work.Detail["nlrRestriction"]=page;work.Message="Ограничение проверено в текущем мире";
        }
        async Task CorrectNlrRestriction(S3Work work,JObject args)
        {
            string reason=RequireS3DataEditor(work,args,S3WorldPermission.Moderation,new[]{"recipient","version","banOperation","revision","reason"});
            Guid character=NlrRestrictionRecipient(work,args),key=S1InventoryCatalog.DeterministicId(character,"s2-nlr-ban");
            if(args["version"].Type!=JTokenType.Integer||(long)args["version"]<1)throw new InvalidOperationException("Проверьте текущую версию ограничения");
            Guid operation=S3Id(args,"banOperation");var record=await store.ReadEntityAsync(worldId,key,lifetime.Token);
            var receipt=await RequireNlrRestriction(record,character);
            if(record.Version!=(long)args["version"]||(string)receipt["operation_id"]!=operation.ToString("D")||record.ExpiresAt.Value.ToUnixTimeSeconds()<=work.Now)
                throw new InvalidOperationException("Ограничение изменилось. Проверьте его и подтвердите заново");
            var before=new JObject{["recipient"]=S3EditorText(args,"recipient",1,64),["sanction"]=operation.ToString("D"),["version"]=record.Version,["until"]=receipt["ban_until_unix"]};
            var after=new JObject{["recipient"]=before["recipient"],["sanction"]=before["sanction"],["version"]=checked(record.Version+1),["active"]=false};
            work.AdditionalEntities.Add(new EntityWrite(key,"world-ban",record.Version,record.FormatVersion,record.Payload,true,record.ExpiresAt));
            RecordS3DataEdit(work,"Коррекция ограничения NLR",reason,before,after,character);
            work.Detail["nlrRestriction"]=new JObject{["recipient"]=before["recipient"],["revision"]=work.Realm.Administration.Revision,["active"]=false};
            work.Message="Ограничение NLR снято; основание записано в аудит";
        }
    }
}
