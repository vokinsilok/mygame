using DevGame.S1;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace NewSpawn
{
    public enum S3SpawnKind { Point, Kit }
    public enum S3SpawnSource { Purchase, Reward, Administration, GroupQuest, Territory }
    [Serializable] public sealed class S3SpawnClause
    {
        public int MinimumLevel=1, MinimumGroupLevel;
        public bool RequireMembership, RequirePersonalRight, RequireGroupRight;
        public Guid RequiredGroupId;
        public string ReputationId="";
        public int MinimumReputation=-1000;
        public List<string> RequiredQuests=new List<string>();
    }
    [Serializable] public sealed class S3SpawnPoint
    {
        public string Id="", Name="";
        public bool Base, Enabled=true, PersonalPurchasable, GroupPurchasable;
        public int PersonalPrice=1000;
        public long PersonalDurationSeconds=604800;
        public float X,Y,Z, OutsideX,OutsideY,OutsideZ;
        public Guid BunkerId, TerritoryId;
        // AND внутри clause, OR между clauses; пустой список означает отсутствие дополнительных условий.
        public List<S3SpawnClause> Alternatives=new List<S3SpawnClause>();
        public S3SpawnPoint Copy()
        {
            var n=(S3SpawnPoint)MemberwiseClone();n.Alternatives=Alternatives.Select(S3SpawnRules.CopyClause).ToList();return n;
        }
    }
    [Serializable] public sealed class S3SpawnKitItem
    {
        public string Key="", ParentKey="", Origin="spawn";
        public S1ItemTemplate Template;
        public S1ItemSlot Slot=S1ItemSlot.Storage;
        public int Quantity=1, WaterMl;
        public float H=100,M=100,ChargeSeconds;
        public bool Contaminated;
        public S3SpawnKitItem Copy()=>(S3SpawnKitItem)MemberwiseClone();
    }
    [Serializable] public sealed class S3SpawnKit
    {
        public string Id="", Name="";
        public bool Base, Enabled=true, PersonalPurchasable;
        public int PersonalPrice=2000;
        public long PersonalDurationSeconds=604800;
        public List<S3SpawnClause> Alternatives=new List<S3SpawnClause>();
        public List<S3SpawnKitItem> Items=new List<S3SpawnKitItem>();
    }
    [Serializable] public sealed class S3SpawnSettings
    {
        public Guid ServerId;
        public S3SocietySettings Society;
        public string BasePointId="camp", BaseKitId="base";
        public int GroupPointMinimumLevel=3, GroupPointPrice=10000;
        public int MaximumPersonalRights=256, MaximumGroupRights=128, MaximumKitIssues=128;
        public List<S3SpawnPoint> Points=new List<S3SpawnPoint>();
        public List<S3SpawnKit> Kits=new List<S3SpawnKit>();
        public void Validate()
        {
            if(ServerId==Guid.Empty||Society==null||Society.ServerId!=ServerId||GroupPointMinimumLevel<1||GroupPointMinimumLevel>10||GroupPointPrice<0||MaximumPersonalRights<1||MaximumGroupRights<1||MaximumKitIssues<1||Points==null||Kits==null||Points.Count<2||Points.Count>256||Kits.Count<1||Kits.Count>128)S3SpawnRules.Fail("SETTINGS","Некорректный профиль появления");
            Society.Validate();
            if(Points.Any(p=>p==null)||Kits.Any(k=>k==null)||Points.Select(p=>p.Id).Distinct(StringComparer.Ordinal).Count()!=Points.Count||Kits.Select(k=>k.Id).Distinct(StringComparer.Ordinal).Count()!=Kits.Count)S3SpawnRules.Fail("CATALOG","Повтор или отсутствие определения");
            foreach(var p in Points)
            {
                S3SpawnRules.TextId(p.Id);S3SpawnRules.Title(p.Name);ExpeditionState.Point(p.X,p.Y,p.Z);ExpeditionState.Point(p.OutsideX,p.OutsideY,p.OutsideZ);
                if(p.PersonalPrice<0||p.PersonalDurationSeconds<1||p.Base&&(!p.Enabled||p.PersonalPurchasable||p.GroupPurchasable||p.PersonalPrice!=0||p.BunkerId!=Guid.Empty||p.TerritoryId!=Guid.Empty||p.Alternatives==null||p.Alternatives.Count!=0))S3SpawnRules.Fail("BASE_POINT","Базовые стартовые точки бесплатны, открыты и не зависят от прав");
                S3SpawnRules.ValidateClauses(p.Alternatives);
            }
            foreach(var k in Kits)
            {
                S3SpawnRules.TextId(k.Id);S3SpawnRules.Title(k.Name);S3SpawnRules.ValidateClauses(k.Alternatives);
                if(k.PersonalPrice<0||k.PersonalDurationSeconds<1||k.Items==null||k.Items.Count<1||k.Items.Count>64||k.Base&&(!k.Enabled||k.PersonalPurchasable||k.PersonalPrice!=0||k.Alternatives.Count!=0))S3SpawnRules.Fail("BASE_KIT","Базовый комплект должен быть бесплатным и доступным");
                // Проверка полного дерева включает слоты, магазины/патроны, батареи, качество и воду.
                var scratch=new ExpeditionState();scratch.ReplaceInventory(S3SpawnRules.BuildKitItems(k,new Guid("c5d8a260-a520-46b8-a555-23518697b444")));scratch.ValidateLooseItems();
            }
            if(Points.Count(p=>p.Base)<2||!Points.Any(p=>p.Id==BasePointId&&p.Base)||Kits.Count(k=>k.Base)!=1||!Kits.Any(k=>k.Id==BaseKitId&&k.Base))S3SpawnRules.Fail("FALLBACK","Нужны две базовые стартовые точки и один базовый комплект");
        }
    }
    // Только trusted снимок сервера. Ни один из этих полей клиент не определяет.
    [Serializable] public sealed class S3SpawnAccess
    {
        public Guid ServerId, ActorId, CurrentGroupId;
        public int Level=1, CurrentGroupLevel;
        public bool SupplyOperatorNear, CanGrantRights;
        public Dictionary<string,int> Reputation=new Dictionary<string,int>();
        public List<string> CompletedQuests=new List<string>();
        public HashSet<Guid> AccessibleBunkers=new HashSet<Guid>(), AvailableTerritories=new HashSet<Guid>();
    }
    [Serializable] public sealed class S3SpawnRight
    {
        public Guid Id, CharacterId, GroupId, SourceId, GrantedOperationId, UpdatedOperationId;
        public S3SpawnKind Kind;
        public S3SpawnSource Source;
        public string DefinitionId="";
        public long GrantedUnixSeconds, ExpiresUnixSeconds;
        public bool Revoked;
    }
    [Serializable] public sealed class S3SpawnKitIssue
    {
        public Guid CharacterId, BodyId, DeathOperationId, OperationId;
        public string RequestedKitId="", KitId="";
        public long IssuedUnixSeconds;
    }
    [Serializable] public sealed class S3SpawnState
    {
        public int Format=1;
        public Guid ServerId;
        public List<S3SpawnRight> PersonalRights=new List<S3SpawnRight>(), GroupRights=new List<S3SpawnRight>();
        // Только последнее тело каждого персонажа. Полная история/idempotency — в world operation receipts.
        public Dictionary<Guid,S3SpawnKitIssue> KitIssues=new Dictionary<Guid,S3SpawnKitIssue>();
    }
    [Serializable] public sealed class S3SpawnOption
    {
        public string Id="", Name="";
        public bool Base, GroupRight;
        public long PersonalExpiresUnixSeconds;
    }
    [Serializable] public sealed class S3SpawnAvailability
    {
        public List<S3SpawnOption> Points=new List<S3SpawnOption>(), Kits=new List<S3SpawnOption>();
    }
    [Serializable] public sealed class S3SpawnSelection
    {
        public S3SpawnPoint Point;
        public string KitId="";
        public bool PointFallback, KitFallback;
        public List<S3SpawnPoint> BaseAlternatives=new List<S3SpawnPoint>();
        public string Message="";
    }
    [Serializable] public sealed class S3SpawnNewBodyProof
    {
        public Guid ServerId, CharacterId, BodyId, DeathOperationId, OperationId;
        public long CreatedUnixSeconds;
        public string InventoryFingerprint="";
    }
    [Serializable] public sealed class S3SpawnKitResult
    {
        public string KitId="", Message="";
        public bool Fallback, AlreadyApplied;
    }

    public static class S3SpawnRules
    {
        const long MaximumUnix=253402293719;
        public static S3SpawnState CreateState(Guid serverId)
        {if(serverId==Guid.Empty)Fail("WORLD","Не задан игровой мир");return new S3SpawnState{ServerId=serverId};}
        public static S3SpawnSettings CreateDefaultSettings(Guid serverId)
        {
            var settings=new S3SpawnSettings{ServerId=serverId,Society=new S3SocietySettings{ServerId=serverId}};
            settings.Points.Add(new S3SpawnPoint{Id="camp",Name="Застава",Base=true,PersonalPrice=0,X=0,Y=.09f,Z=6,OutsideX=0,OutsideY=.09f,OutsideZ=6});
            settings.Points.Add(new S3SpawnPoint{Id="backup",Name="Запасной лагерь",Base=true,PersonalPrice=0,X=0,Y=.09f,Z=380,OutsideX=0,OutsideY=.09f,OutsideZ=380});
            settings.Points.Add(new S3SpawnPoint{Id="road",Name="Дорожный пост",PersonalPurchasable=true,GroupPurchasable=true,X=0,Y=.09f,Z=180,OutsideX=0,OutsideY=.09f,OutsideZ=180,
                Alternatives=new List<S3SpawnClause>{new S3SpawnClause{RequirePersonalRight=true},new S3SpawnClause{RequireMembership=true,RequireGroupRight=true,MinimumGroupLevel=3}}});
            var basic=new S3SpawnKit{Id="base",Name="Базовое снабжение",Base=true,PersonalPrice=0,Items=BaseKitItems()};
            var reinforced=new S3SpawnKit{Id="reinforced",Name="Усиленное снабжение",PersonalPurchasable=true,Alternatives=new List<S3SpawnClause>{new S3SpawnClause{RequirePersonalRight=true}},Items=basic.Items.Select(i=>i.Copy()).ToList()};
            reinforced.Items.AddRange(new[]{
                Item("vest",S1ItemTemplate.ArmorVest,S1ItemSlot.Armor),Item("helmet",S1ItemTemplate.Helmet,S1ItemSlot.Headgear),
                Item("radio",S1ItemTemplate.Radio),Item("radio-battery",S1ItemTemplate.Battery,S1ItemSlot.Attachment,"radio"),Item("extra-ammo",S1ItemTemplate.Ammo,quantity:60)});
            reinforced.Items.Single(i=>i.Key=="bandages").Quantity=4;reinforced.Items.Single(i=>i.Key=="medkit").Quantity=2;
            settings.Kits.Add(basic);settings.Kits.Add(reinforced);settings.Validate();return settings;
        }
        public static S3SpawnAvailability Available(S3SpawnState state,S3SocietyState society,Guid actor,long now,S3SpawnAccess access,S3SpawnSettings settings)
        {
            ReadContext(state,society,actor,now,access,settings);var result=new S3SpawnAvailability();
            foreach(var point in settings.Points)if(PointAllowed(state,society,actor,now,point,access,settings))result.Points.Add(Option(state,point.Id,point.Name,S3SpawnKind.Point,point.Base,actor,access.CurrentGroupId,now));
            foreach(var kit in settings.Kits)if(KitAllowed(state,society,actor,now,kit,access,settings))result.Kits.Add(Option(state,kit.Id,kit.Name,S3SpawnKind.Kit,kit.Base,actor,access.CurrentGroupId,now));
            return result;
        }
        public static S3SpawnSelection ResolveSelection(S3SpawnState state,S3SocietyState society,Guid actor,long now,string requestedPoint,string requestedKit,S3SpawnAccess access,S3SpawnSettings settings)
        {
            ReadContext(state,society,actor,now,access,settings);
            var point=settings.Points.FirstOrDefault(p=>p.Id==requestedPoint);bool pointFallback=point==null||!PointAllowed(state,society,actor,now,point,access,settings);
            if(pointFallback)point=settings.Points.Single(p=>p.Id==settings.BasePointId);
            var kit=settings.Kits.FirstOrDefault(k=>k.Id==requestedKit);bool kitFallback=kit==null||!KitAllowed(state,society,actor,now,kit,access,settings);
            if(kitFallback)kit=settings.Kits.Single(k=>k.Id==settings.BaseKitId);
            return new S3SpawnSelection{Point=point.Copy(),KitId=kit.Id,PointFallback=pointFallback,KitFallback=kitFallback,BaseAlternatives=settings.Points.Where(p=>p.Base).OrderBy(p=>p.Id==settings.BasePointId?0:1).Select(p=>p.Copy()).ToList(),
                Message=pointFallback&&kitFallback?"Точка и комплект заменены базовыми":pointFallback?"Точка заменена базовой":kitFallback?"Комплект заменён базовым":"Выбор доступен; требуется проверка безопасной позиции"};
        }
        // Только прежний readonly-префикс Purchase; определение, права, деньги и запись проверяет сама Purchase.
        public static void RequirePersonalPurchaseSupply(S3SpawnState state,S3SocietyState society,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,S3SpawnAccess access,S3SpawnSettings settings)
        {MutateContext(state,society,actor,operation,now,access,settings);RequireSupply(characters,actor,access);}
        public static S3SpawnRight Purchase(S3SpawnState state,S3SocietyState society,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,S3SpawnKind kind,string definitionId,S3SpawnAccess access,S3SpawnSettings settings)
        {
            RequirePersonalPurchaseSupply(state,society,characters,actor,operation,now,access,settings);RequireKind(kind);TextId(definitionId);
            int price;long duration;List<S3SpawnClause> clauses;
            if(kind==S3SpawnKind.Point)
            {var point=Point(settings,definitionId);if(!point.Enabled||!point.PersonalPurchasable||point.Base)Fail("PURCHASE","Точка не продаётся лично");price=point.PersonalPrice;duration=point.PersonalDurationSeconds;clauses=point.Alternatives;}
            else
            {var kit=Kit(settings,definitionId);if(!kit.Enabled||!kit.PersonalPurchasable||kit.Base)Fail("PURCHASE","Комплект не продаётся лично");price=kit.PersonalPrice;duration=kit.PersonalDurationSeconds;clauses=kit.Alternatives;}
            if(!Matches(state,society,actor,now,kind,definitionId,clauses,access,settings,true,false))Fail("PURCHASE_ACCESS","Не выполнены текущие условия личной покупки");
            var character=characters[actor];if(character.Money<price)Fail("FUNDS","Недостаточно личных денег");
            PruneExpiredPersonal(state,now);long oldEnd=PersonalEnd(state,actor,kind,definitionId,now);var right=state.PersonalRights.FirstOrDefault(r=>r.CharacterId==actor&&r.Kind==kind&&r.DefinitionId==definitionId&&r.Source==S3SpawnSource.Purchase&&!r.Revoked);
            long end=AddDuration(Math.Max(now,oldEnd),duration);
            if(right==null)
            {
                if(state.PersonalRights.Count>=settings.MaximumPersonalRights)Fail("RIGHT_LIMIT","Достигнут лимит активных личных прав");right=new S3SpawnRight{Id=S1InventoryCatalog.DeterministicId(actor,"s3-spawn-purchase:"+kind+":"+definitionId),CharacterId=actor,Kind=kind,DefinitionId=definitionId,Source=S3SpawnSource.Purchase,SourceId=operation,GrantedOperationId=operation,GrantedUnixSeconds=now};state.PersonalRights.Add(right);
            }
            right.ExpiresUnixSeconds=end;right.UpdatedOperationId=operation;character.Money-=price;return right;
        }
        public static S3SpawnRight PurchaseGroupPoint(S3SpawnState state,S3SocietyState society,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,string pointId,S3SpawnAccess access,S3SpawnSettings settings)
        {
            MutateContext(state,society,actor,operation,now,access,settings);RequireActor(characters,actor);var group=CurrentGroup(society,actor,access);if(group==null)Fail("MEMBERSHIP","Нужно текущее членство в объединении");
            S3SocietyRules.RequirePermission(group,actor,S3SocietyPermission.SpawnPoints);
            if(S3SocietyRules.Level(group,settings.Society)<settings.GroupPointMinimumLevel)Fail("GROUP_LEVEL","Текущий уровень объединения не открывает покупку точки");
            var point=Point(settings,pointId);if(!point.Enabled||!point.GroupPurchasable||point.Base||point.TerritoryId!=Guid.Empty)Fail("GROUP_PURCHASE","Точка не продаётся группе");
            if(!Matches(state,society,actor,now,S3SpawnKind.Point,pointId,point.Alternatives,access,settings,false,true))Fail("PURCHASE_ACCESS","Не выполнены текущие условия групповой покупки");
            if(state.GroupRights.Any(r=>r.GroupId==group.Id&&r.DefinitionId==pointId&&r.Source==S3SpawnSource.Purchase&&!r.Revoked))Fail("GROUP_RIGHT_EXISTS","Группа уже приобрела эту точку");
            if(state.GroupRights.Count>=settings.MaximumGroupRights)Fail("RIGHT_LIMIT","Достигнут лимит групповых прав");
            // Проверки управления точками и оплаты общих услуг независимы; ручное снятие не требуется.
            if(settings.GroupPointPrice>0)S3SocietyRules.SpendTreasury(society,group.Id,actor,settings.GroupPointPrice,operation,now,"group-spawn-point",settings.Society);
            var right=new S3SpawnRight{Id=S1InventoryCatalog.DeterministicId(operation,"s3-group-spawn"),GroupId=group.Id,Kind=S3SpawnKind.Point,DefinitionId=pointId,Source=S3SpawnSource.Purchase,SourceId=operation,GrantedOperationId=operation,UpdatedOperationId=operation,GrantedUnixSeconds=now};state.GroupRights.Add(right);return right;
        }
        public static S3SpawnRight GrantReward(S3SpawnState state,Guid actor,Guid operation,long now,long completedUnix,Guid sourceRunId,S3SpawnKind kind,string definitionId,long durationSnapshotSeconds,S3SpawnAccess access,S3SpawnSettings settings)
        {
            BasicContext(state,actor,now,access,settings);RequireOperation(operation);RequireGrant(access);RequireKind(kind);Definition(settings,kind,definitionId);
            if(sourceRunId==Guid.Empty||completedUnix<=0||completedUnix>now)Fail("REWARD_SOURCE","Некорректный источник или время завершения награды");long end=AddDuration(completedUnix,durationSnapshotSeconds);
            var id=S1InventoryCatalog.DeterministicId(sourceRunId,"s3-spawn-reward:"+actor.ToString("D")+":"+kind+":"+definitionId);
            var existing=state.PersonalRights.FirstOrDefault(r=>r.Id==id);
            if(existing!=null)
            {if(existing.ExpiresUnixSeconds!=end||existing.CharacterId!=actor||existing.Kind!=kind||existing.DefinitionId!=definitionId)Fail("REWARD_CHANGED","Сохранённый срок награды нельзя переписать");return existing;}
            PruneExpiredPersonal(state,now);if(state.PersonalRights.Count>=settings.MaximumPersonalRights)Fail("RIGHT_LIMIT","Достигнут лимит активных личных прав");
            var right=new S3SpawnRight{Id=id,CharacterId=actor,Kind=kind,DefinitionId=definitionId,Source=S3SpawnSource.Reward,SourceId=sourceRunId,GrantedOperationId=operation,UpdatedOperationId=operation,GrantedUnixSeconds=completedUnix,ExpiresUnixSeconds=end};state.PersonalRights.Add(right);return right;
        }
        public static S3SpawnRight GrantGroupPoint(S3SpawnState state,S3SocietyState society,Guid issuer,Guid groupId,Guid operation,long now,string pointId,Guid sourceId,S3SpawnSource source,S3SpawnAccess access,S3SpawnSettings settings)
        {
            MutateContext(state,society,issuer,operation,now,access,settings);RequireGrant(access);var group=S3SocietyRules.RequireGroup(society,groupId);var point=Point(settings,pointId);
            if(sourceId==Guid.Empty||source!=S3SpawnSource.Administration&&source!=S3SpawnSource.GroupQuest&&source!=S3SpawnSource.Territory||point.Base||source==S3SpawnSource.Territory&&point.TerritoryId!=sourceId||point.TerritoryId!=Guid.Empty&&(source!=S3SpawnSource.Territory||point.TerritoryId!=sourceId))Fail("GROUP_SOURCE","Некорректный подготовленный источник групповой точки");
            Guid id=S1InventoryCatalog.DeterministicId(sourceId,"s3-spawn-group:"+group.Id.ToString("D")+":"+pointId);var existing=state.GroupRights.FirstOrDefault(r=>r.Id==id);
            if(existing!=null){if(existing.Revoked)Fail("SOURCE_REVOKED","Источник уже отозван");return existing;}
            if(state.GroupRights.Count>=settings.MaximumGroupRights)Fail("RIGHT_LIMIT","Достигнут лимит групповых прав");
            var right=new S3SpawnRight{Id=id,GroupId=group.Id,Kind=S3SpawnKind.Point,DefinitionId=pointId,Source=source,SourceId=sourceId,GrantedOperationId=operation,UpdatedOperationId=operation,GrantedUnixSeconds=now};state.GroupRights.Add(right);return right;
        }
        public static int RevokeGroupSource(S3SpawnState state,Guid issuer,Guid groupId,Guid sourceId,Guid operation,long now,S3SpawnAccess access,S3SpawnSettings settings)
        {
            BasicContext(state,issuer,now,access,settings);RequireOperation(operation);RequireGrant(access);if(groupId==Guid.Empty||sourceId==Guid.Empty)Fail("GROUP_SOURCE","Не указан источник права");int count=0;
            foreach(var right in state.GroupRights.Where(r=>r.GroupId==groupId&&r.SourceId==sourceId&&!r.Revoked)){right.Revoked=true;right.UpdatedOperationId=operation;count++;}return count;
        }
        public static S3SpawnNewBodyProof ProveNewBody(Guid serverId,ExpeditionState newborn,Guid operation,long now)
        {
            RequireOperation(operation);Time(now);if(serverId==Guid.Empty||newborn==null)Fail("NEW_BODY","Не задано новое тело");newborn.Validate();
            if(newborn.Death==null||newborn.Death.BodyId==newborn.BodyId||newborn.Vitals.Life!=S2LifeState.Conscious||newborn.Craft!=null||newborn.Death.RespawnAvailableUnixSeconds>now||!newborn.NlrZones.Any(z=>z.DeathOperationId==newborn.Death.OperationId&&z.ActiveUnixSeconds==now))Fail("NEW_BODY","Комплект выдаётся только в транзакции нового тела после задержки смерти");
            return new S3SpawnNewBodyProof{ServerId=serverId,CharacterId=newborn.CharacterId,BodyId=newborn.BodyId,DeathOperationId=newborn.Death.OperationId,OperationId=operation,CreatedUnixSeconds=now,InventoryFingerprint=InventoryFingerprint(newborn)};
        }
        public static S3SpawnKitResult ApplyKit(S3SpawnState state,S3SocietyState society,ExpeditionState newborn,Guid actor,Guid operation,long now,string requestedKit,S3SpawnAccess access,S3SpawnNewBodyProof proof,S3SpawnSettings settings)
        {
            MutateContext(state,society,actor,operation,now,access,settings);if(requestedKit!=null&&requestedKit.Length>64)Fail("KIT","Некорректный выбор комплекта");if(newborn==null||newborn.CharacterId!=actor||proof==null||proof.ServerId!=state.ServerId||proof.CharacterId!=actor||proof.BodyId!=newborn.BodyId||proof.OperationId!=operation||proof.CreatedUnixSeconds!=now||newborn.Death==null||proof.DeathOperationId!=newborn.Death.OperationId||newborn.Death.BodyId==newborn.BodyId||!newborn.NlrZones.Any(z=>z.DeathOperationId==proof.DeathOperationId&&z.ActiveUnixSeconds==now))Fail("NEW_BODY_PROOF","Сервер не подтвердил новую выдачу тела");
            if(state.KitIssues.Any(i=>i.Key!=actor&&i.Value.BodyId==newborn.BodyId))Fail("BODY_UID","UID тела уже выдан другому персонажу");
            S3SpawnKitIssue issued;if(state.KitIssues.TryGetValue(actor,out issued))
            {
                if(issued.BodyId==newborn.BodyId)
                {
                    if(issued.OperationId!=operation||issued.RequestedKitId!=(requestedKit??""))Fail("KIT_ALREADY_ISSUED","Это тело уже получило комплект");
                    return new S3SpawnKitResult{KitId=issued.KitId,AlreadyApplied=true,Fallback=issued.KitId!=(requestedKit??""),Message="Комплект уже выдан этому телу"};
                }
                if(issued.DeathOperationId==proof.DeathOperationId||issued.IssuedUnixSeconds>now)Fail("NEW_BODY_REPLAY","Старую смерть нельзя использовать для повторной выдачи");
            }
            else if(state.KitIssues.Count>=settings.MaximumKitIssues)Fail("KIT_ISSUE_LIMIT","Достигнут лимит персонажей с выданными комплектами");
            if(newborn.Vitals.Life!=S2LifeState.Conscious||newborn.Craft!=null||newborn.Death.RespawnAvailableUnixSeconds>now||InventoryFingerprint(newborn)!=proof.InventoryFingerprint)Fail("NEW_BODY_CHANGED","Содержимое нового тела изменилось до выдачи комплекта");
            var kit=settings.Kits.FirstOrDefault(k=>k.Id==requestedKit);bool fallback=kit==null||!KitAllowed(state,society,actor,now,kit,access,settings);if(fallback)kit=Kit(settings,settings.BaseKitId);
            var inventory=BuildKitItems(kit,newborn.BodyId);var scratch=newborn.Copy();scratch.ClearAllItems();scratch.ReplaceInventory(inventory);scratch.Validate();
            // Замена базового предложения S2, а не добавление к существующим вещам. Деньги/XP/физиология не меняются.
            newborn.ClearAllItems();newborn.ReplaceInventory(inventory);newborn.Validate();state.KitIssues[actor]=new S3SpawnKitIssue{CharacterId=actor,BodyId=newborn.BodyId,DeathOperationId=proof.DeathOperationId,OperationId=operation,RequestedKitId=requestedKit??"",KitId=kit.Id,IssuedUnixSeconds=now};
            return new S3SpawnKitResult{KitId=kit.Id,Fallback=fallback,Message=fallback?"Недоступный комплект заменён базовым":"Комплект выдан новому телу"};
        }
        public static void PruneExpiredPersonal(S3SpawnState state,long now)
        {Time(now);state.PersonalRights.RemoveAll(r=>r.ExpiresUnixSeconds<=now);}
        public static void Validate(S3SpawnState state,S3SpawnSettings settings)
        {
            if(settings==null)throw new ArgumentNullException(nameof(settings));settings.Validate();
            if(state==null||state.Format!=1||state.ServerId!=settings.ServerId||state.PersonalRights==null||state.GroupRights==null||state.KitIssues==null||state.PersonalRights.Count>settings.MaximumPersonalRights||state.GroupRights.Count>settings.MaximumGroupRights||state.KitIssues.Count>settings.MaximumKitIssues)Fail("STATE","Повреждённое или слишком большое состояние прав появления");
            var ids=new HashSet<Guid>();foreach(var r in state.PersonalRights.Concat(state.GroupRights))
            {
                if(r==null||r.Id==Guid.Empty||!ids.Add(r.Id)||r.SourceId==Guid.Empty||r.GrantedOperationId==Guid.Empty||r.UpdatedOperationId==Guid.Empty||r.GrantedUnixSeconds<=0||r.GrantedUnixSeconds>MaximumUnix||!Enum.IsDefined(typeof(S3SpawnKind),r.Kind)||!Enum.IsDefined(typeof(S3SpawnSource),r.Source))Fail("RIGHT_STATE","Повреждённое право появления");TextId(r.DefinitionId);
                if(r.GroupId==Guid.Empty?(r.CharacterId==Guid.Empty||r.ExpiresUnixSeconds<=r.GrantedUnixSeconds||r.ExpiresUnixSeconds>MaximumUnix||r.Source!=S3SpawnSource.Purchase&&r.Source!=S3SpawnSource.Reward):(r.CharacterId!=Guid.Empty||r.ExpiresUnixSeconds!=0||r.Kind!=S3SpawnKind.Point||r.Source==S3SpawnSource.Reward))Fail("RIGHT_SCOPE","Некорректный владелец либо срок права");
            }
            if(state.PersonalRights.Any(r=>r.GroupId!=Guid.Empty)||state.GroupRights.Any(r=>r.GroupId==Guid.Empty)||state.PersonalRights.Where(r=>r.Source==S3SpawnSource.Purchase&&!r.Revoked).GroupBy(r=>r.CharacterId.ToString("D")+":"+r.Kind+":"+r.DefinitionId).Any(g=>g.Count()>1))Fail("RIGHT_SCOPE","Повтор или неверная область личного права");
            var bodies=new HashSet<Guid>();foreach(var pair in state.KitIssues){var i=pair.Value;if(i==null||pair.Key==Guid.Empty||i.CharacterId!=pair.Key||i.BodyId==Guid.Empty||!bodies.Add(i.BodyId)||i.DeathOperationId==Guid.Empty||i.OperationId==Guid.Empty||i.IssuedUnixSeconds<=0||i.IssuedUnixSeconds>MaximumUnix||i.RequestedKitId==null||i.RequestedKitId.Length>64)Fail("KIT_ISSUE_STATE","Повреждённая защита выдачи комплекта");TextId(i.KitId);}
        }
        internal static List<S1InventoryItem> BuildKitItems(S3SpawnKit kit,Guid bodyId)
        {
            if(kit==null||bodyId==Guid.Empty||kit.Items==null||kit.Items.Count>64||kit.Items.Any(i=>i==null))Fail("KIT_TREE","Не определено дерево комплекта");
            var keys=new HashSet<string>(StringComparer.Ordinal);foreach(var i in kit.Items){TextId(i.Key);if(!keys.Add(i.Key))Fail("KIT_TREE","Повтор ключа вещи комплекта");}
            var ids=kit.Items.ToDictionary(i=>i.Key,i=>S1InventoryCatalog.DeterministicId(bodyId,"s3-spawn-kit:"+kit.Id+":"+i.Key),StringComparer.Ordinal);var result=new List<S1InventoryItem>();
            foreach(var i in kit.Items)
            {
                Guid parent=Guid.Empty;if(!string.IsNullOrEmpty(i.ParentKey)&&!ids.TryGetValue(i.ParentKey,out parent))Fail("KIT_TREE","Не найден родитель вещи комплекта");
                result.Add(new S1InventoryItem{Id=ids[i.Key],ParentId=parent,Template=i.Template,Slot=i.Slot,Quantity=i.Quantity,WaterMl=i.WaterMl,H=i.H,M=i.M,ChargeSeconds=i.ChargeSeconds,Contaminated=i.Contaminated,Origin=i.Origin});
            }
            return result;
        }
        public static string InventoryFingerprint(ExpeditionState state)
        {
            if(state==null)throw new ArgumentNullException(nameof(state));var text=new StringBuilder();
            foreach(var i in state.Items.OrderBy(i=>i.Id))text.Append(i.Id.ToString("D")).Append('|').Append(i.ParentId.ToString("D")).Append('|').Append((int)i.Template).Append('|').Append((int)i.Slot).Append('|').Append(i.Quantity).Append('|').Append(i.WaterMl).Append('|').Append(i.H.ToString("R",CultureInfo.InvariantCulture)).Append('|').Append(i.M.ToString("R",CultureInfo.InvariantCulture)).Append('|').Append(i.ChargeSeconds.ToString("R",CultureInfo.InvariantCulture)).Append('|').Append(i.Contaminated?'1':'0').Append('|').Append(i.Origin?.Length??0).Append(':').Append(i.Origin).Append(i.BoltState!=S3BoltState.None||i.ChamberState!=S3ChamberState.None?":weapon:"+(int)i.BoltState+":"+(int)i.ChamberState:"").Append(';');
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-","").ToLowerInvariant();
        }
        internal static S3SpawnClause CopyClause(S3SpawnClause c)=>new S3SpawnClause{MinimumLevel=c.MinimumLevel,MinimumGroupLevel=c.MinimumGroupLevel,RequireMembership=c.RequireMembership,RequirePersonalRight=c.RequirePersonalRight,RequireGroupRight=c.RequireGroupRight,RequiredGroupId=c.RequiredGroupId,ReputationId=c.ReputationId,MinimumReputation=c.MinimumReputation,RequiredQuests=new List<string>(c.RequiredQuests)};
        internal static void ValidateClauses(List<S3SpawnClause> clauses)
        {
            if(clauses==null||clauses.Count>32)Fail("CLAUSES","Некорректное выражение доступа");
            foreach(var c in clauses){if(c==null||c.MinimumLevel<1||c.MinimumLevel>50||c.MinimumGroupLevel<0||c.MinimumGroupLevel>10||c.MinimumReputation< -1000||c.MinimumReputation>1000||c.RequiredQuests==null||c.RequiredQuests.Count>64||c.ReputationId==null||c.ReputationId.Length>64)Fail("CLAUSES","Некорректное условие доступа");foreach(var q in c.RequiredQuests)TextId(q);}
        }
        internal static void TextId(string value)
        {if(string.IsNullOrWhiteSpace(value)||value.Length>64||value.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==UnicodeCategory.Format))Fail("CONTENT_ID","Некорректный ID определения");}
        internal static void Title(string value)
        {if(string.IsNullOrWhiteSpace(value)||value.Length>120||value.Any(char.IsControl))Fail("TITLE","Некорректное название определения");}
        internal static void Fail(string code,string message)=>throw new InvalidOperationException("S3_SPAWN_"+code+": "+message);
        static void ReadContext(S3SpawnState state,S3SocietyState society,Guid actor,long now,S3SpawnAccess access,S3SpawnSettings settings)
        {BasicContext(state,actor,now,access,settings);if(society==null||society.ServerId!=state.ServerId)Fail("WORLD","Объединения относятся к другому миру");var group=CurrentGroup(society,actor,access);if(group!=null&&S3SocietyRules.Level(group,settings.Society)!=access.CurrentGroupLevel)Fail("GROUP_LEVEL_CHANGED","Уровень объединения изменился; обновите допуск");}
        static void MutateContext(S3SpawnState state,S3SocietyState society,Guid actor,Guid operation,long now,S3SpawnAccess access,S3SpawnSettings settings)
        {ReadContext(state,society,actor,now,access,settings);RequireOperation(operation);}
        static void BasicContext(S3SpawnState state,Guid actor,long now,S3SpawnAccess access,S3SpawnSettings settings)
        {
            Time(now);if(settings==null)throw new ArgumentNullException(nameof(settings));settings.Validate();
            if(state==null||state.Format!=1||state.ServerId!=settings.ServerId||actor==Guid.Empty||access==null||access.ServerId!=settings.ServerId||access.ActorId!=actor||access.Level<1||access.Level>50||access.CurrentGroupLevel<0||access.CurrentGroupLevel>10||access.Reputation==null||access.CompletedQuests==null||access.AccessibleBunkers==null||access.AvailableTerritories==null)Fail("CONTEXT","Некорректный мир, участник или доверенный допуск");
        }
        static void RequireOperation(Guid operation){if(operation==Guid.Empty)Fail("OPERATION","Не указана операция");}
        static void Time(long now){if(now<=0||now>MaximumUnix)Fail("TIME","Нужно допустимое календарное время UTC");}
        static void RequireKind(S3SpawnKind kind){if(!Enum.IsDefined(typeof(S3SpawnKind),kind))Fail("KIND","Неизвестный вид права");}
        static void RequireGrant(S3SpawnAccess access){if(!access.CanGrantRights)Fail("GRANT_PERMISSION","Нет полномочия выдачи или отзыва источника");}
        static void RequireActor(IDictionary<Guid,ExpeditionState> characters,Guid actor)
        {
            ExpeditionState c;if(characters==null||!characters.TryGetValue(actor,out c)||c==null||c.CharacterId!=actor||c.Vitals.Life!=S2LifeState.Conscious||c.Vitals.Sleeping)Fail("CHARACTER","Персонаж отсутствует или не может действовать");characters[actor].Validate();
        }
        static void RequireSupply(IDictionary<Guid,ExpeditionState> characters,Guid actor,S3SpawnAccess access)
        {
            RequireActor(characters,actor);if(!access.SupplyOperatorNear)Fail("SUPPLY_OPERATOR","Подойдите к доступному оператору снабжения");
        }
        static S3SpawnPoint Point(S3SpawnSettings settings,string id)
        {var point=settings.Points.SingleOrDefault(p=>p.Id==id);if(point==null)Fail("POINT","Точка не подготовлена");return point;}
        static S3SpawnKit Kit(S3SpawnSettings settings,string id)
        {var kit=settings.Kits.SingleOrDefault(k=>k.Id==id);if(kit==null)Fail("KIT","Комплект не подготовлен");return kit;}
        static void Definition(S3SpawnSettings settings,S3SpawnKind kind,string id){RequireKind(kind);TextId(id);if(kind==S3SpawnKind.Point)Point(settings,id);else Kit(settings,id);}
        static long AddDuration(long from,long seconds)
        {if(seconds<=0||from<=0||seconds>MaximumUnix-from)Fail("DURATION","Срок права выходит за допустимые границы");return from+seconds;}
        static S3SocietyGroup CurrentGroup(S3SocietyState society,Guid actor,S3SpawnAccess access)
        {
            var actual=S3SocietyRules.Membership(society,actor);
            if((actual?.Id??Guid.Empty)!=access.CurrentGroupId||actual==null&&access.CurrentGroupLevel!=0)Fail("MEMBERSHIP_CHANGED","Состав объединения изменился; обновите допуск");return actual;
        }
        static bool PointAllowed(S3SpawnState state,S3SocietyState society,Guid actor,long now,S3SpawnPoint point,S3SpawnAccess access,S3SpawnSettings settings)
        {
            if(point.Base)return true;
            return point.Enabled&&(point.BunkerId==Guid.Empty||access.AccessibleBunkers.Contains(point.BunkerId))&&(point.TerritoryId==Guid.Empty||access.AvailableTerritories.Contains(point.TerritoryId))&&Matches(state,society,actor,now,S3SpawnKind.Point,point.Id,point.Alternatives,access,settings,false,false);
        }
        static bool KitAllowed(S3SpawnState state,S3SocietyState society,Guid actor,long now,S3SpawnKit kit,S3SpawnAccess access,S3SpawnSettings settings)
            =>kit.Base||kit.Enabled&&Matches(state,society,actor,now,S3SpawnKind.Kit,kit.Id,kit.Alternatives,access,settings,false,false);
        static bool Matches(S3SpawnState state,S3SocietyState society,Guid actor,long now,S3SpawnKind kind,string definition,List<S3SpawnClause> clauses,S3SpawnAccess access,S3SpawnSettings settings,bool buyingPersonal,bool buyingGroup)
        {
            if(clauses.Count==0)return true;var group=CurrentGroup(society,actor,access);int groupLevel=group==null?0:S3SocietyRules.Level(group,settings.Society);
            return clauses.Any(c=>access.Level>=c.MinimumLevel&&(!c.RequireMembership&&c.MinimumGroupLevel==0&&c.RequiredGroupId==Guid.Empty||group!=null&&groupLevel>=c.MinimumGroupLevel&&(c.RequiredGroupId==Guid.Empty||c.RequiredGroupId==group.Id))&&
                (string.IsNullOrEmpty(c.ReputationId)||(access.Reputation.TryGetValue(c.ReputationId,out var reputation)?reputation:0)>=c.MinimumReputation)&&c.RequiredQuests.All(access.CompletedQuests.Contains)&&
                (!c.RequirePersonalRight||buyingPersonal||PersonalEnd(state,actor,kind,definition,now)>now)&&(!c.RequireGroupRight||buyingGroup||HasGroupRight(state,access.CurrentGroupId,kind,definition)));
        }
        static long PersonalEnd(S3SpawnState state,Guid actor,S3SpawnKind kind,string definition,long now)
            =>state.PersonalRights.Where(r=>!r.Revoked&&r.CharacterId==actor&&r.Kind==kind&&r.DefinitionId==definition&&r.ExpiresUnixSeconds>now).Select(r=>r.ExpiresUnixSeconds).DefaultIfEmpty(0).Max();
        static bool HasGroupRight(S3SpawnState state,Guid group,S3SpawnKind kind,string definition)
            =>group!=Guid.Empty&&state.GroupRights.Any(r=>!r.Revoked&&r.GroupId==group&&r.Kind==kind&&r.DefinitionId==definition);
        static S3SpawnOption Option(S3SpawnState state,string id,string name,S3SpawnKind kind,bool basic,Guid actor,Guid group,long now)
            =>new S3SpawnOption{Id=id,Name=name,Base=basic,GroupRight=HasGroupRight(state,group,kind,id),PersonalExpiresUnixSeconds=PersonalEnd(state,actor,kind,id,now)};
        static S3SpawnKitItem Item(string key,S1ItemTemplate template,S1ItemSlot slot=S1ItemSlot.Storage,string parent="",int quantity=1)
            =>new S3SpawnKitItem{Key=key,Template=template,Slot=slot,ParentKey=parent,Quantity=quantity,WaterMl=template==S1ItemTemplate.Water?quantity*1000:0,ChargeSeconds=template==S1ItemTemplate.Battery?S1InventoryCatalog.BatteryCapacitySeconds:template==S1ItemTemplate.Artifact?S1InventoryCatalog.ArtifactCapacitySeconds:0};
        static List<S3SpawnKitItem> BaseKitItems()=>new List<S3SpawnKitItem>
        {
            Item("rifle",S1ItemTemplate.Rifle,S1ItemSlot.Hands),Item("magazine-1",S1ItemTemplate.Magazine,S1ItemSlot.Attachment,"rifle"),Item("magazine-2",S1ItemTemplate.Magazine),
            Item("magazine-ammo-1",S1ItemTemplate.Ammo,S1ItemSlot.Attachment,"magazine-1",30),Item("magazine-ammo-2",S1ItemTemplate.Ammo,S1ItemSlot.Attachment,"magazine-2",30),
            Item("torso",S1ItemTemplate.Torso,S1ItemSlot.Torso),Item("pants",S1ItemTemplate.Pants,S1ItemSlot.Pants),Item("boots",S1ItemTemplate.Boots,S1ItemSlot.Boots),
            Item("backpack",S1ItemTemplate.Backpack,S1ItemSlot.Backpack),Item("knife",S1ItemTemplate.Knife,S1ItemSlot.Sheath),Item("food",S1ItemTemplate.Food),Item("water",S1ItemTemplate.Water),
            Item("bandages",S1ItemTemplate.Bandage,quantity:2),Item("medkit",S1ItemTemplate.Medkit),Item("detector",S1ItemTemplate.Detector),Item("battery",S1ItemTemplate.Battery,S1ItemSlot.Attachment,"detector")
        };
    }
}
