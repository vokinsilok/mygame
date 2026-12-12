using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.S1
{
    public enum S3StorageBunkerKind { Personal, Faction, Squad }
    public enum S3StorageEquipmentKind { Cupboard, Trader, QuestOperator, Auction, RepairTable, Guide }
    public enum S3StorageContainerKind { Personal, Warehouse, Cupboard }
    public enum S3StorageAccessKind { PersonalStorage, Warehouse, Entrance, Guide }
    public enum S3StorageAction
    {
        BuyPersonalBunker, RenewRent, UpgradeBunker, EnterBunker, ExitBunker,
        BuyEquipment, RenewEquipment, PlaceEquipment, RemoveEquipment, ExpandCupboard,
        DepositPersonal, WithdrawPersonal, DepositWarehouse, WithdrawWarehouse,
        DepositCupboard, WithdrawCupboard, Travel
    }
    [Serializable] public sealed class S3StoragePoint
    {
        public float X,Y,Z;
        public S3StoragePoint Copy()=>(S3StoragePoint)MemberwiseClone();
    }
    [Serializable] public sealed class S3StorageAccessPoint
    {
        public string Id="";
        public S3StorageAccessKind Kind;
        public Guid GroupId;
        public S3StoragePoint Position=new S3StoragePoint();
        public float Radius=3;
        public bool InsideBunker;
    }
    [Serializable] public sealed class S3StorageEntrance
    {
        public string Id="";
        public S3StoragePoint Outside=new S3StoragePoint(), Interior=new S3StoragePoint();
        public List<S3StoragePoint> EquipmentSlots=new List<S3StoragePoint>();
        public float Radius=3;
    }
    [Serializable] public sealed class S3StorageEquipmentOffer
    {
        public S3StorageEquipmentKind Kind;
        public int PermanentPrice, LeasePrice, RequiredGroupLevel=1;
        public long LeasePeriodSeconds=604800;
        public int CapacityGrams;
    }
    [Serializable] public sealed class S3StorageTravelClause
    {
        // Все условия одного clause — AND; список альтернатив маршрута — OR.
        public int MinimumLevel=1;
        public string ReputationId="", RequiredQuest="", RequiredPlace="";
        public int MinimumReputation;
    }
    [Serializable] public sealed class S3StorageDestination
    {
        public string Id="";
        public S3StoragePoint Position=new S3StoragePoint();
        public bool Enabled=true;
    }
    [Serializable] public sealed class S3StorageRoute
    {
        public string Id="";
        public List<string> SourceIds=new List<string>();
        public List<S3StorageDestination> Destinations=new List<S3StorageDestination>();
        public List<S3StorageTravelClause> Alternatives=new List<S3StorageTravelClause>();
        public bool Enabled=true, PriceByDistance;
        public int FixedPrice=200;
        public decimal BasePrice=50, PricePerMeter=.1m;
    }
    [Serializable] public sealed class S3StorageTravelReservation
    {
        // Создаётся только сервером после проверки геометрии/занятости; клиент не присылает это поле.
        public Guid ActorId, OperationId;
        public string RouteId="", DestinationId="";
        public long ExpiresUnixSeconds;
    }
    [Serializable] public sealed class S3StorageSettings
    {
        public Guid ServerId;
        public S3SocietySettings Society;
        public int PersonalStorageCapacityGrams=500000, MaximumContainerItems=1024, PersonalBunkerPrice=5000;
        public int PersonalRentPrice=500, SquadRentPrice=1000, FactionRentPrice=2000;
        public long RentPeriodSeconds=604800, EvictionWarningSeconds=30, CombatPeriodSeconds=120;
        public int CupboardExpansionGrams=50000, CupboardExpansionPrice=1000, CupboardMaximumGrams=300000;
        public int[] RoomSlots={4,8,12}, RoomGroupLevels={1,3,6}, RoomUpgradePrices={10000,30000};
        public float EquipmentAccessRadius=3, NlrRadius=300;
        public string SharedEntranceId="shared";
        public List<S3StorageAccessPoint> AccessPoints=new List<S3StorageAccessPoint>();
        public List<S3StorageEntrance> Entrances=new List<S3StorageEntrance>();
        public List<S3StorageEquipmentOffer> EquipmentOffers=new List<S3StorageEquipmentOffer>
        {
            new S3StorageEquipmentOffer{Kind=S3StorageEquipmentKind.Cupboard,PermanentPrice=2000,LeasePrice=200,CapacityGrams=100000},
            new S3StorageEquipmentOffer{Kind=S3StorageEquipmentKind.Trader,PermanentPrice=5000,LeasePrice=1000},
            new S3StorageEquipmentOffer{Kind=S3StorageEquipmentKind.QuestOperator,PermanentPrice=5000,LeasePrice=1000},
            new S3StorageEquipmentOffer{Kind=S3StorageEquipmentKind.Auction,PermanentPrice=5000,LeasePrice=1000},
            new S3StorageEquipmentOffer{Kind=S3StorageEquipmentKind.RepairTable,PermanentPrice=5000,LeasePrice=1000},
            new S3StorageEquipmentOffer{Kind=S3StorageEquipmentKind.Guide,PermanentPrice=5000,LeasePrice=1000}
        };
        public List<S3StorageRoute> Routes=new List<S3StorageRoute>();
        public Dictionary<Guid,S3StorageTravelReservation> TravelReservations=new Dictionary<Guid,S3StorageTravelReservation>();
        public Dictionary<Guid,S3StoragePoint> SafeExits=new Dictionary<Guid,S3StoragePoint>();
        public void Validate()
        {
            if(ServerId==Guid.Empty||Society==null||Society.ServerId!=ServerId||PersonalStorageCapacityGrams<0||MaximumContainerItems<1||PersonalBunkerPrice<0||PersonalRentPrice<0||SquadRentPrice<0||FactionRentPrice<0||RentPeriodSeconds<=0||EvictionWarningSeconds<0||CombatPeriodSeconds<=0||CupboardExpansionGrams<=0||CupboardExpansionPrice<0||CupboardMaximumGrams<0||RoomSlots==null||RoomGroupLevels==null||RoomUpgradePrices==null||RoomSlots.Length!=3||RoomGroupLevels.Length!=3||RoomUpgradePrices.Length!=2||RoomSlots.Any(x=>x<=0)||RoomGroupLevels.Any(x=>x<=0)||RoomUpgradePrices.Any(x=>x<0)||RoomSlots[0]>RoomSlots[1]||RoomSlots[1]>RoomSlots[2]||!PositiveFinite(EquipmentAccessRadius)||!PositiveFinite(NlrRadius))
                S3SocietyRules.Fail("STORAGE_SETTINGS","Некорректный профиль хранилищ");
            Society.Validate();
            if(AccessPoints==null||Entrances==null||EquipmentOffers==null||Routes==null||TravelReservations==null||SafeExits==null||AccessPoints.Any(x=>x==null)||Entrances.Any(x=>x==null)||EquipmentOffers.Any(x=>x==null)||Routes.Any(x=>x==null))S3SocietyRules.Fail("STORAGE_SETTINGS","Не определён каталог точек или услуг");
            if(AccessPoints.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=AccessPoints.Count||Entrances.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=Entrances.Count||EquipmentOffers.Select(x=>x.Kind).Distinct().Count()!=EquipmentOffers.Count||Routes.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=Routes.Count)S3SocietyRules.Fail("STORAGE_SETTINGS","Повтор ID каталога");
            foreach(var p in AccessPoints){Id(p.Id);Point(p.Position);if(!PositiveFinite(p.Radius)||!Enum.IsDefined(typeof(S3StorageAccessKind),p.Kind))S3SocietyRules.Fail("STORAGE_SETTINGS","Некорректная физическая точка");}
            foreach(var e in Entrances){Id(e.Id);Point(e.Outside);Point(e.Interior);if(!PositiveFinite(e.Radius)||e.EquipmentSlots==null)S3SocietyRules.Fail("STORAGE_SETTINGS","Некорректный вход");foreach(var p in e.EquipmentSlots)Point(p);}
            foreach(var offer in EquipmentOffers)if(!Enum.IsDefined(typeof(S3StorageEquipmentKind),offer.Kind)||offer.PermanentPrice<0||offer.LeasePrice<0||offer.LeasePeriodSeconds<=0||offer.CapacityGrams<0||offer.RequiredGroupLevel<1)S3SocietyRules.Fail("STORAGE_SETTINGS","Некорректная цена/срок/уровень оснащения");
            foreach(var route in Routes)
            {
                Id(route.Id);if(route.SourceIds==null||route.Destinations==null||route.Alternatives==null||route.FixedPrice<=0||route.BasePrice<0||route.PricePerMeter<0||route.PriceByDistance&&route.BasePrice<=0)S3SocietyRules.Fail("STORAGE_SETTINGS","Некорректный маршрут");
                if(route.Destinations.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=route.Destinations.Count)S3SocietyRules.Fail("STORAGE_SETTINGS","Повтор назначения маршрута");
                foreach(var destination in route.Destinations){Id(destination.Id);Point(destination.Position);}
                foreach(var clause in route.Alternatives)if(clause==null||clause.MinimumLevel<1||clause.MinimumReputation< -1000||clause.MinimumReputation>1000)S3SocietyRules.Fail("STORAGE_SETTINGS","Некорректные условия маршрута");
            }
        }
        internal static void Point(S3StoragePoint point){if(point==null)S3SocietyRules.Fail("POINT","Отсутствует подготовленная точка");ExpeditionState.Point(point.X,point.Y,point.Z);}
        static bool PositiveFinite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value)&&value>0;
        static void Id(string value){if(string.IsNullOrWhiteSpace(value)||value.Length>100)S3SocietyRules.Fail("CONTENT_ID","Некорректный ID контента");}
    }
    [Serializable] public sealed class S3StorageItem
    {
        public Guid Id, ParentId;
        public S1ItemTemplate Template;
        public S1ItemSlot Slot;
        public int Quantity, WaterMl;
        public string Origin="";
        public float ChargeSeconds,H,M;
        public bool Contaminated;
        public S3BoltState BoltState;
        public S3ChamberState ChamberState;
        internal static S3StorageItem From(S1InventoryItem i)=>new S3StorageItem{Id=i.Id,ParentId=i.ParentId,Template=i.Template,Slot=i.Slot,Quantity=i.Quantity,WaterMl=i.WaterMl,Origin=i.Origin,ChargeSeconds=i.ChargeSeconds,H=i.H,M=i.M,Contaminated=i.Contaminated,BoltState=i.BoltState,ChamberState=i.ChamberState};
        internal S1InventoryItem ToItem()=>new S1InventoryItem{Id=Id,ParentId=ParentId,Template=Template,Slot=Slot,Quantity=Quantity,WaterMl=WaterMl,Origin=Origin,ChargeSeconds=ChargeSeconds,H=H,M=M,Contaminated=Contaminated,BoltState=BoltState,ChamberState=ChamberState};
    }
    [Serializable] public sealed class S3StorageContainer
    {
        public Guid Id, OwnerId;
        public S3StorageContainerKind Kind;
        public int CapacityGrams;
        public List<S3StorageItem> Items=new List<S3StorageItem>();
    }
    [Serializable] public sealed class S3StorageBunker
    {
        public Guid Id, OwnerId;
        public S3StorageBunkerKind Kind;
        public string EntranceId="";
        public int Level=1, RentPrice;
        public S3StoragePoint InteriorOrigin=new S3StoragePoint();
        public long PaidUntilUnixSeconds, RentPeriodSeconds=604800, Debt;
        public bool DebtRecorded, Closed;
        public List<Guid> ProductionOperations=new List<Guid>(), RepairOperations=new List<Guid>();
    }
    [Serializable] public sealed class S3StorageEquipment
    {
        public Guid Id, OwnerId, BunkerId;
        public S3StorageEquipmentKind Kind;
        public bool Permanent, PlacementOwnerLeft;
        public long PaidUntilUnixSeconds;
        public int Slot=-1, Expansions;
        public S3StoragePoint Position=new S3StoragePoint();
    }
    [Serializable] public sealed class S3StorageVisit
    {
        public Guid CharacterId, BunkerId;
        public S3StoragePoint Outside=new S3StoragePoint();
        public long InvalidSinceUnixSeconds;
    }
    [Serializable] public sealed class S3StorageCombat
    {
        public Guid CharacterId;
        public long LastCombatUnixSeconds, BlockedUntilUnixSeconds;
    }
    [Serializable] public sealed class S3StorageAudit
    {
        public Guid ActorId, OperationId, ObjectId, ItemId;
        public long UnixSeconds, Amount;
        public string Reason="";
    }
    [Serializable] public sealed class S3StorageState
    {
        public int Format=1;
        public Guid ServerId;
        public int NextInteriorIndex;
        public List<S3StorageBunker> Bunkers=new List<S3StorageBunker>();
        public List<S3StorageEquipment> Equipment=new List<S3StorageEquipment>();
        public List<S3StorageContainer> Containers=new List<S3StorageContainer>();
        public List<S3StorageVisit> Visits=new List<S3StorageVisit>();
        public List<S3StorageCombat> Combat=new List<S3StorageCombat>();
        public List<S3StorageAudit> Audit=new List<S3StorageAudit>();
    }
    [Serializable] public sealed class S3StorageCommand
    {
        public S3StorageAction Action;
        public Guid BunkerId, EquipmentId, ItemId;
        public S3StorageEquipmentKind EquipmentKind;
        public string PointId="", RouteId="", DestinationId="";
        public bool Permanent;
        public int Slot;
    }
    [Serializable] public sealed class S3StorageResult
    {
        public Guid EntityId;
        public string Message="";
        public long PaidUntilUnixSeconds, Debt;
        public int Charged;
        public bool Teleported;
        public S3StoragePoint Position;
    }
    [Serializable] public sealed class S3StorageEviction
    {
        public Guid CharacterId, BunkerId;
        public long EvictAtUnixSeconds;
        public bool Evicted, NeedsSafeExit;
        public S3StoragePoint Position;
    }

    public static class S3StorageRules
    {
        public static S3StorageState CreateState(Guid serverId)
        {
            if(serverId==Guid.Empty)Fail("WORLD","Не задан мир");return new S3StorageState{ServerId=serverId};
        }
        public static S3StorageSettings CreateDefaultSettings(Guid serverId,S3SocietySettings society)
        {
            var settings=new S3StorageSettings{ServerId=serverId,Society=society};
            settings.AccessPoints.AddRange(new[]{
                new S3StorageAccessPoint{Id="storage-main",Kind=S3StorageAccessKind.PersonalStorage,Position=new S3StoragePoint{X=4,Z=6}},
                new S3StorageAccessPoint{Id="storage-road",Kind=S3StorageAccessKind.PersonalStorage,Position=new S3StoragePoint{X=4,Z=180}},
                new S3StorageAccessPoint{Id="storage-backup",Kind=S3StorageAccessKind.PersonalStorage,Position=new S3StoragePoint{X=4,Z=380}},
                new S3StorageAccessPoint{Id="shared",Kind=S3StorageAccessKind.Entrance,Position=new S3StoragePoint{X=-6,Z=6}},
                new S3StorageAccessPoint{Id="faction",Kind=S3StorageAccessKind.Entrance,Position=new S3StoragePoint{X=-10,Z=6}},
                new S3StorageAccessPoint{Id="guide-main",Kind=S3StorageAccessKind.Guide,Position=new S3StoragePoint{X=8,Z=6}},
                new S3StorageAccessPoint{Id="guide-backup",Kind=S3StorageAccessKind.Guide,Position=new S3StoragePoint{X=8,Z=380}},
                new S3StorageAccessPoint{Id="bunker-guide",Kind=S3StorageAccessKind.Guide,InsideBunker=true,Position=new S3StoragePoint{Z=6},Radius=12},
                new S3StorageAccessPoint{Id="warehouse-bunker",Kind=S3StorageAccessKind.Warehouse,InsideBunker=true,Position=new S3StoragePoint{X=-6,Z=3}}
            });
            foreach(var id in new[]{"shared","faction"})
            {
                var entrance=new S3StorageEntrance{Id=id,Outside=settings.AccessPoints.Single(x=>x.Id==id).Position.Copy()};
                for(int i=0;i<12;i++)entrance.EquipmentSlots.Add(new S3StoragePoint{X=-4+3*(i%4),Z=6+3*(i/4)});settings.Entrances.Add(entrance);
            }
            var main=new S3StorageDestination{Id="main",Position=new S3StoragePoint{Z=6}};
            var backup=new S3StorageDestination{Id="backup",Position=new S3StoragePoint{Z=380}};
            settings.Routes.Add(new S3StorageRoute{Id="camp-road",SourceIds=new List<string>{"guide-main"},Destinations=new List<S3StorageDestination>{backup}});
            settings.Routes.Add(new S3StorageRoute{Id="road-camp",SourceIds=new List<string>{"guide-backup"},Destinations=new List<S3StorageDestination>{main}});
            settings.Routes.Add(new S3StorageRoute{Id="bunker-main",SourceIds=new List<string>{"bunker-guide"},Destinations=new List<S3StorageDestination>{main}});
            settings.Routes.Add(new S3StorageRoute{Id="bunker-backup",SourceIds=new List<string>{"bunker-guide"},Destinations=new List<S3StorageDestination>{backup}});
            settings.Validate();return settings;
        }
        public static S3StoragePoint InteriorPoint(S3StorageBunker bunker,S3StoragePoint local)
        {return new S3StoragePoint{X=bunker.InteriorOrigin.X+local.X,Y=bunker.InteriorOrigin.Y+local.Y,Z=bunker.InteriorOrigin.Z+local.Z};}
        static S3StoragePoint AllocateInterior(S3StorageState state)
        {
            if(state.NextInteriorIndex<0||state.NextInteriorIndex>=1500)Fail("INTERIOR_LIMIT","Достигнут лимит подготовленных экземпляров помещений");
            var point=new S3StoragePoint{X=1000+64*state.NextInteriorIndex};state.NextInteriorIndex++;return point;
        }
        public static S3StorageResult Apply(S3SocietyState society,S3StorageState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,S3StorageCommand command,S3StorageSettings settings)
        {
            Check(society,state,actor,operation,now,settings);var character=S3SocietyRules.Character(characters,actor);S3SocietyRules.Eligibility(settings.Society,actor);
            if(command==null)throw new ArgumentNullException(nameof(command));RefreshCalendar(state,now,settings);var result=new S3StorageResult{Message="Операция сохранена"};
            S3StorageBunker bunker=null;S3StorageEquipment equipment=null;
            switch(command.Action)
            {
                case S3StorageAction.BuyPersonalBunker:
                    if(state.Bunkers.Any(x=>x.Kind==S3StorageBunkerKind.Personal&&x.OwnerId==actor))Fail("BUNKER_EXISTS","Личный бункер уже приобретён");
                    Access(settings,command.PointId,S3StorageAccessKind.Entrance,character);var entrance=Entrance(settings,command.PointId);
                    if(entrance.Id!=settings.SharedEntranceId)Fail("ENTRANCE","Личное помещение приобретается у общего входа");Pay(character,settings.PersonalBunkerPrice);
                    bunker=new S3StorageBunker{Id=operation,OwnerId=actor,Kind=S3StorageBunkerKind.Personal,EntranceId=entrance.Id,InteriorOrigin=AllocateInterior(state),RentPrice=settings.PersonalRentPrice,RentPeriodSeconds=settings.RentPeriodSeconds,PaidUntilUnixSeconds=checked(now+settings.RentPeriodSeconds)};state.Bunkers.Add(bunker);result.Charged=settings.PersonalBunkerPrice;break;
                case S3StorageAction.RenewRent:
                    bunker=Bunker(state,command.BunkerId);RentPermission(society,bunker,actor);long rent=checked(bunker.Debt+bunker.RentPrice);if(rent>int.MaxValue)Fail("RENT_AMOUNT","Сумма аренды превышает допустимую");
                    if(bunker.Kind==S3StorageBunkerKind.Faction)
                    {if(rent>0)S3SocietyRules.SpendTreasury(society,bunker.OwnerId,actor,rent,operation,now,"bunker-rent",settings.Society);}
                    else Pay(character,(int)rent);
                    bunker.PaidUntilUnixSeconds=checked((bunker.DebtRecorded?now:Math.Max(now,bunker.PaidUntilUnixSeconds))+settings.RentPeriodSeconds);bunker.Debt=0;bunker.DebtRecorded=false;result.Charged=(int)rent;break;
                case S3StorageAction.UpgradeBunker:
                    bunker=Bunker(state,command.BunkerId);RequireInside(society,state,bunker,character,now,settings);
                    if(bunker.Level>=3)Fail("ROOM_LEVEL","Максимальный уровень помещения");RequireRoomGroupLevel(society,bunker,bunker.Level+1,settings);
                    int upgrade=settings.RoomUpgradePrices[bunker.Level-1];Pay(character,upgrade);bunker.Level++;result.Charged=upgrade;break;
                case S3StorageAction.EnterBunker:
                    bunker=Bunker(state,command.BunkerId);if(state.Visits.Any(x=>x.CharacterId==actor))Fail("VISIT","Посещение уже открыто");
                    if(!CanEnter(society,state,bunker,actor,now))Fail("BUNKER_ACCESS","Нет доступа к текущему помещению");
                    if(command.PointId!=bunker.EntranceId)Fail("ENTRANCE","Вход другого помещения");Access(settings,command.PointId,S3StorageAccessKind.Entrance,character);var definition=Entrance(settings,bunker.EntranceId);
                    var interior=InteriorPoint(bunker,definition.Interior);if(!SafeFor(character,interior,now,settings.NlrRadius))Fail("NLR","Вход попадает в NLR");
                    state.Visits.Add(new S3StorageVisit{CharacterId=actor,BunkerId=bunker.Id,Outside=definition.Outside.Copy()});Move(character,interior);result.Teleported=true;result.Position=interior.Copy();break;
                case S3StorageAction.ExitBunker:
                    S3SocietyRules.Conscious(character);var visit=state.Visits.SingleOrDefault(x=>x.CharacterId==actor);if(visit==null)Fail("VISIT","Персонаж не находится в бункере");bunker=Bunker(state,visit.BunkerId,true);
                    var exitDefinition=Entrance(settings,bunker.EntranceId);Near(character,InteriorPoint(bunker,exitDefinition.Interior),exitDefinition.Radius);var exit=SafeExit(settings,character,now);Move(character,exit);state.Visits.Remove(visit);result.Teleported=true;result.Position=exit.Copy();break;
                case S3StorageAction.BuyEquipment:
                    var offer=Offer(settings,command.EquipmentKind);int price=command.Permanent?offer.PermanentPrice:offer.LeasePrice;Pay(character,price);
                    if(state.Equipment.Any(x=>x.Id==operation))Fail("EQUIPMENT_ID","ID покупки уже существует");equipment=new S3StorageEquipment{Id=operation,OwnerId=actor,Kind=offer.Kind,Permanent=command.Permanent,PaidUntilUnixSeconds=command.Permanent?0:checked(now+offer.LeasePeriodSeconds)};state.Equipment.Add(equipment);
                    if(equipment.Kind==S3StorageEquipmentKind.Cupboard)state.Containers.Add(new S3StorageContainer{Id=equipment.Id,OwnerId=actor,Kind=S3StorageContainerKind.Cupboard,CapacityGrams=offer.CapacityGrams});result.Charged=price;break;
                case S3StorageAction.RenewEquipment:
                    equipment=Equipment(state,command.EquipmentId);Owner(equipment,actor);if(equipment.Permanent)Fail("PERMANENT","Постоянная покупка не требует продления");var renewal=Offer(settings,equipment.Kind);Pay(character,renewal.LeasePrice);equipment.PaidUntilUnixSeconds=checked(Math.Max(now,equipment.PaidUntilUnixSeconds)+renewal.LeasePeriodSeconds);result.Charged=renewal.LeasePrice;break;
                case S3StorageAction.PlaceEquipment:
                    equipment=Equipment(state,command.EquipmentId);Owner(equipment,actor);bunker=Bunker(state,command.BunkerId);RequireInside(society,state,bunker,character,now,settings);
                    if(equipment.BunkerId!=Guid.Empty)RequireRemoval(society,state,equipment,actor,now,settings);
                    if(equipment.Kind==S3StorageEquipmentKind.Cupboard&&Container(state,equipment.Id).Items.Count!=0)Fail("CUPBOARD_NOT_EMPTY","Для переноса шкаф должен быть пуст");
                    if(!LeaseActive(equipment,now))Fail("EQUIPMENT_EXPIRED","Срок оснащения истёк");RequireRoomGroupLevel(society,bunker,bunker.Level,settings);RequireOfferLevel(society,bunker,equipment.Kind,settings);
                    var room=Entrance(settings,bunker.EntranceId);if(command.Slot<0||command.Slot>=settings.RoomSlots[bunker.Level-1]||command.Slot>=room.EquipmentSlots.Count)Fail("EQUIPMENT_SLOT","Место не подготовлено либо не открыто");
                    if(state.Equipment.Any(x=>x.Id!=equipment.Id&&x.BunkerId==bunker.Id&&x.Slot==command.Slot))Fail("EQUIPMENT_SLOT","Место оснащения занято");
                    equipment.BunkerId=bunker.Id;equipment.Slot=command.Slot;equipment.Position=InteriorPoint(bunker,room.EquipmentSlots[command.Slot]);equipment.PlacementOwnerLeft=false;break;
                case S3StorageAction.RemoveEquipment:
                    equipment=Equipment(state,command.EquipmentId);Owner(equipment,actor);RequireRemoval(society,state,equipment,actor,now,settings);Unplace(equipment);break;
                case S3StorageAction.ExpandCupboard:
                    equipment=Equipment(state,command.EquipmentId);Owner(equipment,actor);if(equipment.Kind!=S3StorageEquipmentKind.Cupboard)Fail("CUPBOARD","Это не шкаф");
                    if(equipment.BunkerId!=Guid.Empty)RequireInside(society,state,Bunker(state,equipment.BunkerId),character,now,settings);
                    int capacity=CupboardCapacity(equipment,settings);if(capacity>=settings.CupboardMaximumGrams||capacity>settings.CupboardMaximumGrams-settings.CupboardExpansionGrams)Fail("CAPACITY","Максимальная вместимость шкафа");
                    Pay(character,settings.CupboardExpansionPrice);equipment.Expansions++;Container(state,equipment.Id).CapacityGrams=CupboardCapacity(equipment,settings);result.Charged=settings.CupboardExpansionPrice;break;
                case S3StorageAction.DepositPersonal:
                case S3StorageAction.WithdrawPersonal:
                    var personalPoint=Access(settings,command.PointId,S3StorageAccessKind.PersonalStorage,character,state);RequirePointContext(society,state,personalPoint,character,now);
                    var personal=PersonalContainer(state,actor,settings);Transfer(state,characters,character,personal,command.ItemId,command.Action==S3StorageAction.DepositPersonal,settings);result.EntityId=personal.Id;break;
                case S3StorageAction.DepositWarehouse:
                case S3StorageAction.WithdrawWarehouse:
                    var group=S3SocietyRules.Membership(society,actor);if(group==null||group.Kind!=S3SocietyKind.Faction)Fail("WAREHOUSE","Обычный склад доступен только группировке");S3SocietyRules.RequirePermission(group,actor,S3SocietyPermission.Warehouse);
                    var point=Access(settings,command.PointId,S3StorageAccessKind.Warehouse,character,state);RequirePointContext(society,state,point,character,now);if(point.InsideBunker){bunker=GroupBunker(state,group.Id);RequireInside(society,state,bunker,character,now,settings);}else if(point.GroupId!=group.Id)Fail("WAREHOUSE","Это склад другой группировки");
                    var warehouse=state.Containers.SingleOrDefault(x=>x.Kind==S3StorageContainerKind.Warehouse&&x.OwnerId==group.Id);if(warehouse==null)Fail("WAREHOUSE","Склад не создан");warehouse.CapacityGrams=settings.Society.GroupWarehouseGrams;
                    Transfer(state,characters,character,warehouse,command.ItemId,command.Action==S3StorageAction.DepositWarehouse,settings);result.EntityId=warehouse.Id;break;
                case S3StorageAction.DepositCupboard:
                case S3StorageAction.WithdrawCupboard:
                    equipment=Equipment(state,command.EquipmentId);if(equipment.Kind!=S3StorageEquipmentKind.Cupboard||equipment.BunkerId==Guid.Empty)Fail("CUPBOARD","Шкаф не размещён");
                    bunker=Bunker(state,equipment.BunkerId);RequireInside(society,state,bunker,character,now,settings);Near(character,equipment.Position,settings.EquipmentAccessRadius);
                    bool adding=command.Action==S3StorageAction.DepositCupboard;if(adding&&!ServiceAvailable(society,state,equipment,actor,now,settings))Fail("CUPBOARD_READ_ONLY","Шкаф доступен только для изъятия");
                    var cupboard=Container(state,equipment.Id);cupboard.CapacityGrams=CupboardCapacity(equipment,settings);Transfer(state,characters,character,cupboard,command.ItemId,adding,settings);break;
                case S3StorageAction.Travel:
                    Travel(society,state,character,actor,operation,now,command,settings,result);break;
                default:throw new ArgumentOutOfRangeException(nameof(command.Action));
            }
            if(bunker!=null){result.EntityId=bunker.Id;result.PaidUntilUnixSeconds=bunker.PaidUntilUnixSeconds;result.Debt=bunker.Debt;}
            if(equipment!=null){result.EntityId=equipment.Id;result.PaidUntilUnixSeconds=equipment.PaidUntilUnixSeconds;}
            state.Audit.Add(new S3StorageAudit{ActorId=actor,OperationId=operation,ObjectId=result.EntityId,ItemId=command.ItemId,UnixSeconds=now,Amount=result.Charged,Reason=command.Action.ToString()});return result;
        }
        public static bool CanEnter(S3SocietyState society,S3StorageState state,S3StorageBunker bunker,Guid actor,long now)
        {
            if(bunker==null||bunker.Closed||bunker.RentPrice>0&&(bunker.DebtRecorded||now>=bunker.PaidUntilUnixSeconds))return false;
            if(bunker.Kind==S3StorageBunkerKind.Personal)return bunker.OwnerId==actor;
            var group=S3SocietyRules.Membership(society,actor);return group!=null&&group.Id==bunker.OwnerId;
        }
        public static bool ServiceAvailable(S3SocietyState society,S3StorageState state,S3StorageEquipment equipment,Guid actor,long now,S3StorageSettings settings)
        {
            if(equipment==null||equipment.BunkerId==Guid.Empty||!LeaseActive(equipment,now)||equipment.PlacementOwnerLeft)return false;
            var bunker=state.Bunkers.SingleOrDefault(x=>x.Id==equipment.BunkerId);if(!CanEnter(society,state,bunker,actor,now))return false;
            if(!CanEnterMembership(society,bunker,equipment.OwnerId))return false;
            int level=bunker.Kind==S3StorageBunkerKind.Personal?10:S3SocietyRules.Level(S3SocietyRules.RequireGroup(society,bunker.OwnerId),settings.Society);
            return level>=settings.RoomGroupLevels[bunker.Level-1]&&level>=Offer(settings,equipment.Kind).RequiredGroupLevel;
        }
        public static void RefreshCalendar(S3StorageState state,long now,S3StorageSettings settings)
        {
            foreach(var bunker in state.Bunkers.Where(x=>!x.Closed))
            {
                // Сначала фиксируем старую ставку: offline/restart/live edit не переписывает долг.
                if(bunker.RentPrice>0&&now>=bunker.PaidUntilUnixSeconds&&!bunker.DebtRecorded)
                {bunker.Debt=bunker.RentPrice;bunker.DebtRecorded=true;}
                int newPrice=RentPrice(bunker.Kind,settings);
                if(bunker.RentPrice==0&&newPrice>0&&!bunker.DebtRecorded)bunker.PaidUntilUnixSeconds=Math.Max(bunker.PaidUntilUnixSeconds,checked(now+settings.RentPeriodSeconds));
                bunker.RentPrice=newPrice;bunker.RentPeriodSeconds=settings.RentPeriodSeconds;
            }
            foreach(var equipment in state.Equipment.Where(x=>x.Kind==S3StorageEquipmentKind.Cupboard))Container(state,equipment.Id).CapacityGrams=CupboardCapacity(equipment,settings);
            foreach(var container in state.Containers.Where(x=>x.Kind==S3StorageContainerKind.Personal))container.CapacityGrams=settings.PersonalStorageCapacityGrams;
            foreach(var container in state.Containers.Where(x=>x.Kind==S3StorageContainerKind.Warehouse))container.CapacityGrams=settings.Society.GroupWarehouseGrams;
        }
        public static List<S3StorageEviction> EnforceAccess(S3SocietyState society,S3StorageState state,IDictionary<Guid,ExpeditionState> characters,long now,S3StorageSettings settings)
        {
            if(state.ServerId!=settings.ServerId||society.ServerId!=settings.ServerId)Fail("WORLD","Другой мир");RefreshCalendar(state,now,settings);var result=new List<S3StorageEviction>();
            foreach(var visit in state.Visits.ToArray())
            {
                var bunker=Bunker(state,visit.BunkerId,true);if(CanEnter(society,state,bunker,visit.CharacterId,now)){visit.InvalidSinceUnixSeconds=0;continue;}
                if(visit.InvalidSinceUnixSeconds==0)visit.InvalidSinceUnixSeconds=now;
                var notice=new S3StorageEviction{CharacterId=visit.CharacterId,BunkerId=bunker.Id,EvictAtUnixSeconds=checked(visit.InvalidSinceUnixSeconds+settings.EvictionWarningSeconds)};result.Add(notice);
                if(now<notice.EvictAtUnixSeconds)continue;
                ExpeditionState character;S3StoragePoint safe;
                if(!characters.TryGetValue(visit.CharacterId,out character)||!settings.SafeExits.TryGetValue(visit.CharacterId,out safe)||!SafeFor(character,safe,now,settings.NlrRadius)){notice.NeedsSafeExit=true;continue;}
                Move(character,safe);state.Visits.Remove(visit);notice.Evicted=true;notice.Position=safe.Copy();
            }
            return result;
        }
        public static void RecordCombat(S3StorageState state,Guid actor,long now,long periodSeconds=120)
        {
            if(actor==Guid.Empty||now<=0||periodSeconds<=0)Fail("COMBAT_EVENT","Некорректное боевое событие");var record=state.Combat.SingleOrDefault(x=>x.CharacterId==actor);
            if(record==null){record=new S3StorageCombat{CharacterId=actor};state.Combat.Add(record);}record.LastCombatUnixSeconds=Math.Max(record.LastCombatUnixSeconds,now);record.BlockedUntilUnixSeconds=Math.Max(record.BlockedUntilUnixSeconds,checked(now+periodSeconds));
        }
        public static bool InCombat(S3StorageState state,Guid actor,long now)=>state.Combat.Any(x=>x.CharacterId==actor&&x.BlockedUntilUnixSeconds>now);
        public static bool InCombat(S3StorageState state,Guid actor,long now,long periodSeconds)
        {if(periodSeconds<=0)Fail("COMBAT_PERIOD","Боевое ограничение должно быть положительным");return state.Combat.Any(x=>x.CharacterId==actor&&checked(x.LastCombatUnixSeconds+periodSeconds)>now); }
        public static void RegisterInteriorSpawn(S3SocietyState society,S3StorageState state,Guid actor,Guid bunkerId,long now,S3StorageSettings settings)
        {
            var bunker=Bunker(state,bunkerId);if(!CanEnter(society,state,bunker,actor,now))Fail("BUNKER_ACCESS","Появление в закрытом помещении запрещено");
            state.Visits.RemoveAll(x=>x.CharacterId==actor);state.Visits.Add(new S3StorageVisit{CharacterId=actor,BunkerId=bunkerId,Outside=Entrance(settings,bunker.EntranceId).Outside.Copy()});
        }
        internal static void CreateGroupBunker(S3StorageState state,S3SocietyGroup group,long now,S3SocietySettings settings)
        {
            string entrance=settings.SharedEntranceId;
            if(group.Kind==S3SocietyKind.Faction)
            {
                entrance=settings.FactionEntranceIds.FirstOrDefault(id=>!state.Bunkers.Any(x=>!x.Closed&&x.Kind==S3StorageBunkerKind.Faction&&x.EntranceId==id));
                if(entrance==null)Fail("FACTION_ENTRANCE","Свободный собственный вход группировки не подготовлен");
            }
            var bunker=new S3StorageBunker{Id=S1InventoryCatalog.DeterministicId(group.Id,"s3-bunker"),OwnerId=group.Id,Kind=group.Kind==S3SocietyKind.Faction?S3StorageBunkerKind.Faction:S3StorageBunkerKind.Squad,EntranceId=entrance,InteriorOrigin=AllocateInterior(state),PaidUntilUnixSeconds=checked(now+settings.InitialRentPeriodSeconds),RentPrice=group.Kind==S3SocietyKind.Faction?settings.InitialFactionRentPrice:settings.InitialSquadRentPrice,RentPeriodSeconds=settings.InitialRentPeriodSeconds};state.Bunkers.Add(bunker);
            if(group.Kind==S3SocietyKind.Faction)state.Containers.Add(new S3StorageContainer{Id=S1InventoryCatalog.DeterministicId(group.Id,"s3-warehouse"),OwnerId=group.Id,Kind=S3StorageContainerKind.Warehouse,CapacityGrams=settings.GroupWarehouseGrams});
        }
        internal static void PrepareDissolve(S3StorageState state,S3SocietyState society,Guid groupId,long now)
        {
            var rooms=state.Bunkers.Where(x=>x.Kind!=S3StorageBunkerKind.Personal&&x.OwnerId==groupId).ToArray();var roomIds=new HashSet<Guid>(rooms.Select(x=>x.Id));
            if(rooms.Any(x=>x.ProductionOperations.Count>0)||state.Containers.Any(x=>x.Kind==S3StorageContainerKind.Warehouse&&x.OwnerId==groupId&&x.Items.Count>0))Fail("DISSOLVE_STORAGE","Осталось производство или содержимое склада");
            var equipment=state.Equipment.Where(x=>roomIds.Contains(x.BunkerId)).ToArray();if(equipment.Any(x=>x.Kind==S3StorageEquipmentKind.Cupboard&&Container(state,x.Id).Items.Count>0))Fail("DISSOLVE_STORAGE","Все шкафы должны быть пусты");
            foreach(var room in rooms){room.Closed=true;room.RepairOperations.Clear();}foreach(var item in equipment)Unplace(item);
            foreach(var visit in state.Visits.Where(x=>roomIds.Contains(x.BunkerId)))if(visit.InvalidSinceUnixSeconds==0)visit.InvalidSinceUnixSeconds=now;
        }
        internal static void MembershipChanged(S3StorageState state,S3SocietyState society,Guid character,long now)
        {
            foreach(var equipment in state.Equipment.Where(x=>x.OwnerId==character&&x.BunkerId!=Guid.Empty))
            {var room=Bunker(state,equipment.BunkerId,true);if(!CanEnterMembership(society,room,character))equipment.PlacementOwnerLeft=true;}
            foreach(var visit in state.Visits.Where(x=>x.CharacterId==character))if(!CanEnterMembership(society,Bunker(state,visit.BunkerId,true),character)&&visit.InvalidSinceUnixSeconds==0)visit.InvalidSinceUnixSeconds=now;
        }
        public static int WeightGrams(S3StorageContainer container)
        {return container.Items.Sum(i=>checked(i.Template==S1ItemTemplate.Water?100*i.Quantity+i.WaterMl:S1InventoryCatalog.UnitGrams(i.Template)*i.Quantity));}
        public static void Validate(S3StorageState state)
        {
            if(state==null||state.Format!=1||state.ServerId==Guid.Empty||state.NextInteriorIndex<0||state.NextInteriorIndex>1500||state.Bunkers==null||state.Equipment==null||state.Containers==null||state.Visits==null||state.Combat==null||state.Audit==null)Fail("STORAGE_STATE","Повреждённое состояние хранилищ");
            var ids=new HashSet<Guid>();foreach(var bunker in state.Bunkers)
            {if(bunker==null||bunker.Id==Guid.Empty||!ids.Add(bunker.Id)||bunker.OwnerId==Guid.Empty||bunker.Level<1||bunker.Level>3||bunker.RentPrice<0||bunker.Debt<0||bunker.PaidUntilUnixSeconds<0||bunker.RentPeriodSeconds<=0||!Enum.IsDefined(typeof(S3StorageBunkerKind),bunker.Kind)||bunker.ProductionOperations==null||bunker.RepairOperations==null)Fail("BUNKER_STATE","Повреждённое помещение");S3StorageSettings.Point(bunker.InteriorOrigin);}
            ids.Clear();var occupiedSlots=new HashSet<string>();foreach(var equipment in state.Equipment)
            {if(equipment==null||equipment.Id==Guid.Empty||!ids.Add(equipment.Id)||equipment.OwnerId==Guid.Empty||equipment.Expansions<0||equipment.PaidUntilUnixSeconds<0||!Enum.IsDefined(typeof(S3StorageEquipmentKind),equipment.Kind)||equipment.BunkerId!=Guid.Empty&&!state.Bunkers.Any(x=>x.Id==equipment.BunkerId))Fail("EQUIPMENT_STATE","Повреждённая покупка");S3StorageSettings.Point(equipment.Position);if(equipment.BunkerId!=Guid.Empty&&(equipment.Slot<0||!occupiedSlots.Add(equipment.BunkerId.ToString("D")+":"+equipment.Slot)))Fail("EQUIPMENT_SLOT","Повтор места размещения");if(equipment.Kind==S3StorageEquipmentKind.Cupboard&&!state.Containers.Any(x=>x.Id==equipment.Id&&x.Kind==S3StorageContainerKind.Cupboard&&x.OwnerId==equipment.OwnerId))Fail("CUPBOARD_STATE","Отсутствует содержимое купленного шкафа");}
            ids.Clear();var itemIds=new HashSet<Guid>();foreach(var container in state.Containers)
            {
                if(container==null||container.Id==Guid.Empty||!ids.Add(container.Id)||container.OwnerId==Guid.Empty||container.CapacityGrams<0||container.Items==null||!Enum.IsDefined(typeof(S3StorageContainerKind),container.Kind))Fail("CONTAINER_STATE","Повреждённое хранилище");
                if(container.Items.Any(x=>x==null||!itemIds.Add(x.Id)))Fail("ITEM_UID","Повтор либо отсутствующий UID предмета в хранилищах");
                var all=container.Items.Select(x=>x.ToItem()).ToList();var roots=all.Where(x=>x.ParentId==Guid.Empty).ToArray();var visited=new HashSet<Guid>();
                foreach(var root in roots)
                {
                    if(root.Slot!=S1ItemSlot.Storage)Fail("STORAGE_SLOT","Корневой предмет не находится в хранении");var tree=S2Corpse.Tree(all,root.Id);var loose=new ExpeditionState();loose.ReplaceInventory(tree);loose.ValidateLooseItems();foreach(var item in tree)visited.Add(item.Id);
                }
                if(visited.Count!=all.Count)Fail("ITEM_TREE","Неполное дерево предметов");_=WeightGrams(container);
                if(container.Kind==S3StorageContainerKind.Cupboard&&!state.Equipment.Any(x=>x.Id==container.Id&&x.Kind==S3StorageEquipmentKind.Cupboard&&x.OwnerId==container.OwnerId))Fail("CUPBOARD_STATE","Шкаф не связан с покупкой");
            }
            ids.Clear();foreach(var visit in state.Visits){if(visit==null||visit.CharacterId==Guid.Empty||!ids.Add(visit.CharacterId)||!state.Bunkers.Any(x=>x.Id==visit.BunkerId)||visit.InvalidSinceUnixSeconds<0)Fail("VISIT_STATE","Повреждённое посещение");S3StorageSettings.Point(visit.Outside);}
            ids.Clear();foreach(var combat in state.Combat)if(combat==null||combat.CharacterId==Guid.Empty||!ids.Add(combat.CharacterId)||combat.LastCombatUnixSeconds<=0||combat.BlockedUntilUnixSeconds<combat.LastCombatUnixSeconds)Fail("COMBAT_STATE","Повреждённое боевое состояние");
        }
        static void Check(S3SocietyState society,S3StorageState state,Guid actor,Guid operation,long now,S3StorageSettings settings)
        {
            if(settings==null)throw new ArgumentNullException(nameof(settings));settings.Validate();
            if(state==null||society==null||state.Format!=1||society.Format!=1||state.ServerId!=settings.ServerId||society.ServerId!=settings.ServerId||actor==Guid.Empty||operation==Guid.Empty||now<=0||now>253402293719)Fail("CONTEXT","Некорректный мир, участник, операция или время");
        }
        static S3StorageBunker Bunker(S3StorageState state,Guid id,bool allowClosed=false)
        {var bunker=state.Bunkers.SingleOrDefault(x=>x.Id==id);if(bunker==null||!allowClosed&&bunker.Closed)Fail("BUNKER","Помещение отсутствует либо закрыто");return bunker;}
        static S3StorageBunker GroupBunker(S3StorageState state,Guid groupId)
        {var bunker=state.Bunkers.SingleOrDefault(x=>x.Kind!=S3StorageBunkerKind.Personal&&x.OwnerId==groupId&&!x.Closed);if(bunker==null)Fail("BUNKER","Нет группового бункера");return bunker;}
        static S3StorageEquipment Equipment(S3StorageState state,Guid id)
        {var item=state.Equipment.SingleOrDefault(x=>x.Id==id);if(item==null)Fail("EQUIPMENT","Покупка отсутствует");return item;}
        static S3StorageContainer Container(S3StorageState state,Guid id)
        {var container=state.Containers.SingleOrDefault(x=>x.Id==id);if(container==null)Fail("CONTAINER","Хранилище отсутствует");return container;}
        static S3StorageContainer PersonalContainer(S3StorageState state,Guid actor,S3StorageSettings settings)
        {
            var container=state.Containers.SingleOrDefault(x=>x.Kind==S3StorageContainerKind.Personal&&x.OwnerId==actor);
            if(container==null){container=new S3StorageContainer{Id=S1InventoryCatalog.DeterministicId(actor,"s3-personal-storage"),OwnerId=actor,Kind=S3StorageContainerKind.Personal,CapacityGrams=settings.PersonalStorageCapacityGrams};state.Containers.Add(container);}return container;
        }
        static S3StorageEquipmentOffer Offer(S3StorageSettings settings,S3StorageEquipmentKind kind)
        {var offer=settings.EquipmentOffers.SingleOrDefault(x=>x.Kind==kind);if(offer==null)Fail("OFFER","Услуга не настроена");return offer;}
        static S3StorageEntrance Entrance(S3StorageSettings settings,string id)
        {var entrance=settings.Entrances.SingleOrDefault(x=>x.Id==id);if(entrance==null)Fail("ENTRANCE","Вход не подготовлен");return entrance;}
        static S3StorageAccessPoint Access(S3StorageSettings settings,string id,S3StorageAccessKind kind,ExpeditionState character,S3StorageState state=null)
        {
            var point=settings.AccessPoints.SingleOrDefault(x=>x.Id==id&&x.Kind==kind);if(point==null)Fail("ACCESS_POINT","Физическая точка недоступна");S3SocietyRules.Conscious(character);
            if(point.InsideBunker)
            {
                var visit=state?.Visits.SingleOrDefault(x=>x.CharacterId==character.CharacterId);if(visit==null)Fail("PHYSICAL_ACCESS","Нужно войти в интерьер");
                Near(character,InteriorPoint(Bunker(state,visit.BunkerId),point.Position),point.Radius);
            }
            else Near(character,point.Position,point.Radius);return point;
        }
        static void RequireInside(S3SocietyState society,S3StorageState state,S3StorageBunker bunker,ExpeditionState character,long now,S3StorageSettings settings)
        {
            S3SocietyRules.Conscious(character);if(!CanEnter(society,state,bunker,character.CharacterId,now)||!state.Visits.Any(x=>x.CharacterId==character.CharacterId&&x.BunkerId==bunker.Id))Fail("PHYSICAL_ACCESS","Нужно находиться в доступном бункере");
        }
        static void RequirePointContext(S3SocietyState society,S3StorageState state,S3StorageAccessPoint point,ExpeditionState character,long now)
        {
            var visit=state.Visits.SingleOrDefault(x=>x.CharacterId==character.CharacterId);
            if(point.InsideBunker)
            {
                if(visit==null)Fail("PHYSICAL_ACCESS","Эта точка находится внутри помещения");
                var bunker=Bunker(state,visit.BunkerId);if(!CanEnter(society,state,bunker,character.CharacterId,now)||point.GroupId!=Guid.Empty&&point.GroupId!=bunker.OwnerId)Fail("BUNKER_ACCESS","Точка относится к недоступному помещению");
            }
            else if(visit!=null)Fail("PHYSICAL_ACCESS","Наружная точка недоступна из интерьера");
        }
        static bool CanEnterMembership(S3SocietyState society,S3StorageBunker bunker,Guid actor)
        {if(bunker.Closed)return false;if(bunker.Kind==S3StorageBunkerKind.Personal)return bunker.OwnerId==actor;var group=S3SocietyRules.Membership(society,actor);return group!=null&&group.Id==bunker.OwnerId;}
        static void RequireRoomGroupLevel(S3SocietyState society,S3StorageBunker bunker,int roomLevel,S3StorageSettings settings)
        {if(bunker.Kind!=S3StorageBunkerKind.Personal&&S3SocietyRules.Level(S3SocietyRules.RequireGroup(society,bunker.OwnerId),settings.Society)<settings.RoomGroupLevels[roomLevel-1])Fail("GROUP_LEVEL","Текущий уровень группы недостаточен");}
        static void RequireOfferLevel(S3SocietyState society,S3StorageBunker bunker,S3StorageEquipmentKind kind,S3StorageSettings settings)
        {if(bunker.Kind!=S3StorageBunkerKind.Personal&&S3SocietyRules.Level(S3SocietyRules.RequireGroup(society,bunker.OwnerId),settings.Society)<Offer(settings,kind).RequiredGroupLevel)Fail("GROUP_LEVEL","Оснащение требует другой уровень группы");}
        static void RentPermission(S3SocietyState society,S3StorageBunker bunker,Guid actor)
        {
            if(bunker.Kind==S3StorageBunkerKind.Personal){if(bunker.OwnerId!=actor)Fail("OWNER","Это чужое помещение");return;}
            var group=S3SocietyRules.RequireGroup(society,bunker.OwnerId);
            if(bunker.Kind==S3StorageBunkerKind.Faction)S3SocietyRules.RequirePermission(group,actor,S3SocietyPermission.TreasuryServices);
            else if(group.LeaderId!=actor)Fail("LEADER","Аренду отряда оплачивает его лидер");
        }
        static int RentPrice(S3StorageBunkerKind kind,S3StorageSettings settings)=>kind==S3StorageBunkerKind.Personal?settings.PersonalRentPrice:kind==S3StorageBunkerKind.Faction?settings.FactionRentPrice:settings.SquadRentPrice;
        static bool LeaseActive(S3StorageEquipment equipment,long now)=>equipment.Permanent||now<equipment.PaidUntilUnixSeconds;
        static int CupboardCapacity(S3StorageEquipment equipment,S3StorageSettings settings)=>(int)Math.Min(settings.CupboardMaximumGrams,(long)Offer(settings,S3StorageEquipmentKind.Cupboard).CapacityGrams+(long)equipment.Expansions*settings.CupboardExpansionGrams);
        static void Owner(S3StorageEquipment equipment,Guid actor){if(equipment.OwnerId!=actor)Fail("OWNER","Покупка принадлежит другому персонажу");}
        static void RequireRemoval(S3SocietyState society,S3StorageState state,S3StorageEquipment equipment,Guid actor,long now,S3StorageSettings settings)
        {
            if(equipment.BunkerId==Guid.Empty)return;var bunker=Bunker(state,equipment.BunkerId,true);
            if(bunker.Closed||bunker.RentPrice>0&&(bunker.DebtRecorded||now>=bunker.PaidUntilUnixSeconds))Fail("RENT_CLOSED","Снятие из закрытого помещения недоступно до возобновления аренды");
            if(equipment.Kind==S3StorageEquipmentKind.Cupboard&&Container(state,equipment.Id).Items.Count!=0)Fail("CUPBOARD_NOT_EMPTY","Сначала необходимо физически опустошить шкаф");
        }
        static void Unplace(S3StorageEquipment equipment){equipment.BunkerId=Guid.Empty;equipment.Slot=-1;equipment.PlacementOwnerLeft=false;}
        static void Pay(ExpeditionState character,int amount)
        {if(amount<0)Fail("PRICE","Недопустимая цена");if(character.Money<amount)Fail("FUNDS","Недостаточно личных денег");character.Money-=amount;}
        static void Move(ExpeditionState character,S3StoragePoint point){S3StorageSettings.Point(point);character.X=point.X;character.Y=point.Y;character.Z=point.Z;}
        static void Near(ExpeditionState character,S3StoragePoint point,float radius)
        {S3StorageSettings.Point(point);if(S3SocietyRules.DistanceSquared(character.X,character.Y,character.Z,point.X,point.Y,point.Z)>radius*radius)Fail("DISTANCE","Нужно находиться у физической точки");}
        static S3StoragePoint SafeExit(S3StorageSettings settings,ExpeditionState character,long now)
        {S3StoragePoint point;if(!settings.SafeExits.TryGetValue(character.CharacterId,out point)||!SafeFor(character,point,now,settings.NlrRadius))Fail("NO_SAFE_EXIT","Сервер не зарезервировал безопасный выход или стартовую точку");return settings.SafeExits[character.CharacterId];}
        static bool SafeFor(ExpeditionState character,S3StoragePoint point,long now,float radius)
        {if(point==null)return false;S3StorageSettings.Point(point);return !character.NlrZones.Any(x=>x.ActiveUnixSeconds<=now&&x.ExpiresUnixSeconds>now&&S3SocietyRules.DistanceSquared(point.X,point.Y,point.Z,x.X,x.Y,x.Z)<(double)radius*radius);}
        static void Transfer(S3StorageState state,IDictionary<Guid,ExpeditionState> characters,ExpeditionState character,S3StorageContainer container,Guid itemId,bool deposit,S3StorageSettings settings)
        {
            S3SocietyRules.Conscious(character);List<S1InventoryItem> tree;
            if(deposit)
            {
                tree=S2Corpse.Tree(character.Items,itemId);foreach(var item in tree)if(state.Containers.Any(c=>c.Items.Any(x=>x.Id==item.Id)))Fail("ITEM_UID","UID уже находится в хранилище");
                int grams=tree.Sum(i=>checked(i.Template==S1ItemTemplate.Water?100*i.Quantity+i.WaterMl:S1InventoryCatalog.UnitGrams(i.Template)*i.Quantity));
                if(container.Items.Count>settings.MaximumContainerItems-tree.Count||WeightGrams(container)>container.CapacityGrams-grams)Fail("CAPACITY","Не хватает вместимости хранилища");
                character.RemoveTree(new HashSet<Guid>(tree.Select(x=>x.Id)));foreach(var item in tree){var stored=S3StorageItem.From(item);if(stored.Id==itemId){stored.ParentId=Guid.Empty;stored.Slot=S1ItemSlot.Storage;}container.Items.Add(stored);}character.Validate();
            }
            else
            {
                tree=S2Corpse.Tree(container.Items.Select(x=>x.ToItem()).ToList(),itemId);foreach(var item in tree)if(characters.Values.Any(c=>c.Items.Any(i=>i.Id==item.Id)))Fail("ITEM_UID","UID уже принадлежит персонажу");
                character.ReceiveTree(tree,itemId);character.Validate();var ids=new HashSet<Guid>(tree.Select(x=>x.Id));container.Items.RemoveAll(x=>ids.Contains(x.Id));
            }
        }
        static void Travel(S3SocietyState society,S3StorageState state,ExpeditionState character,Guid actor,Guid operation,long now,S3StorageCommand command,S3StorageSettings settings,S3StorageResult result)
        {
            S3SocietyRules.Conscious(character);if(character.Overweight||character.Craft!=null||InCombat(state,actor,now,settings.CombatPeriodSeconds))Fail("TRAVEL_RESTRICTED","Проводник недоступен при перевесе, производстве или боевом состоянии");
            var route=settings.Routes.SingleOrDefault(x=>x.Id==command.RouteId&&x.Enabled);if(route==null||!route.SourceIds.Contains(command.PointId))Fail("ROUTE","Маршрут не разрешён из выбранной точки");
            var source=Access(settings,command.PointId,S3StorageAccessKind.Guide,character,state);S3StoragePoint distanceSource=source.Position;var visit=state.Visits.SingleOrDefault(x=>x.CharacterId==actor);
            if(source.InsideBunker)
            {
                if(visit==null)Fail("PHYSICAL_ACCESS","Нужно находиться у проводника в бункере");var bunker=Bunker(state,visit.BunkerId);RequireInside(society,state,bunker,character,now,settings);
                var guide=state.Equipment.FirstOrDefault(x=>x.BunkerId==bunker.Id&&x.Kind==S3StorageEquipmentKind.Guide&&ServiceAvailable(society,state,x,actor,now,settings));if(guide==null)Fail("GUIDE","Оплаченный проводник сейчас недоступен");Near(character,guide.Position,settings.EquipmentAccessRadius);distanceSource=visit.Outside;
            }
            else RequirePointContext(society,state,source,character,now);
            var eligibility=S3SocietyRules.Eligibility(settings.Society,actor);if(route.Alternatives.Count>0&&!route.Alternatives.Any(c=>Matches(eligibility,c)))Fail("ROUTE_REQUIREMENTS","Не выполнены личные условия маршрута");
            var destination=route.Destinations.SingleOrDefault(x=>x.Id==command.DestinationId&&x.Enabled);if(destination==null||!SafeFor(character,destination.Position,now,settings.NlrRadius))Fail("DESTINATION","Подготовленная точка недоступна или запрещена NLR");
            S3StorageTravelReservation reservation;if(!settings.TravelReservations.TryGetValue(operation,out reservation)||reservation.ActorId!=actor||reservation.OperationId!=operation||reservation.RouteId!=route.Id||reservation.DestinationId!=destination.Id||reservation.ExpiresUnixSeconds<now)Fail("DESTINATION_RESERVATION","Сервер не зарезервировал свободную безопасную точку назначения");
            double distance=Math.Sqrt(S3SocietyRules.DistanceSquared(distanceSource.X,distanceSource.Y,distanceSource.Z,destination.Position.X,destination.Position.Y,destination.Position.Z));
            decimal cost=route.PriceByDistance?decimal.Round(route.BasePrice+route.PricePerMeter*(decimal)distance,0,MidpointRounding.AwayFromZero):route.FixedPrice;if(cost<1||cost>int.MaxValue)Fail("PRICE","Недопустимая цена перехода");
            Pay(character,(int)cost);Move(character,destination.Position);if(visit!=null)state.Visits.Remove(visit);result.Charged=(int)cost;result.Teleported=true;result.Position=destination.Position.Copy();result.Message="Переход выполнен";
        }
        static bool Matches(S3SocietyEligibility eligibility,S3StorageTravelClause clause)
        {
            int reputation=0;if(!string.IsNullOrEmpty(clause.ReputationId))eligibility.Reputation.TryGetValue(clause.ReputationId,out reputation);
            return eligibility.Level>=clause.MinimumLevel&&(string.IsNullOrEmpty(clause.ReputationId)||reputation>=clause.MinimumReputation)&&(string.IsNullOrEmpty(clause.RequiredQuest)||eligibility.CompletedQuests.Contains(clause.RequiredQuest))&&(string.IsNullOrEmpty(clause.RequiredPlace)||eligibility.DiscoveredPlaces.Contains(clause.RequiredPlace));
        }
        static void Fail(string code,string message)=>S3SocietyRules.Fail(code,message);
    }
}
