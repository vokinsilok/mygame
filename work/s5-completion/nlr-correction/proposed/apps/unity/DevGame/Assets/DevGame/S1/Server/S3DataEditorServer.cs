using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        static readonly string[] S3CatalogEditFields={"revision","reason","catalogId","sellEnabled","buyEnabled","dynamicPricing","sellMinimum","sellMaximum","buyMinimum","buyMaximum","physicalMinimum","target","physicalMaximum","priceMinimumStock","priceMaximumStock"};
        static readonly string[] S3QuestEditFields={"revision","reason","questId","minimumLevel","rewardMoney","rewardXp","objectiveId","objectiveRequired"};

        void ApplyS3CatalogEdit(S3Work work,JObject args)
        {
            string reason=RequireS3DataEditor(work,args,S3WorldPermission.Economy,S3CatalogEditFields);
            string id=S3EditorText(args,"catalogId",1,64);var original=work.Realm.Economy.Catalog.SingleOrDefault(candidate=>candidate.Id==id)??throw new InvalidOperationException("Позиция установленного каталога не найдена");
            var copy=JsonConvert.DeserializeObject<S3EconomyState>(JsonConvert.SerializeObject(work.Realm.Economy));
            var row=copy.Catalog.Single(value=>value.Id==id);var before=S3CatalogEditorRow(original);
            row.SellToPlayer=S3EditorBool(args,"sellEnabled");row.BuyFromPlayer=S3EditorBool(args,"buyEnabled");row.DynamicPricing=S3EditorNullableBool(args,"dynamicPricing");
            row.SellMinimum=S3EditorDecimal(args,"sellMinimum",0,int.MaxValue);row.SellMaximum=S3EditorDecimal(args,"sellMaximum",0,int.MaxValue);
            row.BuyMinimum=S3EditorDecimal(args,"buyMinimum",0,int.MaxValue);row.BuyMaximum=S3EditorDecimal(args,"buyMaximum",0,int.MaxValue);
            row.PhysicalMinimum=S3EditorInt(args,"physicalMinimum",0,1000000);row.Target=S3EditorInt(args,"target",1,1000000);row.PhysicalMaximum=S3EditorInt(args,"physicalMaximum",1,1000000);
            row.PriceMinimumStock=S3EditorInt(args,"priceMinimumStock",0,1000000);row.PriceMaximumStock=S3EditorInt(args,"priceMaximumStock",1,1000000);
            var after=S3CatalogEditorRow(row);if(JToken.DeepEquals(before,after))throw new InvalidOperationException("Параметры позиции не изменились");
            if(copy.Traders.SelectMany(trader=>trader.Stocks).Any(stock=>stock.CatalogId==id&&stock.Quantity>row.PhysicalMaximum))throw new InvalidOperationException("Верхний запас ниже уже существующего количества. Сначала уменьшите избыток обычной торговлей или обслуживанием");
            row.Revision=checked(row.Revision+1);
            // Меняется разрешённый порог, а не количество. Новый достигнутый предел
            // закрывает оба направления до обычного обслуживания; запасы не восполняются.
            foreach(var stock in copy.Traders.SelectMany(trader=>trader.Stocks).Where(stock=>stock.CatalogId==id&&stock.ClosedUntilUnixSeconds==0&&(stock.Quantity<=row.PhysicalMinimum||stock.Quantity>=row.PhysicalMaximum)))
            {stock.ClosedUntilUnixSeconds=checked(work.Now+copy.Settings.BoundaryPauseSeconds);stock.Revision=checked(stock.Revision+1);}
            try{copy.Validate();}
            catch(InvalidDataException error){throw new InvalidOperationException("Параметры каталога несовместимы: проверьте границы запаса, интервалы цен и возможность отдельной выдачи предмета",error);}
            work.Realm.Economy=copy;RecordS3DataEdit(work,"Каталог NPC: "+S3ItemName(row.Template),reason,before,S3CatalogEditorRow(row));
            work.Message="Позиция каталога изменена. Существующие количества сохранены; старые котировки требуют нового подтверждения";
        }
        void ApplyS3QuestEdit(S3Work work,JObject args)
        {
            string reason=RequireS3DataEditor(work,args,S3WorldPermission.Content,S3QuestEditFields);
            string id=S3EditorText(args,"questId",1,128),objectiveId=S3EditorText(args,"objectiveId",1,128);
            var original=S3ProgressRules.PreparedDefinitions(work.Realm.Progress).SingleOrDefault(candidate=>candidate.Id==id)??throw new InvalidOperationException("Подготовленное задание не найдено");
            var definition=original.Copy();definition.MinimumLevel=S3EditorInt(args,"minimumLevel",1,50);definition.Reward.Money=S3EditorInt(args,"rewardMoney",0,int.MaxValue);definition.Reward.GeneralXp=S3EditorInt(args,"rewardXp",0,S3ProgressRules.MaximumGeneralXp);
            var objective=definition.Objectives.SingleOrDefault(value=>value.Id==objectiveId)??throw new InvalidOperationException("Выбранная цель не принадлежит этому заданию");objective.Required=S3EditorInt(args,"objectiveRequired",1,1000000);
            var before=S3QuestEditorRow(original);var after=S3QuestEditorRow(definition);if(JToken.DeepEquals(before,after))throw new InvalidOperationException("Параметры задания не изменились");
            var copy=work.Realm.Progress.Copy();S3ProgressRules.ApplyPreparedDefinition(copy,definition);work.Realm.Progress=copy;
            RecordS3DataEdit(work,"Подготовленное задание: "+definition.Title,reason,before,after);
            work.Message="Подготовленное задание обновлено. Накопленный вклад и уже выданные права на награды сохранены";
        }

        JObject ProjectS3DataEditors(Session actor)
        {
            var realm=s3Realm;if(!s3Ready||realm==null||actor==null||actor.Closing||actor.Detached||actor.State==null||actor.Character!=actor.State.CharacterId||realm.Administration.ServerId!=worldId)return null;
            bool catalog=S3Administration.Has(realm.Administration,worldId,actor.Character,S3WorldPermission.Economy),quests=S3Administration.Has(realm.Administration,worldId,actor.Character,S3WorldPermission.Content);
            if(!catalog&&!quests)return null;
            var result=new JObject{["revision"]=realm.Administration.Revision};
            if(catalog)S3ProjectionPage(result,"catalog",realm.Economy.Catalog.OrderBy(row=>row.Order).ThenBy(row=>row.Id,StringComparer.Ordinal),S3CatalogEditorRow,new S3ProjectionBudget(20000),128);
            if(quests)S3ProjectionPage(result,"quests",S3ProgressRules.PreparedDefinitions(realm.Progress).OrderBy(definition=>definition.Title,StringComparer.Ordinal),S3QuestEditorRow,new S3ProjectionBudget(20000),128);
            return result;
        }
        static JObject S3CatalogEditorRow(S3NpcCatalogRow row)=>new JObject
        {
            ["id"]=row.Id,["name"]=S3ItemName(row.Template),["rowRevision"]=row.Revision,
            ["sellEnabled"]=row.SellToPlayer,["buyEnabled"]=row.BuyFromPlayer,["dynamicPricing"]=row.DynamicPricing.HasValue?(JToken)new JValue(row.DynamicPricing.Value):JValue.CreateNull(),
            ["sellMinimum"]=row.SellMinimum,["sellMaximum"]=row.SellMaximum,["buyMinimum"]=row.BuyMinimum,["buyMaximum"]=row.BuyMaximum,
            ["physicalMinimum"]=row.PhysicalMinimum,["target"]=row.Target,["physicalMaximum"]=row.PhysicalMaximum,["priceMinimumStock"]=row.PriceMinimumStock,["priceMaximumStock"]=row.PriceMaximumStock
        };
        static JObject S3QuestEditorRow(S3QuestDefinition definition)=>new JObject
        {
            ["id"]=definition.Id,["title"]=definition.Title,["minimumLevel"]=definition.MinimumLevel,["rewardMoney"]=definition.Reward.Money,["rewardXp"]=definition.Reward.GeneralXp,
            ["objectives"]=new JArray(definition.Objectives.Select(objective=>new JObject{["id"]=objective.Id,["title"]=objective.Description,["required"]=objective.Required}))
        };
        string RequireS3DataEditor(S3Work work,JObject args,S3WorldPermission permission,IEnumerable<string> fields)
        {
            if(work==null||work.Realm==null||work.Realm.Administration==null||!S3Administration.Has(work.Realm.Administration,worldId,work.Actor,permission))throw new InvalidOperationException("Нет локального права изменять эти подготовленные данные");
            if(args==null)throw new InvalidOperationException("Не указаны параметры редактора");var permitted=new HashSet<string>(fields,StringComparer.Ordinal);
            if(args.Properties().Any(property=>!permitted.Contains(property.Name))||permitted.Any(key=>args.Property(key)==null))throw new InvalidOperationException("Редактор принимает только полный набор подготовленных полей");
            if(args["revision"].Type!=JTokenType.Integer||(long)args["revision"]!=work.Realm.Administration.Revision)throw new InvalidOperationException("Данные изменились. Обновите редактор, просмотрите разницу и подтвердите заново");
            if(work.Operation==Guid.Empty||work.Realm.Administration.RecentAudit.Any(entry=>entry.Id==work.Operation))throw new InvalidOperationException("Операция уже применена или не имеет идентификатора");
            return S3EditorText(args,"reason",3,256);
        }
        void RecordS3DataEdit(S3Work work,string action,string reason,JObject before,JObject after,Guid subject=default)
        {
            var admin=work.Realm.Administration;admin.Revision=checked(admin.Revision+1);
            var entry=new S3AuditEntry{Id=work.Operation,Actor=work.Actor,Subject=subject,Unix=work.Now,Revision=admin.Revision,Action=action,Reason=reason,Before=before.ToString(Formatting.None),After=after.ToString(Formatting.None)};
            admin.RecentAudit.Add(entry);while(admin.RecentAudit.Count>200)admin.RecentAudit.RemoveAt(0);
            work.AdditionalEntities.Add(new EntityWrite(S1InventoryCatalog.DeterministicId(work.Operation,"audit"),"s3-audit",0,1,S3Bytes(entry)));
        }
        static string S3EditorText(JObject args,string field,int minimum,int maximum)
        {
            if(args[field]?.Type!=JTokenType.String)throw new InvalidOperationException("Укажите текстовое значение поля редактора");string value=((string)args[field]).Trim();if(value.Length<minimum||value.Length>maximum||value.Any(char.IsControl))throw new InvalidOperationException(field=="reason"?"Укажите ясное основание изменения (3–256 символов)":"Выбранная строка редактора недопустима");return value;
        }
        static bool S3EditorBool(JObject args,string field)
        {if(args[field]?.Type!=JTokenType.Boolean)throw new InvalidOperationException("Разрешение должно быть включено или выключено");return(bool)args[field];}
        static bool? S3EditorNullableBool(JObject args,string field)
        {if(args[field]?.Type==JTokenType.Null)return null;return S3EditorBool(args,field);}
        static int S3EditorInt(JObject args,string field,int minimum,int maximum)
        {if(args[field]?.Type!=JTokenType.Integer)throw new InvalidOperationException("В этом поле требуется целое число");long value=(long)args[field];if(value<minimum||value>maximum)throw new InvalidOperationException("Значение редактора вне допустимого диапазона");return(int)value;}
        static decimal S3EditorDecimal(JObject args,string field,decimal minimum,decimal maximum)
        {if(args[field]?.Type!=JTokenType.Integer&&args[field]?.Type!=JTokenType.Float)throw new InvalidOperationException("В поле цены требуется число");decimal value=(decimal)args[field];if(value<minimum||value>maximum)throw new InvalidOperationException("Цена вне допустимого диапазона");return value;}
    }
}
