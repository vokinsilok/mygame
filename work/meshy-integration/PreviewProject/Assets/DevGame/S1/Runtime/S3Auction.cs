using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DevGame.S1
{
    public enum S3AuctionKind { FixedPrice=1, Bidding=2 }
    public enum S3AuctionStatus { Active=1, Pending=2, Issued=3, Deleted=4 }
    public enum S3AuctionOutcome { None=0, Sold=1, Expired=2, Cancelled=3, TechnicalCancellation=4 }
    public enum S3StorageWarningKind { Arrival=1, BeforeExpiry=2, OfflineExpired=3 }

    [Serializable]
    public sealed class S3AuctionSettings
    {
        public decimal ListingFeePercent=1, SaleFeePercent=5, BidStepPercent=5;
        public long[] DurationsSeconds={86400,172800,259200};
        public int MaximumActiveLots=5, MaxLots=1024, MaxBiddersPerLot=64;
        public long StorageSeconds=604800, ExtraStorageSeconds=86400, ReminderSeconds=3600;
        public void Validate()
        {
            S3Money.Percent(ListingFeePercent);S3Money.Percent(SaleFeePercent);
            if(BidStepPercent<=0||BidStepPercent>100000||DurationsSeconds==null||DurationsSeconds.Length<1||DurationsSeconds.Length>16||DurationsSeconds.Any(s=>s<1||s>31536000)||DurationsSeconds.Distinct().Count()!=DurationsSeconds.Length||MaximumActiveLots<0||MaximumActiveLots>100||MaxLots<1||MaxLots>10000||MaxBiddersPerLot<1||MaxBiddersPerLot>64||StorageSeconds<1||StorageSeconds>315360000||ExtraStorageSeconds<1||ExtraStorageSeconds>315360000||ReminderSeconds<0||ReminderSeconds>315360000)
                throw new InvalidDataException("S3_AUCTION_SETTINGS");
        }
    }
    [Serializable]
    public sealed class S3AuctionLot
    {
        public Guid Id, ListingOperationId, SellerId, WinnerId, RecipientId;
        public S3AuctionKind Kind;
        public S3AuctionStatus Status;
        public S3AuctionOutcome Outcome;
        public long Version=1, CreatedUnixSeconds, EndsUnixSeconds, SettledUnixSeconds, StorageStartedUnixSeconds;
        public int InitialPrice, BuyoutPrice, ListingFee, CurrentBid, FinalPrice, SaleFee;
        public decimal SavedStepPercent, SavedSaleFeePercent;
        public S3ItemTree Item;
        // После завершения суммы сохраняются как аудит, но уже не являются удержанием.
        public Dictionary<Guid,int> Escrows=new Dictionary<Guid,int>();
        public bool EscrowsReleased;
        public bool NeedsLoginWarning;
        public long ArrivalWarningDeliveredUnixSeconds, ReminderWarningDeliveredUnixSeconds, OfflineWarningDeliveredUnixSeconds;
        public Guid SettlementOperationId, TechnicalAdministratorId;
        public string TechnicalReason="";
        public int Step=>Math.Max(1,S3Money.Percentage(InitialPrice,SavedStepPercent));
        public void Validate(S3AuctionSettings settings)
        {
            if(Id==Guid.Empty||ListingOperationId==Guid.Empty||SellerId==Guid.Empty||Version<1||CreatedUnixSeconds<=0||EndsUnixSeconds<=CreatedUnixSeconds||InitialPrice<1||BuyoutPrice<0||(BuyoutPrice>0&&BuyoutPrice<InitialPrice)||ListingFee<0||CurrentBid<0||FinalPrice<0||SaleFee<0||SaleFee>FinalPrice||SavedStepPercent<=0||SavedStepPercent>100000||Escrows==null||Escrows.Count>64||Escrows.Any(e=>e.Key==Guid.Empty||e.Key==SellerId||e.Value<1)||!Enum.IsDefined(typeof(S3AuctionKind),Kind)||!Enum.IsDefined(typeof(S3AuctionStatus),Status)||!Enum.IsDefined(typeof(S3AuctionOutcome),Outcome)||TechnicalReason==null||TechnicalReason.Length>1024)
                throw new InvalidDataException("S3_AUCTION_LOT");
            S3Money.Percent(SavedSaleFeePercent);_=Step;
            if(Kind==S3AuctionKind.FixedPrice&&(BuyoutPrice!=InitialPrice||Escrows.Count>1)||WinnerId==SellerId||RecipientId==SellerId&&Outcome==S3AuctionOutcome.Sold)throw new InvalidDataException("S3_AUCTION_PARTICIPANTS");
            if(Status==S3AuctionStatus.Active)
            {
                if(Outcome!=S3AuctionOutcome.None||EscrowsReleased||RecipientId!=Guid.Empty||SettledUnixSeconds!=0||StorageStartedUnixSeconds!=0||SettlementOperationId!=Guid.Empty||FinalPrice!=0||SaleFee!=0||(CurrentBid==0)!=(WinnerId==Guid.Empty)||WinnerId!=Guid.Empty&&(!Escrows.TryGetValue(WinnerId,out var held)||held!=CurrentBid||held<InitialPrice)||Escrows.Any(e=>e.Value>CurrentBid))throw new InvalidDataException("S3_AUCTION_ACTIVE");
            }
            else
            {
                if(Outcome==S3AuctionOutcome.None||!EscrowsReleased||SettledUnixSeconds<=0||StorageStartedUnixSeconds!=SettledUnixSeconds||RecipientId==Guid.Empty||SettlementOperationId==Guid.Empty)throw new InvalidDataException("S3_AUCTION_SETTLEMENT");
                if(Outcome==S3AuctionOutcome.Sold&&(WinnerId==Guid.Empty||RecipientId!=WinnerId||FinalPrice<1||!Escrows.TryGetValue(WinnerId,out var paid)||paid<FinalPrice)||Outcome!=S3AuctionOutcome.Sold&&(RecipientId!=SellerId||FinalPrice!=0||SaleFee!=0))throw new InvalidDataException("S3_AUCTION_RESULT");
            }
            if(NeedsLoginWarning&&Status==S3AuctionStatus.Active||ArrivalWarningDeliveredUnixSeconds<0||ReminderWarningDeliveredUnixSeconds<0||OfflineWarningDeliveredUnixSeconds<0||OfflineWarningDeliveredUnixSeconds>0&&!NeedsLoginWarning)throw new InvalidDataException("S3_AUCTION_WARNING");
            if(Status==S3AuctionStatus.Active||Status==S3AuctionStatus.Pending){if(Item==null)throw new InvalidDataException("S3_AUCTION_ESCROW_ITEM");Item.Validate();}else if(Item!=null)throw new InvalidDataException("S3_AUCTION_TERMINAL_ITEM");
            if(Outcome==S3AuctionOutcome.TechnicalCancellation&&(TechnicalAdministratorId==Guid.Empty||string.IsNullOrWhiteSpace(TechnicalReason)))throw new InvalidDataException("S3_AUCTION_TECHNICAL_REASON");
        }
    }
    [Serializable]
    public sealed class S3AuctionState
    {
        public string ServerId;
        public S3AuctionSettings Settings=new S3AuctionSettings();
        public List<S3AuctionLot> Lots=new List<S3AuctionLot>();
        // Выплата сверх технической вместимости кошелька остаётся устойчивым денежным правом.
        public Dictionary<Guid,long> PendingCredits=new Dictionary<Guid,long>();
        public void Validate()
        {
            if(string.IsNullOrEmpty(ServerId)||ServerId.Length>128||Settings==null||Lots==null||PendingCredits==null||PendingCredits.Any(x=>x.Key==Guid.Empty||x.Value<=0))throw new InvalidDataException("S3_AUCTION_STATE");Settings.Validate();
            if(Lots.Count>Settings.MaxLots||Lots.Any(l=>l==null)||Lots.Select(l=>l.Id).Distinct().Count()!=Lots.Count)throw new InvalidDataException("S3_AUCTION_LIMITS");
            var uids=new HashSet<Guid>();foreach(var lot in Lots){lot.Validate(Settings);if(lot.Item!=null)foreach(var item in lot.Item.Items)if(!uids.Add(item.Id))throw new InvalidDataException("S3_AUCTION_DUPLICATE_UID");}
        }
    }
    public sealed class S3AuctionResult
    {
        public Guid OperationId, LotId;
        public long Version;
        public int Amount, Fee;
        public string Message;
        public List<Guid> ChangedCharacters=new List<Guid>();
        public List<Guid> ChangedLots=new List<Guid>();
    }
    public sealed class S3StorageWarning
    {
        public Guid LotId, RecipientId;
        public S3StorageWarningKind Kind;
        public bool BlocksControl;
        public long MainDeadlineUnixSeconds, ExtraDurationSeconds;
        public string DeliveryToken, Message;
    }

    public static class S3Auction
    {
        // Все characters — персонажи только state.ServerId. Доступ к аукционисту,
        // сессия и административные права проверяются сервером до вызова движка.
        public static S3AuctionState Create(string serverId)
        {var state=new S3AuctionState{ServerId=serverId};state.Validate();return state;}
        public static List<Guid> AffectedCharacters(S3AuctionState state,Guid lotId,Guid actor=default)
        {
            state.Validate();var lot=Lot(state,lotId);var ids=new HashSet<Guid>(lot.Escrows.Keys){lot.SellerId};if(actor!=Guid.Empty)ids.Add(actor);if(lot.RecipientId!=Guid.Empty)ids.Add(lot.RecipientId);return ids.OrderBy(x=>x).ToList();
        }
        public static List<Guid> DueLotIds(S3AuctionState state,long serverNow)
        {state.Validate();S3Money.Now(serverNow);return state.Lots.Where(l=>l.Status==S3AuctionStatus.Active&&l.EndsUnixSeconds<=serverNow).OrderBy(l=>l.EndsUnixSeconds).ThenBy(l=>l.Id).Select(l=>l.Id).ToList();}
        public static long ReservedMoney(S3AuctionState state,Guid actor)
        {state.Validate();return state.Lots.Where(l=>l.Status==S3AuctionStatus.Active&&!l.EscrowsReleased&&l.Escrows.ContainsKey(actor)).Sum(l=>(long)l.Escrows[actor]);}
        public static S3AuctionResult List(S3AuctionState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid rootId,S3AuctionKind kind,int initialPrice,int buyoutPrice,long durationSeconds,long serverNow,Guid operation)
        {
            state.Validate();S3Money.Now(serverNow);S3Money.Operation(operation);RequireSettled(state,serverNow);var seller=S3Money.Character(characters,actor,true);
            if(!Enum.IsDefined(typeof(S3AuctionKind),kind)||initialPrice<1||buyoutPrice<0||buyoutPrice>0&&buyoutPrice<initialPrice||!state.Settings.DurationsSeconds.Contains(durationSeconds))throw new InvalidOperationException("Некорректная цена или длительность лота");
            if(state.Lots.Count>=state.Settings.MaxLots||state.Lots.Count(l=>l.SellerId==actor&&l.Status==S3AuctionStatus.Active)>=state.Settings.MaximumActiveLots)throw new InvalidOperationException("Достигнут предел лотов; существующие лоты сохраняются");
            Guid id=S1InventoryCatalog.DeterministicId(operation,"s3-auction-lot");if(state.Lots.Any(l=>l.Id==id))throw new InvalidOperationException("Операция выставления уже применена");
            int fee=S3Money.Fee(initialPrice,state.Settings.ListingFeePercent);if(seller.Money<fee)throw new InvalidOperationException("Недостаточно денег для платы за выставление");
            var tree=seller.S3ExportTree(rootId);var lot=new S3AuctionLot{Id=id,ListingOperationId=operation,SellerId=actor,Kind=kind,Status=S3AuctionStatus.Active,CreatedUnixSeconds=serverNow,EndsUnixSeconds=checked(serverNow+durationSeconds),InitialPrice=initialPrice,BuyoutPrice=kind==S3AuctionKind.FixedPrice?initialPrice:buyoutPrice,ListingFee=fee,SavedStepPercent=state.Settings.BidStepPercent,SavedSaleFeePercent=state.Settings.SaleFeePercent,Item=tree};
            lot.Validate(state.Settings);seller.S3RemoveTree(rootId);seller.Money-=fee;state.Lots.Add(lot);
            return Result(operation,lot,"Предмет передан на аукцион; состояние заморожено",0,fee,new[]{actor});
        }
        public static S3AuctionResult Bid(S3AuctionState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid lotId,long expectedVersion,int amount,long serverNow,Guid operation)
        {
            state.Validate();S3Money.Now(serverNow);S3Money.Operation(operation);RequireSettled(state,serverNow);var bidder=S3Money.Character(characters,actor,true);var lot=Active(state,lotId,expectedVersion,serverNow);
            if(lot.Kind!=S3AuctionKind.Bidding||actor==lot.SellerId||amount<1)throw new InvalidOperationException("Ставка недоступна");
            long minimum=lot.WinnerId==Guid.Empty?lot.InitialPrice:(long)lot.CurrentBid+lot.Step;
            if(amount<minimum&&!(lot.BuyoutPrice>0&&amount>=lot.BuyoutPrice))throw new InvalidOperationException("Ставка ниже необходимого шага: "+minimum);
            int effective=lot.BuyoutPrice>0?Math.Min(amount,lot.BuyoutPrice):amount;
            bool finish=lot.BuyoutPrice>0&&amount>=lot.BuyoutPrice;
            // Достижение выкупа допускается, даже когда оставшийся зазор меньше шага.
            if(finish&&amount>=lot.BuyoutPrice)effective=lot.BuyoutPrice;
            Hold(state,lot,bidder,effective);lot.CurrentBid=effective;lot.WinnerId=actor;lot.Version=checked(lot.Version+1);
            if(finish)return Complete(state,characters,lot,actor,effective,S3AuctionOutcome.Sold,serverNow,operation,0);
            return Result(operation,lot,"Ставка удержана до завершения лота",effective,0,new[]{actor});
        }
        public static S3AuctionResult BuyNow(S3AuctionState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid lotId,long expectedVersion,long serverNow,Guid operation)
        {
            state.Validate();S3Money.Now(serverNow);S3Money.Operation(operation);RequireSettled(state,serverNow);var buyer=S3Money.Character(characters,actor,true);var lot=Active(state,lotId,expectedVersion,serverNow);
            int price=lot.Kind==S3AuctionKind.FixedPrice?lot.InitialPrice:lot.BuyoutPrice;
            if(actor==lot.SellerId||price<1)throw new InvalidOperationException("Мгновенный выкуп недоступен");
            Hold(state,lot,buyer,price);lot.WinnerId=actor;lot.CurrentBid=price;
            return Complete(state,characters,lot,actor,price,S3AuctionOutcome.Sold,serverNow,operation,0);
        }
        public static S3AuctionResult Cancel(S3AuctionState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid lotId,long expectedVersion,long serverNow,Guid operation)
        {
            state.Validate();S3Money.Now(serverNow);S3Money.Operation(operation);RequireSettled(state,serverNow);S3Money.Character(characters,actor,true);var lot=Active(state,lotId,expectedVersion,serverNow);
            if(lot.SellerId!=actor||lot.Escrows.Count!=0)throw new InvalidOperationException("Отмена доступна продавцу только до первой ставки");
            return Complete(state,characters,lot,Guid.Empty,0,S3AuctionOutcome.Cancelled,serverNow,operation,lot.ListingFee);
        }
        public static S3AuctionResult TechnicalCancel(S3AuctionState state,IDictionary<Guid,ExpeditionState> characters,Guid administrator,bool administratorAuthorized,string reason,Guid lotId,long expectedVersion,long serverNow,Guid operation)
        {
            state.Validate();S3Money.Now(serverNow);S3Money.Operation(operation);var lot=Lot(state,lotId);
            if(!administratorAuthorized||administrator==Guid.Empty||string.IsNullOrWhiteSpace(reason)||reason.Length>1024||lot.Status!=S3AuctionStatus.Active||lot.Version!=expectedVersion)throw new InvalidOperationException("Нет права или основания технической отмены");
            lot.TechnicalAdministratorId=administrator;lot.TechnicalReason=reason.Trim();return Complete(state,characters,lot,Guid.Empty,0,S3AuctionOutcome.TechnicalCancellation,serverNow,operation,lot.ListingFee);
        }
        public static S3AuctionResult SettleDue(S3AuctionState state,IDictionary<Guid,ExpeditionState> characters,ISet<Guid> onlineCharacters,long serverNow,Guid operation,int maxLots=1)
        {
            state.Validate();S3Money.Now(serverNow);S3Money.Operation(operation);if(onlineCharacters==null)throw new ArgumentNullException(nameof(onlineCharacters));if(maxLots<1||maxLots>128)throw new ArgumentOutOfRangeException(nameof(maxLots));
            var changedCharacters=new HashSet<Guid>();var changedLots=new HashSet<Guid>();int fees=0;
            foreach(var lot in state.Lots.Where(l=>l.Status==S3AuctionStatus.Active&&l.EndsUnixSeconds<=serverNow).OrderBy(l=>l.EndsUnixSeconds).ThenBy(l=>l.Id).Take(maxLots).ToArray())
            {
                var result=Complete(state,characters,lot,lot.WinnerId,lot.CurrentBid,lot.WinnerId==Guid.Empty?S3AuctionOutcome.Expired:S3AuctionOutcome.Sold,lot.EndsUnixSeconds,operation,0);
                foreach(var id in result.ChangedCharacters)changedCharacters.Add(id);changedLots.Add(lot.Id);fees=checked(fees+result.Fee);
            }
            foreach(var lot in state.Lots.Where(l=>l.Status==S3AuctionStatus.Pending))
            {
                long main=MainDeadline(state,lot);if(serverNow<main)continue;
                if(lot.OfflineWarningDeliveredUnixSeconds>0)
                {
                    if(serverNow>=Math.Max(main,checked(lot.OfflineWarningDeliveredUnixSeconds+state.Settings.ExtraStorageSeconds)))Delete(lot,changedLots);
                }
                else if(lot.NeedsLoginWarning)continue;
                else if(!onlineCharacters.Contains(lot.RecipientId))
                {lot.NeedsLoginWarning=true;lot.Version=checked(lot.Version+1);changedLots.Add(lot.Id);}
                else Delete(lot,changedLots);
            }
            return new S3AuctionResult{OperationId=operation,Message="Просроченные лоты и сроки хранения обработаны",Fee=fees,ChangedCharacters=changedCharacters.OrderBy(x=>x).ToList(),ChangedLots=changedLots.OrderBy(x=>x).ToList()};
        }
        public static S3AuctionResult Collect(S3AuctionState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid lotId,long expectedVersion,long serverNow,Guid operation)
        {
            state.Validate();S3Money.Now(serverNow);S3Money.Operation(operation);var receiver=S3Money.Character(characters,actor,true);var lot=Lot(state,lotId);Version(lot,expectedVersion);
            if(lot.Status!=S3AuctionStatus.Pending||lot.RecipientId!=actor)throw new InvalidOperationException("Предмет не ожидает выдачи этому персонажу");
            long main=MainDeadline(state,lot);
            if(serverNow>=main&&(lot.OfflineWarningDeliveredUnixSeconds==0||serverNow>=Math.Max(main,checked(lot.OfflineWarningDeliveredUnixSeconds+state.Settings.ExtraStorageSeconds))))throw new InvalidOperationException("Срок хранения истёк; сначала требуется обработка хранения и обязательного предупреждения");
            receiver.S3ImportTree(lot.Item);lot.Item=null;lot.Status=S3AuctionStatus.Issued;lot.Version=checked(lot.Version+1);
            return Result(operation,lot,"Предмет с исходным UID выдан в инвентарь",0,0,new[]{actor});
        }
        // Вызывать после SettleDue при входе ДО добавления персонажа в onlineCharacters.
        // Само получение DTO не подтверждает доставку и не запускает дополнительный срок.
        public static List<S3StorageWarning> StorageWarnings(S3AuctionState state,Guid actor,long serverNow)
        {
            state.Validate();S3Money.Now(serverNow);var warnings=new List<S3StorageWarning>();
            foreach(var lot in state.Lots.Where(l=>l.Status==S3AuctionStatus.Pending&&l.RecipientId==actor).OrderBy(l=>l.StorageStartedUnixSeconds).ThenBy(l=>l.Id))
            {
                long main=MainDeadline(state,lot);
                if(lot.NeedsLoginWarning&&lot.OfflineWarningDeliveredUnixSeconds==0&&serverNow>=main)warnings.Add(Warning(state,lot,S3StorageWarningKind.OfflineExpired));
                else
                {
                    if(lot.ArrivalWarningDeliveredUnixSeconds==0)warnings.Add(Warning(state,lot,S3StorageWarningKind.Arrival));
                    if(lot.ReminderWarningDeliveredUnixSeconds==0&&serverNow>=Math.Max(lot.StorageStartedUnixSeconds,main-state.Settings.ReminderSeconds)&&serverNow<main)warnings.Add(Warning(state,lot,S3StorageWarningKind.BeforeExpiry));
                }
            }
            return warnings;
        }
        public static bool RequiresStorageWarningBeforeControl(S3AuctionState state,Guid actor,long serverNow)
        {return StorageWarnings(state,actor,serverNow).Any(w=>w.BlocksControl);}
        // Вызывается только после подтверждённой транспортом доставки обязательного
        // экрана. Нажатие «прочитано» не требуется. Сначала durable commit, потом управление.
        public static S3AuctionResult ConfirmStorageWarningDelivered(S3AuctionState state,Guid actor,Guid lotId,S3StorageWarningKind kind,string deliveryToken,long serverNow,Guid operation)
        {
            state.Validate();S3Money.Now(serverNow);S3Money.Operation(operation);var lot=Lot(state,lotId);
            if(lot.Status!=S3AuctionStatus.Pending||lot.RecipientId!=actor)throw new InvalidOperationException("Предупреждение адресовано другому персонажу");
            var warning=StorageWarnings(state,actor,serverNow).SingleOrDefault(w=>w.LotId==lotId&&w.Kind==kind);
            if(warning==null)
            {
                bool delivered=kind==S3StorageWarningKind.OfflineExpired?lot.OfflineWarningDeliveredUnixSeconds>0:kind==S3StorageWarningKind.Arrival?lot.ArrivalWarningDeliveredUnixSeconds>0:kind==S3StorageWarningKind.BeforeExpiry&&lot.ReminderWarningDeliveredUnixSeconds>0;
                if(delivered)return Result(operation,lot,"Доставка уже зафиксирована; срок не перезапущен",0,0,Array.Empty<Guid>());
                throw new InvalidOperationException("Это предупреждение сейчас не подлежит доставке");
            }
            S3Money.Confirm(deliveryToken,warning.DeliveryToken);
            if(kind==S3StorageWarningKind.OfflineExpired){lot.OfflineWarningDeliveredUnixSeconds=serverNow;if(lot.ArrivalWarningDeliveredUnixSeconds==0)lot.ArrivalWarningDeliveredUnixSeconds=serverNow;}
            else if(kind==S3StorageWarningKind.Arrival)lot.ArrivalWarningDeliveredUnixSeconds=serverNow;
            else if(kind==S3StorageWarningKind.BeforeExpiry)lot.ReminderWarningDeliveredUnixSeconds=serverNow;
            else throw new ArgumentOutOfRangeException(nameof(kind));
            lot.Version=checked(lot.Version+1);return Result(operation,lot,"Доставка предупреждения устойчиво зафиксирована",0,0,Array.Empty<Guid>());
        }
        public static long MainDeadline(S3AuctionState state,S3AuctionLot lot)=>checked(lot.StorageStartedUnixSeconds+state.Settings.StorageSeconds);
        public static long DeletionDeadline(S3AuctionState state,S3AuctionLot lot)
        {
            long main=MainDeadline(state,lot);if(lot.NeedsLoginWarning&&lot.OfflineWarningDeliveredUnixSeconds==0)return 0;
            return lot.OfflineWarningDeliveredUnixSeconds>0?Math.Max(main,checked(lot.OfflineWarningDeliveredUnixSeconds+state.Settings.ExtraStorageSeconds)):main;
        }
        private static S3StorageWarning Warning(S3AuctionState state,S3AuctionLot lot,S3StorageWarningKind kind)
        {
            long deadline=MainDeadline(state,lot);bool mandatory=kind==S3StorageWarningKind.OfflineExpired;
            return new S3StorageWarning{LotId=lot.Id,RecipientId=lot.RecipientId,Kind=kind,BlocksControl=mandatory,MainDeadlineUnixSeconds=deadline,ExtraDurationSeconds=state.Settings.ExtraStorageSeconds,DeliveryToken=S3Money.Hash(string.Join("|",state.ServerId,lot.Id,lot.RecipientId,(int)kind,lot.StorageStartedUnixSeconds,deadline,state.Settings.ExtraStorageSeconds)),Message=mandatory?"Срок хранения вещи на аукционе закончился, пока вы отсутствовали. С доставки этого экрана начинается дополнительный календарный срок. Заберите вещь у любого аукциониста до его окончания.":kind==S3StorageWarningKind.Arrival?"Вещь ожидает выдачи у любого аукциониста. Хранение ограничено календарным сроком; нехватка веса срок не продлевает.":"Приближается окончание срока хранения вещи на аукционе. Заберите её у любого аукциониста."};
        }
        private static void Hold(S3AuctionState state,S3AuctionLot lot,ExpeditionState actor,int amount)
        {
            bool existed=lot.Escrows.TryGetValue(actor.CharacterId,out var held);if(!existed&&lot.Escrows.Count>=state.Settings.MaxBiddersPerLot)throw new InvalidOperationException("Достигнут технический предел участников этого лота");
            int additional=Math.Max(0,amount-held);if(actor.Money<additional)throw new InvalidOperationException("Недостаточно свободных денег для ставки");
            actor.Money-=additional;lot.Escrows[actor.CharacterId]=Math.Max(held,amount);
        }
        private static S3AuctionResult Complete(S3AuctionState state,IDictionary<Guid,ExpeditionState> characters,S3AuctionLot lot,Guid winner,int price,S3AuctionOutcome outcome,long settledAt,Guid operation,int listingRefund)
        {
            if(lot.Status!=S3AuctionStatus.Active||lot.EscrowsReleased)throw new InvalidOperationException("Лот уже завершён");
            bool sold=outcome==S3AuctionOutcome.Sold;if(sold&&(winner==Guid.Empty||price<1||!lot.Escrows.TryGetValue(winner,out var winnerHeld)||winnerHeld<price))throw new InvalidDataException("S3_AUCTION_WINNER_ESCROW");
            int saleFee=sold?S3Money.Fee(price,lot.SavedSaleFeePercent):0;
            var credits=new Dictionary<Guid,int>();foreach(var escrow in lot.Escrows){int refund=escrow.Value-(sold&&escrow.Key==winner?price:0);if(refund>0)credits[escrow.Key]=refund;}
            int sellerCredit=checked((sold?price-saleFee:0)+listingRefund);if(sellerCredit>0)credits[lot.SellerId]=credits.TryGetValue(lot.SellerId,out var old)?checked(old+sellerCredit):sellerCredit;
            // Возврат не блокирует запуск мира и не уничтожается на границе Int32 кошелька.
            foreach(var credit in credits){var character=S3Money.Character(characters,credit.Key);long room=int.MaxValue-(long)character.Money;long deferred=Math.Max(0,credit.Value-room);_=checked((state.PendingCredits.TryGetValue(credit.Key,out var held)?held:0)+deferred);}
            foreach(var credit in credits){var character=characters[credit.Key];int paid=(int)Math.Min(credit.Value,int.MaxValue-(long)character.Money);character.Money=checked(character.Money+paid);long deferred=credit.Value-(long)paid;if(deferred>0)state.PendingCredits[credit.Key]=checked((state.PendingCredits.TryGetValue(credit.Key,out var held)?held:0)+deferred);}
            lot.WinnerId=sold?winner:Guid.Empty;lot.FinalPrice=sold?price:0;lot.SaleFee=saleFee;lot.Outcome=outcome;lot.Status=S3AuctionStatus.Pending;lot.EscrowsReleased=true;lot.RecipientId=sold?winner:lot.SellerId;lot.SettledUnixSeconds=settledAt;lot.StorageStartedUnixSeconds=settledAt;lot.SettlementOperationId=operation;lot.Version=checked(lot.Version+1);
            var changed=new HashSet<Guid>(credits.Keys);foreach(var escrow in lot.Escrows)changed.Add(escrow.Key);changed.Add(lot.SellerId);
            return Result(operation,lot,sold?"Лот продан; выручка и возвраты начислены, вещь ожидает выдачи":"Лот завершён; вещь ожидает возврата продавцу",sold?price:0,saleFee,changed);
        }
        public static int CollectMoney(S3AuctionState state,IDictionary<Guid,ExpeditionState> characters,Guid actor)
        {
            state.Validate();var character=S3Money.Character(characters,actor);
            if(!state.PendingCredits.TryGetValue(actor,out var owed))return 0;
            int amount=(int)Math.Min(owed,int.MaxValue-(long)character.Money);
            if(amount==0)return 0;
            character.Money=checked(character.Money+amount);owed-=amount;
            if(owed==0)state.PendingCredits.Remove(actor);else state.PendingCredits[actor]=owed;
            return amount;
        }
        private static void Delete(S3AuctionLot lot,ISet<Guid> changed)
        {lot.Item=null;lot.Status=S3AuctionStatus.Deleted;lot.Version=checked(lot.Version+1);changed.Add(lot.Id);}
        private static S3AuctionLot Lot(S3AuctionState state,Guid id)=>state.Lots.SingleOrDefault(l=>l.Id==id)??throw new InvalidOperationException("Лот не найден на этом сервере");
        private static void Version(S3AuctionLot lot,long expected){if(expected<1||lot.Version!=expected)throw new InvalidOperationException("Версия лота изменилась; обновите окно аукциона");}
        private static S3AuctionLot Active(S3AuctionState state,Guid id,long expected,long now)
        {var lot=Lot(state,id);Version(lot,expected);if(lot.Status!=S3AuctionStatus.Active||now>=lot.EndsUnixSeconds)throw new InvalidOperationException("Лот уже завершён или срок истёк");return lot;}
        private static void RequireSettled(S3AuctionState state,long now)
        {if(state.Lots.Any(l=>l.Status==S3AuctionStatus.Active&&l.EndsUnixSeconds<=now))throw new InvalidOperationException("Перед новыми операциями требуется завершить просроченные лоты");}
        private static S3AuctionResult Result(Guid operation,S3AuctionLot lot,string message,int amount,int fee,IEnumerable<Guid> characters)
        {return new S3AuctionResult{OperationId=operation,LotId=lot.Id,Version=lot.Version,Message=message,Amount=amount,Fee=fee,ChangedCharacters=characters.Distinct().OrderBy(x=>x).ToList(),ChangedLots=new List<Guid>{lot.Id}};}
    }
}
