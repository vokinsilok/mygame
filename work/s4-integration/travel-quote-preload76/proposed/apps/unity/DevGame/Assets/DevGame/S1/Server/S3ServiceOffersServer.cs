using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        static readonly HashSet<string> S3PaidStorageCommands=new HashSet<string>{"BuyPersonalBunker","RenewRent","UpgradeBunker","BuyEquipment","RenewEquipment","ExpandCupboard","Travel"};
        static JObject S3WithoutToken(JObject args){var copy=(JObject)args.DeepClone();copy.Remove("token");return copy;}
        bool S3NeedsOffer(string action,JObject args)=>action=="auction-list"||action=="spawn-purchase"|| (action=="society"?(string)args["command"]=="Create":action=="storage"&&S3PaidStorageCommands.Contains((string)args["command"]??""));
        void ApplyS3ServiceQuote(S3Work work,JObject args)
        {
            string action=(string)args["action"];var parameters=args["params"] as JObject??throw new InvalidOperationException("Не указана услуга");
            if(!S3NeedsOffer(action,parameters))throw new InvalidOperationException("Для этого действия предварительная оплата не требуется");
            var draft=new S3Work{Actor=work.Actor,Operation=work.Operation,Now=work.Now,Request=work.Request,Realm=work.Realm.Copy(),Characters=work.Characters.ToDictionary(p=>p.Key,p=>p.Value.Copy()),Sessions=work.Sessions,Reservations=work.Reservations,S4CollisionPins=work.S4CollisionPins};
            ApplyS3ServiceUnchecked(draft,action,parameters);
            work.Detail["service"]=DescribeS3Service(work.Realm,work.Characters,draft,action,parameters);work.Message="Проверьте услугу, условия и полную стоимость";
        }
        void ApplyS3ServiceAction(S3Work work,string action,JObject args)
        {
            var before=work.Realm.Copy();var characters=work.Characters.ToDictionary(p=>p.Key,p=>p.Value.Copy());
            ApplyS3ServiceUnchecked(work,action,args);
            if(!S3NeedsOffer(action,args))return;
            var quote=DescribeS3Service(before,characters,work,action,args);
            if(string.IsNullOrEmpty((string)args["token"])||(string)args["token"]!=(string)quote["Token"])throw new InvalidOperationException("Цена или условия услуги изменились. Получите новое предложение и подтвердите заново");
        }
        void ApplyS3ServiceUnchecked(S3Work work,string action,JObject args)
        {
            if(action=="auction-list"){
                RequireS3Auction(work);int kind=(int?)args["kind"]??-1;if(kind<0||kind>1)throw new InvalidOperationException("Выберите фиксированную цену или торги");
                work.Message=S3Auction.List(work.Realm.Auction,work.Characters,work.Actor,S3Id(args,"item"),kind==0?S3AuctionKind.FixedPrice:S3AuctionKind.Bidding,(int?)args["initial"]??0,(int?)args["buyout"]??0,(long?)args["duration"]??172800,work.Now,work.Operation).Message;return;
            }
            if(action=="storage"){ApplyS3Storage(work,args);return;}
            if(action=="spawn-purchase"){ApplyS3SpawnPurchase(work,args);return;}
            if(action!="society"||(string)args["command"]!="Create")throw new InvalidOperationException("Неизвестная оплачиваемая услуга");
            var command=new S3SocietyCommand{Action=S3SocietyAction.Create,Kind=S3Enum<S3SocietyKind>(args,"kind"),Name=(string)args["name"]??"",Tag=(string)args["tag"]??""};
            work.Message=S3SocietyRules.Apply(work.Realm.Society,work.Realm.Storage,work.Characters,work.Actor,work.Operation,work.Now,command,SocietySettings(work.Realm,work.Characters)).Message;
        }
        static string S3OfferDuration(long seconds)=>seconds%86400==0?(seconds/86400)+" суток":seconds%3600==0?(seconds/3600)+" ч":seconds%60==0?(seconds/60)+" мин":seconds+" с";
        JObject DescribeS3Service(S3Realm before,IDictionary<Guid,ExpeditionState> characters,S3Work proposal,string action,JObject parameters)
        {
            var args=S3WithoutToken(parameters);string command=(string)args["command"]??"";
            var group=S3SocietyRules.Membership(before.Society,proposal.Actor);var afterGroup=group==null?null:proposal.Realm.Society.Groups.Single(g=>g.Id==group.Id);
            long personal=characters[proposal.Actor].Money-proposal.Characters[proposal.Actor].Money,treasury=group==null?0:group.TreasuryBalance-afterGroup.TreasuryBalance;
            var title=command=="Create"?"Регистрация объединения":command=="BuyPersonalBunker"?"Покупка личной комнаты":command=="RenewRent"?"Возобновление содержания комнаты":command=="UpgradeBunker"?"Расширение комнаты":command=="BuyEquipment"?"Покупка оснащения":command=="RenewEquipment"?"Продление оснащения":command=="ExpandCupboard"?"Расширение шкафа":"Переход с проводником";
            if(action=="spawn-purchase")title=(bool?)args["group"]==true?"Групповая точка появления":(string)args["kind"]=="Kit"?"Право на комплект нового тела":"Личная точка появления";
            if(action=="auction-list")title="Выставление вещи на аукцион";
            var preparedStorage=StorageSettings(before,characters);var preparedSociety=preparedStorage.Society;
            var terms=new JArray();if(action=="auction-list"){
                terms.Add("Плата за выставление: "+personal+" ₽; списывается при подтверждении. Добровольная отмена до первой ставки возвращает её полностью.");
                terms.Add("Комиссия успешной продажи: "+before.Auction.Settings.SaleFeePercent+"%. Шаг торгов: "+before.Auction.Settings.BidStepPercent+"% начальной цены, не менее 1 ₽.");
                terms.Add("Вещь хранится у аукциониста. Все ставки удерживаются до завершения; результат и возвраты сохраняются вместе.");
            }
if(command=="Create")terms.Add((string)args["kind"]=="Faction"?"Персонаж: уровень "+preparedSociety.FactionCreationLevel+" и репутация регистратора "+preparedSociety.FactionCreationReputation+". Вход группировки предоставляется вместе с регистрацией.":"Наиграно не менее "+S3OfferDuration(preparedSociety.SquadPlayedSeconds)+(preparedSociety.SquadRequiresIntroductoryChain?"; завершена вводная цепочка":"")+"; баланс не менее "+preparedSociety.SquadMinimumBalance+" ₽ до отдельной платы. Отряд сохраняется после выхода из игры.");
            if(command=="BuyPersonalBunker"||command=="RenewRent")terms.Add("Оплаченный период — "+S3OfferDuration(preparedStorage.RentPeriodSeconds)+". При возобновлении сначала погашается сохранённый долг; новый период начинается при подтверждении. Уже оплаченный срок не сокращается.");
            if(command=="BuyEquipment"||command=="RenewEquipment"){
                var bought=proposal.Realm.Storage.Equipment.FirstOrDefault(e=>e.Id==proposal.Operation||e.Id==S3Id(args,"equipment",true));
                var offer=bought==null?null:preparedStorage.EquipmentOffers.FirstOrDefault(e=>e.Kind==bought.Kind);
                terms.Add((bool?)args["permanent"]==true&&command=="BuyEquipment"?"Постоянная покупка; для работы нужно разместить в доступной комнате.":"Срок — "+S3OfferDuration(offer?.LeasePeriodSeconds??preparedStorage.RentPeriodSeconds)+"; продление от более позднего из прежнего конца и момента подтверждения. Срок идёт и после снятия оснащения.");
            }
            if(command=="UpgradeBunker")terms.Add("Новые места открываются сразу; существующие вещи и расположение сохраняются.");
            if(command=="ExpandCupboard")terms.Add("Вместимость выбранного шкафа увеличивается на "+(preparedStorage.CupboardExpansionGrams/1000m)+" кг, до "+(preparedStorage.CupboardMaximumGrams/1000m)+" кг. Содержимое сохраняется при изменении правил.");
            if(command=="Travel")terms.Add("Сервер повторно проверит боевое состояние, вес, NLR и свободное безопасное место. Переход и оплата сохраняются вместе.");
            if(action=="spawn-purchase"){
                var spawn=SpawnSettings(before,proposal.Actor,characters);bool groupRight=(bool?)args["group"]==true;string id=(string)args["id"]??"";
                long duration=(string)args["kind"]=="Kit"?spawn.Kits.FirstOrDefault(k=>k.Id==id)?.PersonalDurationSeconds??0:spawn.Points.FirstOrDefault(p=>p.Id==id)?.PersonalDurationSeconds??0;
                terms.Add(groupRight?"Точка принадлежит группе; требуется уровень группы "+spawn.GroupPointMinimumLevel+" и права на точки/оплату услуг. Оплата из казны.":"Личное право на "+S3OfferDuration(duration)+". Продление от более позднего из прежнего конца и момента подтверждения; уже выданный срок сохраняется. Вход не выдаёт предметы, комплект применяется только к новому телу.");
            }
            var identity=new JObject{["server"]=serverId,["actor"]=proposal.Actor.ToString("D"),["action"]=action,["args"]=args,["personal"]=personal,["treasury"]=treasury,["group"]=group?.Id.ToString("D")??"",["tenure"]=group?.Members.FirstOrDefault(m=>m.CharacterId==proposal.Actor)?.MembershipId.ToString("D")??"",["revision"]=before.Administration.Revision};
            var result=new JObject{["Action"]=action,["Args"]=args.DeepClone(),["Title"]=title,["Personal"]=personal,["Treasury"]=treasury,["Total"]=personal+treasury,["UsesTreasury"]=treasury>0,["Terms"]=terms,["Token"]=S3Hash(identity.ToString(Formatting.None))};
            return result;
        }
    }
}
