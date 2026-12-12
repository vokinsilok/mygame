using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DevGame.World.Server;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        sealed class S3Identity {public string PublicId,Callsign;}
        readonly Dictionary<Guid,S3Identity> s3Identities=new Dictionary<Guid,S3Identity>();
        Guid S3MainTrader=>S1InventoryCatalog.DeterministicId(worldId,"s3-main-trader");
        Guid S3BackupTrader=>S1InventoryCatalog.DeterministicId(worldId,"s3-backup-trader");
        void RememberS3Identity(ExpeditionState state){s3Identities[state.CharacterId]=new S3Identity{PublicId=state.PublicCharacterId,Callsign=state.Identity.Callsign};}
        S3Realm CreateS3Realm(IList<WorldEntityRecord> records,long now)
        {
            Guid.TryParse(Environment.GetEnvironmentVariable("DEVGAME_WORLD_OWNER_CHARACTER_ID"),out var owner);
            var economy=S3Decode<S3EconomyState>(records[0])??S3Economy.Create(serverId,now);
            // Evaluate both additive upgrades before the shared durable economy CAS.
            // A current weapon revision must not suppress missing restored Zone equipment.
            bool weaponCatalogChanged=S3Economy.EnsureWeaponContent(economy,now);
            bool zoneCatalogChanged=S4WorldEnabled&&S3Economy.EnsureZoneContent(economy,now);
            s3WeaponCatalogPending=weaponCatalogChanged||zoneCatalogChanged||records[0]==null||S3Decode<S3EconomyState>(records[0])?.WeaponContentRevision!=S3WeaponCatalog.ContentRevision;
            if(records[0]==null){S3Economy.AddTrader(economy,S3MainTrader,"Торговец заставы",now);S3Economy.AddTrader(economy,S3BackupTrader,"Торговец запасного лагеря",now);}
            var realm=new S3Realm{Economy=economy,Auction=S3Decode<S3AuctionState>(records[1])??S3Auction.Create(serverId),
                Society=S3Decode<S3SocietyState>(records[2])??S3SocietyRules.CreateState(worldId),Storage=S3Decode<S3StorageState>(records[3])??S3StorageRules.CreateState(worldId),
                Progress=S3Decode<S3ProgressState>(records[4])??new S3ProgressState{ServerId=worldId},Administration=S3Decode<S3AdministrationState>(records[5])??S3Administration.Create(worldId,owner),Spawn=S3Decode<S3SpawnState>(records[6])??S3SpawnRules.CreateState(worldId),
                Territories=S3Decode<S4TerritoryState>(records[7])??S4TerritoryRules.CreateState(worldId),Vehicles=S3Decode<S4VehicleState>(records[8])??S4VehicleRules.Create(worldId,s4TerritoryRun)};
            if(S4WorldEnabled){realm.Climate=RestoreS4ClimateDocument(records[10],realm.Administration);realm.Zone=RestoreS4ZoneDocument(records[9],realm.Climate);}
            if(realm.Economy.ServerId!=serverId||realm.Auction.ServerId!=serverId||realm.Society.ServerId!=worldId||realm.Storage.ServerId!=worldId||realm.Progress.ServerId!=worldId||realm.Administration.ServerId!=worldId||realm.Spawn.ServerId!=worldId||realm.Territories.ServerId!=worldId||realm.Vehicles.ServerId!=worldId)throw new InvalidOperationException("S3_WORLD_NAMESPACE");
            ApplyS3Settings(realm);economy.Validate();realm.Auction.Validate();S3SocietyRules.Validate(realm.Society);S3StorageRules.Validate(realm.Storage);S3SpawnRules.Validate(realm.Spawn,SpawnSettings(realm,Guid.Empty,null));ValidateS3LiveConfiguration(realm);S4TerritoryRules.Validate(realm.Territories,realm.Society);return realm;
        }
        async Task ImportS2TradingStock(bool first,long now)
        {
            if(!first)return;
            var trader=s3Realm.Economy.Traders.Single(t=>t.Id==S3MainTrader);
            foreach(var stock in trader.Stocks){if(!Enum.TryParse<S1ItemTemplate>(stock.CatalogId,out var type))continue;var id=S1InventoryCatalog.DeterministicId(worldId,"s2-trader-"+type);var saved=await store.ReadEntityAsync(worldId,id,lifetime.Token);if(saved==null)continue;var old=ReadStock(id,saved,S2StockRules.NpcTarget);stock.Quantity=old.Count;stock.NextMaintenanceUnixSeconds=now+Math.Max(1,1800-(long)old.Elapsed);}
        }
        static JObject S3Args(JObject request)=>request["args"] as JObject??new JObject();
        static Guid S3Id(JObject args,string key,bool optional=false)
        {if(optional&&string.IsNullOrEmpty((string)args[key]))return Guid.Empty;if(!Guid.TryParse((string)args[key],out var id)||id==Guid.Empty)throw new InvalidOperationException("Выберите объект: "+key);return id;}
        static T S3Enum<T>(JObject args,string key,T fallback=default) where T:struct
        {string value=(string)args[key];if(string.IsNullOrEmpty(value))return fallback;if(!Enum.TryParse<T>(value,out var result)||!Enum.IsDefined(typeof(T),result))throw new InvalidOperationException("Недопустимый вариант действия");return result;}
        async Task<JObject> ResolveS3Request(JObject original)
        {
            if(original.Properties().Any(p=>p.Name.StartsWith("_",StringComparison.Ordinal)))throw new InvalidOperationException("Недопустимое поле команды");
            var request=(JObject)original.DeepClone();var args=S3Args(request);request["args"]=args;
            foreach(var key in new[]{"recipient","successor"})if(!string.IsNullOrWhiteSpace((string)args[key])){
                var identity=await store.ReadIdentityByPublicIdAsync(worldId,(string)args[key],lifetime.Token);if(identity==null)throw new InvalidOperationException("Публичный ID не найден в этом мире");
                request["_"+key]=identity.CharacterId.ToString("D");s3Identities[identity.CharacterId]=new S3Identity{PublicId=identity.PublicId,Callsign=identity.Callsign};
            }
            return request;
        }
        IEnumerable<Guid> S3AffectedCharacters(Guid actor,JObject request)
        {
            yield return actor;foreach(var id in S4VehicleAffectedCharacters(actor,request))yield return id;var args=S3Args(request);string action=(string)request["action"];
            foreach(var id in S3ResourceRequiredCharacters(actor,request))yield return id;
            foreach(var key in new[]{"_recipient","_successor"})if(Guid.TryParse((string)request[key],out var id))yield return id;
            if(action.StartsWith("auction-",StringComparison.Ordinal)&&Guid.TryParse((string)args["lot"],out var lot))foreach(var id in S3Auction.AffectedCharacters(s3Realm.Auction,lot,actor))yield return id;
            if(action=="quest-complete"&&Guid.TryParse((string)args["run"],out var run))foreach(var id in S3ProgressRules.RequiredCharacters(s3Realm.Progress,run,actor,ProgressAccess(s3Realm,actor,null)))yield return id;
            if(action=="society"&&(string)args["command"]=="Dissolve"){
                var group=S3SocietyRules.Membership(s3Realm.Society,actor);if(group!=null)foreach(var member in group.Members)yield return member.CharacterId;
            }
        }
        void ApplyS3Settings(S3Realm realm)
        {
            var admin=realm.Administration;
            realm.Economy.Settings.TransferFeePercent=S3Administration.Value(admin,"transfer.fee");
            realm.Economy.Settings.MaintenanceSeconds=(int)S3Administration.Value(admin,"trader.interval");realm.Economy.Settings.MaintenanceStep=(int)S3Administration.Value(admin,"trader.step");realm.Economy.Settings.BoundaryPauseSeconds=(int)S3Administration.Value(admin,"trader.break");
            var auction=realm.Auction.Settings;auction.ListingFeePercent=S3Administration.Value(admin,"auction.listing");auction.SaleFeePercent=S3Administration.Value(admin,"auction.sale");auction.BidStepPercent=S3Administration.Value(admin,"auction.step");auction.MaximumActiveLots=(int)S3Administration.Value(admin,"auction.limit");auction.StorageSeconds=(long)S3Administration.Value(admin,"auction.storage");auction.ExtraStorageSeconds=(long)S3Administration.Value(admin,"auction.grace");
        }
        S3SocietySettings SocietySettings(S3Realm realm,IDictionary<Guid,ExpeditionState> characters)
        {
            var settings=new S3SocietySettings{ServerId=worldId};
            if(characters!=null)foreach(var pair in characters){var p=S3ProgressRules.Eligibility(realm.Progress,pair.Value);settings.Eligibility[pair.Key]=new S3SocietyEligibility{ServerId=worldId,Level=p.Level,RegistrarReputation=p.RegistrarReputation,PlayedSeconds=p.PlayedSeconds,IntroductoryChainCompleted=p.IntroChainComplete,CompletedQuests=p.CompletedQuestIds};}
            return ApplyS3SocietyConfiguration(realm,settings);
        }
        S3ProgressSettings ProgressSettings(S3Realm realm)=>new S3ProgressSettings{PersonalQuestLimit=(int)S3Administration.Value(realm.Administration,"quest.personal.limit"),GroupQuestLimit=(int)S3Administration.Value(realm.Administration,"quest.group.limit")};
        S3ProgressAccess ProgressAccess(S3Realm realm,Guid actor,IDictionary<Guid,ExpeditionState> characters)
        {
            var access=new S3ProgressAccess{ServerId=worldId,CanInteract=true,CanAccessPreparedQuest=false};var settings=SocietySettings(realm,characters);
            if(characters!=null&&characters.TryGetValue(actor,out var state)){
                access.CanInteract=state.Vitals.Life==S2LifeState.Conscious&&!state.Vitals.Sleeping;
                string s4Location=S4HubServiceLocation(realm,state);
                bool service=s4Location!=null||Near(state,new Vector3(6,0,10),3.5f)||Near(state,new Vector3(0,0,386),3.5f)||Near(state,new Vector3(0,0,6),3.5f)||HasBunkerService(realm,state,S3StorageEquipmentKind.QuestOperator);
                access.CanAccessPreparedQuest=service;if(service)access.ActionLocationId=s4Location??"zastava-services";
            }
            foreach(var group in realm.Society.Groups.Where(g=>!g.Dissolved)){
                access.CurrentMembers[group.Id]=group.Members.Select(m=>new S3QuestMember{CharacterId=m.CharacterId,MembershipId=m.MembershipId,JoinedUnix=m.JoinedUnixSeconds,RewardEligible=true}).ToList();
                if(S3SocietyRules.HasPermission(group,actor,S3SocietyPermission.Quests))access.CanManageQuestGroups.Add(group.Id);
                access.GroupRewardBonusPercent[group.Id]=(int)S3SocietyRules.RewardBonusPercent(group,settings);
            }
            return access;
        }
        S3StorageSettings StorageSettings(S3Realm realm,IDictionary<Guid,ExpeditionState> characters)
        {
            var settings=S3StorageRules.CreateDefaultSettings(worldId,SocietySettings(realm,characters));var admin=realm.Administration;
            foreach(var entrance in settings.Entrances)entrance.Interior.Y=.09f;
            settings.PersonalStorageCapacityGrams=checked((int)(S3Administration.Value(admin,"storage.personal.capacity")*1000));
            settings.PersonalRentPrice=(int)S3Administration.Value(admin,"bunker.personal.rent");settings.SquadRentPrice=(int)S3Administration.Value(admin,"bunker.squad.rent");settings.FactionRentPrice=(int)S3Administration.Value(admin,"bunker.faction.rent");
            foreach(var route in settings.Routes)route.FixedPrice=(int)S3Administration.Value(admin,"guide.fee");
            return AddS4HubStorageSettings(realm,ApplyS3StorageConfiguration(realm,settings));
        }
        static bool Near(ExpeditionState state,Vector3 position,float radius)=>Vector3.Distance(new Vector3(state.X,state.Y,state.Z),position)<=radius;
        bool HasBunkerService(S3Realm realm,ExpeditionState actor,S3StorageEquipmentKind kind)
        {
            var visit=realm.Storage.Visits.FirstOrDefault(v=>v.CharacterId==actor.CharacterId);if(visit==null)return false;
            var settings=StorageSettings(realm,new Dictionary<Guid,ExpeditionState>{{actor.CharacterId,actor}});
            return realm.Storage.Equipment.Any(e=>e.BunkerId==visit.BunkerId&&e.Kind==kind&&Near(actor,new Vector3(e.Position.X,e.Position.Y,e.Position.Z),settings.EquipmentAccessRadius)&&S3StorageRules.ServiceAvailable(realm.Society,realm.Storage,e,actor.CharacterId,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),settings));
        }
        void RequireS3Auction(S3Work work)
        {var actor=work.Characters[work.Actor];if(!S4HubServiceNear(work.Realm,"auction",actor,3.5f)&&!Near(actor,new Vector3(10,0,10),3.5f)&&!HasBunkerService(work.Realm,actor,S3StorageEquipmentKind.Auction))throw new InvalidOperationException("Подойдите к аукционисту");}
        S3TradeAccess TradeAccess(S3Work work,Guid trader)
        {
            var realm=work.Realm;var actor=work.Characters[work.Actor];bool allowed=trader==S3MainTrader?S2WorldLayout.TraderDistance(new Vector3(actor.X,actor.Y,actor.Z))<=3:trader==S3BackupTrader?Near(actor,new Vector3(0,0,386),3):false;
            if(trader==S3MainTrader)allowed=Near(actor,new Vector3(0,0,6),3.5f);
            allowed=allowed||S4HubTraderNear(realm,trader,actor,3.5f);
            if(!allowed){var service=realm.Storage.Equipment.SingleOrDefault(e=>e.Id==trader&&e.Kind==S3StorageEquipmentKind.Trader);allowed=service!=null&&HasBunkerService(realm,actor,S3StorageEquipmentKind.Trader)&&Near(actor,new Vector3(service.Position.X,service.Position.Y,service.Position.Z),3);}
            var group=S3SocietyRules.Membership(realm.Society,work.Actor);var settings=SocietySettings(realm,work.Characters);
            return ApplyS4TerritoryTradeAccess(work,trader,new S3TradeAccess{Allowed=allowed,AccessRevision=realm.Administration.Revision+":"+(group?.Id.ToString()??"")+":"+(group?.Experience??0)+":"+S3ProgressRules.Reputation(realm.Progress,work.Actor,S3ProgressRules.TraderNpcId),
                GroupId=group?.Id??Guid.Empty,GroupBonusPercent=group==null?0:S3SocietyRules.TradeBonusPercent(group,settings),ReputationBonusPercent=S3ProgressRules.ReputationPriceBonusPercent(realm.Progress,work.Actor,S3ProgressRules.TraderNpcId),SkillBonusPercent=S3ProgressRules.TradeBonusPercent(realm.Progress,actor),
                TreasuryFundingEnabled=group?.TreasuryFunding??false,TreasuryFundingAllowed=group!=null,TreasuryBalance=(int)Math.Min(int.MaxValue,group?.TreasuryBalance??0)});
        }
        void ApplyProgress(S3Work work,S3ProgressProposal proposal)
        {
            work.Realm.Progress=proposal.State;work.Characters=proposal.Characters;var settings=SocietySettings(work.Realm,work.Characters);
            foreach(var award in proposal.GroupXp)S3SocietyRules.AwardGroupExperience(work.Realm.Society,award.GroupId,award.Xp,S1InventoryCatalog.DeterministicId(work.Operation,"group-xp:"+award.GroupId+":"+award.SourceId),work.Now,settings);
        }
        async Task<bool> ApplyS3Command(S3Work work)
        {
            var realm=work.Realm;var args=S3Args(work.Request);string action=(string)work.Request["action"];var actor=work.Characters[work.Actor];
            StageS4TerritoryBoundary(work);
            if(action=="admin-reveal"){await ApplyS3AnonymousReveal(work,args);return false;}
            if(action!="spawn-select"&&action!="warning-delivered"&&(actor.Vitals.Life!=S2LifeState.Conscious||actor.Vitals.Sleeping))throw new InvalidOperationException("Персонаж сейчас не может действовать");
            if(!IsS4ResourceAction(action)&&(actor.Craft!=null||work.Sessions.Any(s=>s.Character==work.Actor&&(s.SurvivalJob!=null||s.Pending!=null))))throw new InvalidOperationException("Сначала завершите текущее действие");
            if(actor.CombatUntilUnixSeconds>120)S3StorageRules.RecordCombat(realm.Storage,work.Actor,actor.CombatUntilUnixSeconds-120,StorageSettings(realm,work.Characters).CombatPeriodSeconds);
            if(S3Auction.RequiresStorageWarningBeforeControl(realm.Auction,work.Actor,work.Now)&&action!="warning-delivered")throw new InvalidOperationException("Сначала дождитесь доставки предупреждения аукциона");
            ApplyS3Settings(realm);S3Economy.Maintain(realm.Economy,work.Now);
            var resourceResult=await ApplyS4ResourceIntent(work,action,args);if(resourceResult.HasValue)return resourceResult.Value;
            if(action=="world-content-view"){ProjectS4WorldContent(work);return true;}
            if(ApplyS4WorldContentIntent(work,action,args)){await AdoptS4WorldResources(work,args);return false;}
            if(ApplyS4TerritoryIntent(work,action,args)){foreach(var value in work.Characters.Values)value.Validate();return false;}
            if(ApplyS4VehicleIntent(work,action,args))return false;
            if(ApplyS4ZoneClimateOperator(work,action,args))return false;
            if(action=="admin-nlr-view"){await ProjectNlrRestriction(work,args);return true;}
            if(action=="admin-nlr-correct"){await CorrectNlrRestriction(work,args);return false;}
            if(action=="admin-corpse-scope-view"){ProjectCorpseScopeAdministration(work,args);return true;}
            if(action=="admin-corpse-scope-resolve"){await ResolveLegacyCorpseScope(work,args);return false;}
            var progressAccess=ProgressAccess(realm,work.Actor,work.Characters);var society=SocietySettings(realm,work.Characters);
            switch(action){
                case "auction-money":work.Message=S3Auction.CollectMoney(realm.Auction,work.Characters,work.Actor)>0?"Начисление аукциона переведено в кошелёк":"Кошелёк заполнен или ожидающего начисления нет";break;
                case "bank-quote":work.Detail["transfer"]=JObject.FromObject(S3Economy.QuoteTransfer(realm.Economy,work.Characters,work.Actor,(string)args["recipient"],(int?)args["amount"]??0));work.Message="Проверьте получателя, сумму и комиссию";break;
                case "bank-transfer":work.Message=S3Economy.Transfer(realm.Economy,work.Characters,work.Actor,(string)args["recipient"],(int?)args["amount"]??0,(string)args["token"],work.Now,work.Operation).Message;break;
                case "shop-quote":case "shop-buy":case "shop-sale-quote":case "shop-sell":{
                    Guid trader=S3Id(args,"trader");var access=TradeAccess(work,trader);var basket=new[]{new S3PurchaseLine{CatalogId=(string)args["catalog"],Quantity=(int?)args["quantity"]??1}};var roots=new[]{S3Id(args,"item",true)};
                    if(action=="shop-quote")work.Detail["trade"]=JObject.FromObject(S3Economy.QuotePurchase(realm.Economy,work.Characters,work.Actor,trader,basket,access,work.Now));
                    else if(action=="shop-sale-quote")work.Detail["trade"]=JObject.FromObject(S3Economy.QuoteSale(realm.Economy,work.Characters,work.Actor,trader,roots,access,work.Now));
                    else{var result=action=="shop-buy"?S3Economy.Buy(realm.Economy,work.Characters,work.Actor,trader,basket,access,(string)args["token"],work.Now,work.Operation):S3Economy.Sell(realm.Economy,work.Characters,work.Actor,trader,roots,access,(string)args["token"],work.Now,work.Operation);
                        if(result.UsesTreasury)S3SocietyRules.CheckedSpendByTrade(realm.Society,work.Actor,result.Total,work.Operation,work.Now,society);
                        var tradeEvent=new S3AuthoritativeEvent{Id=work.Operation,Actor=work.Actor,Unix=work.Now,Kind=S3ProgressEventKind.Trade,TradeTurnover=result.Total,Quantity=1,NpcId=S3ProgressRules.TraderNpcId,Skill=S3Skill.Trading,Successful=true,AwardSimpleActionXp=true};
                        await VerifyS3EventUnclaimedAsync(tradeEvent.Id);AddS3EventReceipt(work,tradeEvent);work.Message=result.Message;ApplyProgress(work,S3ProgressRules.ApplyEvent(realm.Progress,work.Characters,work.Actor,S1InventoryCatalog.DeterministicId(work.Operation,"progress"),work.Now,tradeEvent,progressAccess,ProgressSettings(realm)));
                    }break;
                }
                case "auction-list":ApplyS3ServiceAction(work,"auction-list",args);break;
                case "auction-bid":RequireS3Auction(work);work.Message=S3Auction.Bid(realm.Auction,work.Characters,work.Actor,S3Id(args,"lot"),(long?)args["version"]??0,(int?)args["amount"]??0,work.Now,work.Operation).Message;break;
                case "auction-buy":RequireS3Auction(work);work.Message=S3Auction.BuyNow(realm.Auction,work.Characters,work.Actor,S3Id(args,"lot"),(long?)args["version"]??0,work.Now,work.Operation).Message;break;
                case "auction-cancel":RequireS3Auction(work);work.Message=S3Auction.Cancel(realm.Auction,work.Characters,work.Actor,S3Id(args,"lot"),(long?)args["version"]??0,work.Now,work.Operation).Message;break;
                case "auction-collect":RequireS3Auction(work);work.Message=S3Auction.Collect(realm.Auction,work.Characters,work.Actor,S3Id(args,"lot"),(long?)args["version"]??0,work.Now,work.Operation).Message;break;
                case "warning-delivered":work.Message=S3Auction.ConfirmStorageWarningDelivered(realm.Auction,work.Actor,S3Id(args,"lot"),S3Enum<S3StorageWarningKind>(args,"kind"),(string)args["token"],work.Now,work.Operation).Message;break;
                case "quest-accept":{
                    var group=S3SocietyRules.Membership(realm.Society,work.Actor);var proposal=S3ProgressRules.Accept(realm.Progress,work.Characters,work.Actor,work.Operation,work.Now,(string)args["quest"],(bool?)args["group"]==true?group?.Id??Guid.Empty:Guid.Empty,progressAccess,ProgressSettings(realm));ApplyProgress(work,proposal);work.Message="Задание принято";break;
                }
                case "quest-submit":ApplyProgress(work,S3ProgressRules.Submit(realm.Progress,work.Characters,work.Actor,work.Operation,work.Now,S3Id(args,"run"),(string)args["objective"],S3Id(args,"item"),(int?)args["quantity"]??0,progressAccess,ProgressSettings(realm)));work.Message="Предметы сданы, вклад сохранён";break;
                case "quest-complete":ApplyProgress(work,S3ProgressRules.Complete(realm.Progress,work.Characters,work.Actor,work.Operation,work.Now,S3Id(args,"run"),progressAccess,ProgressSettings(realm)));work.Message="Задание завершено. Деньги и развитие сохранены; предметы ждут в наградах";break;
                case "quest-claim":ApplyProgress(work,S3ProgressRules.Claim(realm.Progress,work.Characters,work.Actor,work.Operation,work.Now,S3Id(args,"reward"),new[]{new S3RewardChoice{ItemRewardId=(string)args["item"],Quantity=(int?)args["quantity"]??0}},progressAccess,ProgressSettings(realm)));work.Message="Выбранная награда получена";break;
                case "society":{
                    if((string)args["command"]=="Create"){ApplyS3ServiceAction(work,"society",args);break;}
                    var command=new S3SocietyCommand{Action=S3Enum<S3SocietyAction>(args,"command"),GroupId=S3Id(args,"group",true),TargetId=Guid.TryParse((string)work.Request["_recipient"],out var recipient)?recipient:Guid.Empty,SuccessorId=Guid.TryParse((string)work.Request["_successor"],out var successor)?successor:Guid.Empty,
                        RankId=S3Id(args,"rank",true),MarkId=S3Id(args,"mark",true),Kind=S3Enum<S3SocietyKind>(args,"kind"),Recruitment=S3Enum<S3SocietyRecruitment>(args,"mode"),Permissions=(S3SocietyPermission)((int?)args["permissions"]??0),Name=(string)args["name"]??"",Tag=(string)args["tag"]??"",Text=(string)args["text"]??"",Amount=(int?)args["amount"]??0,Enabled=(bool?)args["enabled"]??false,Destination=(bool?)args["destination"]??false,X=(float?)args["x"]??0,Y=actor.Y,Z=(float?)args["z"]??0};
                    work.Message=S3SocietyRules.Apply(realm.Society,realm.Storage,work.Characters,work.Actor,work.Operation,work.Now,command,society).Message;break;
                }
                case "service-quote":ApplyS3ServiceQuote(work,args);break;
                case "storage":ApplyS3ServiceAction(work,"storage",args);break;
                case "spawn-select":ApplyS3SpawnSelection(work,args);break;
                case "spawn-purchase":ApplyS3ServiceAction(work,"spawn-purchase",args);break;
                case "admin-change":case "admin-role":case "admin-money":{
                    S3AuditEntry entry;
                    if(action=="admin-change"&&!S4WorldEnabled&&S4ZoneClimateConfiguration.Definitions.Any(d=>d.Key==(string)args["key"]))throw new InvalidOperationException("Настройки Зоны доступны в мире S4");
                    if(action=="admin-change")entry=S3Administration.Change(realm.Administration,worldId,work.Actor,work.Operation,work.Now,(long?)args["revision"]??-1,(string)args["key"],(decimal?)args["value"]??-1,(string)args["reason"]);
                    else if(action=="admin-role")entry=S3Administration.AssignRole(realm.Administration,worldId,work.Actor,work.Operation,work.Now,(long?)args["revision"]??-1,Guid.Parse((string)work.Request["_recipient"]),(S3WorldPermission)((int?)args["rights"]??0),(string)args["reason"]);
                    else entry=S3Administration.CorrectMoney(realm.Administration,worldId,work.Characters,work.Actor,work.Operation,work.Now,(long?)args["revision"]??-1,Guid.Parse((string)work.Request["_recipient"]),(int?)args["balance"]??-1,(string)args["reason"]);
                    work.AdditionalEntities.Add(new EntityWrite(S1InventoryCatalog.DeterministicId(work.Operation,"audit"),"s3-audit",0,1,S3Bytes(entry)));ApplyS3Settings(realm);if(action=="admin-change")RefreshS3LiveConfiguration(work);work.Message="Изменение применено и записано в аудит";break;
                }
                case "auction-technical-cancel":{
                    string reason=RequireS3DataEditor(work,args,S3WorldPermission.Economy,new[]{"lot","version","revision","reason"});
                    Guid lotId=S3Id(args,"lot");var lot=realm.Auction.Lots.SingleOrDefault(l=>l.Id==lotId)??throw new InvalidOperationException("Лот не найден");
                    var beforeLot=new JObject{["lot"]=lot.Id.ToString("D"),["version"]=lot.Version,["status"]=lot.Status.ToString(),["held"]=lot.Escrows.Values.Sum(v=>(long)v),["listingFee"]=lot.ListingFee};
                    work.Message=S3Auction.TechnicalCancel(realm.Auction,work.Characters,work.Actor,true,reason,lotId,(long?)args["version"]??-1,work.Now,work.Operation).Message;
                    RecordS3DataEdit(work,"Техническая отмена аукциона",reason,beforeLot,new JObject{["lot"]=lot.Id.ToString("D"),["version"]=lot.Version,["status"]=lot.Status.ToString(),["listingFeeReturned"]=lot.ListingFee,["escrowsReturned"]=true});break;
                }
                case "admin-catalog":ApplyS3CatalogEdit(work,args);break;
                case "admin-quest":ApplyS3QuestEdit(work,args);break;
                default:throw new InvalidOperationException("Неизвестное действие мира");
            }
            foreach(var pair in work.Characters)pair.Value.Validate();return false;
        }
    }
}
