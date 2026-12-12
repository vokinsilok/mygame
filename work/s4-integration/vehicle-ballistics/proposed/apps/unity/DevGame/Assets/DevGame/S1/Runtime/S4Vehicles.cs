using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.S1
{
    public enum S4VehicleCategory { Car, OffRoad, Truck, Bus, Motorcycle, Quad, Bicycle, Boat, Helicopter }
    public enum S4VehicleOwnerKind { Common, Character, Group }
    public enum S4VehicleLocation { World, Garage, Evacuating, Workshop, ClearedWreck }
    public enum S4VehicleLock { Open, Locked, Breached }
    public enum S4VehiclePartKind { Body, Wheel, Battery, Engine, Fuel, Fluid, WaterPropulsor, Rotor }
    public enum S4VehiclePartLocation { Installed, Cargo, Character, Loot }
    public enum S4VehicleWorkKind { Hack, Repair, Replace, Remove, Restore }
    public enum S4VehiclePayment { Materials, Money, MaterialsAndMoney }
    [Flags] public enum S4VehicleRight { None=0, Drive=1, Passenger=2, Cargo=4, Service=8, Garage=16, ManageAccess=32, All=63 }
    public enum S4VehicleAction
    {
        Enter, Exit, StartEngine, StopEngine, Lock, Unlock, SetCharacterAccess, SetRankAccess,
        LoadCargo, TakeCargo, LoadPart, TakePart, TransferFluid, BeginHack, BeginRepair,
        BeginReplace, BeginRemove, BeginRestore, CompleteWork, CancelWork, Store, Issue, Evacuate
    }

    [Serializable] public sealed class S4VehiclePose
    {
        // Позиция — метры; ориентация — градусы, Unity Euler axes X=Pitch/Y=Yaw/Z=Roll.
        public float X,Y,Z,Yaw,Pitch,Roll;
        public S4VehiclePose Copy()=>(S4VehiclePose)MemberwiseClone();
    }
    [Serializable] public sealed class S4VehicleSlot
    {
        public string Id="", Family="";
        public S4VehiclePartKind Kind;
    }
    [Serializable] public sealed class S4VehicleModel
    {
        public string Id="";
        public S4VehicleCategory Category;
        public int Seats, CargoGrams, PurchasePrice;
        public List<S4VehicleSlot> Slots=new List<S4VehicleSlot>();
    }
    [Serializable] public sealed class S4VehicleStation
    {
        public string Id="";
        public S4VehiclePose Position=new S4VehiclePose();
        public bool Garage, Workshop;
        public List<S4VehicleCategory> Categories=new List<S4VehicleCategory>();
    }
    [Serializable] public sealed class S4VehicleRecipe
    {
        public S4VehiclePartKind Kind;
        public int Metal, Cloth, Money;
    }
    [Serializable] public sealed class S4VehicleSettings
    {
        public Guid ServerId;
        public int PersonalGarageLimit=3, GroupGarageLimit=10, StorePrice=100, IssuePrice=100, EvacuationPrice=1000;
        public long HackMilliseconds=120000, EvacuationMilliseconds=600000, EmptyWreckMilliseconds=86400000;
        public long NodeWorkMilliseconds=60000, EngineWorkMilliseconds=300000, CombatSeconds=120;
        public float InteractionMeters=3, GarageMeters=20, WorkshopMeters=2, EnterSpeed=0.5f, MinorRepairLimit=25;
        public S1ItemTemplate HackTool=S1ItemTemplate.RepairKit, RepairTool=S1ItemTemplate.RepairKit;
        public int MaximumCargoItems=1024;
        public List<S4VehicleModel> Models=new List<S4VehicleModel>();
        public List<S4VehicleStation> Stations=new List<S4VehicleStation>();
        public List<S4VehicleRecipe> Recipes=new List<S4VehicleRecipe>();

        // Базовые профили — явное исходное наполнение, сервер может выбрать подмножество категорий.
        // Цены, места, семейства деталей и рецепты — исходные решения S4; груз/таймеры взяты из BAL.
        public static S4VehicleSettings Initial(Guid serverId)
        {
            var settings=new S4VehicleSettings{ServerId=serverId};
            settings.Models.Add(Model("car",S4VehicleCategory.Car,4,200000,100000,4));
            settings.Models.Add(Model("offroad",S4VehicleCategory.OffRoad,5,300000,180000,4));
            settings.Models.Add(Model("truck",S4VehicleCategory.Truck,3,1500000,300000,6));
            settings.Models.Add(Model("bus",S4VehicleCategory.Bus,24,500000,350000,6));
            settings.Models.Add(Model("motorcycle",S4VehicleCategory.Motorcycle,2,30000,40000,2));
            settings.Models.Add(Model("quad",S4VehicleCategory.Quad,2,60000,60000,4));
            settings.Models.Add(Model("bicycle",S4VehicleCategory.Bicycle,1,15000,5000,2));
            settings.Models.Add(Model("boat",S4VehicleCategory.Boat,4,200000,80000,0));
            settings.Models.Add(Model("helicopter",S4VehicleCategory.Helicopter,6,400000,1000000,0));
            foreach(S4VehiclePartKind kind in Enum.GetValues(typeof(S4VehiclePartKind)))
                settings.Recipes.Add(new S4VehicleRecipe{Kind=kind,Metal=kind==S4VehiclePartKind.Engine?12:kind==S4VehiclePartKind.Body?20:4,Cloth=kind==S4VehiclePartKind.Body?5:1,Money=kind==S4VehiclePartKind.Engine?2000:500});
            return settings;
        }
        static S4VehicleModel Model(string id,S4VehicleCategory kind,int seats,int grams,int price,int wheels)
        {
            var model=new S4VehicleModel{Id=id,Category=kind,Seats=seats,CargoGrams=grams,PurchasePrice=price};
            model.Slots.Add(new S4VehicleSlot{Id="body",Family=id+"-body",Kind=S4VehiclePartKind.Body});
            for(int i=0;i<wheels;i++)model.Slots.Add(new S4VehicleSlot{Id="wheel-"+i,Family=id+"-wheel",Kind=S4VehiclePartKind.Wheel});
            if(kind!=S4VehicleCategory.Bicycle)
            {
                model.Slots.Add(new S4VehicleSlot{Id="engine",Family=id+"-engine",Kind=S4VehiclePartKind.Engine});
                model.Slots.Add(new S4VehicleSlot{Id="battery",Family=id+"-battery",Kind=S4VehiclePartKind.Battery});
                model.Slots.Add(new S4VehicleSlot{Id="fuel",Family=id+"-tank",Kind=S4VehiclePartKind.Fuel});
                model.Slots.Add(new S4VehicleSlot{Id="fluid",Family=id+"-fluid",Kind=S4VehiclePartKind.Fluid});
            }
            if(kind==S4VehicleCategory.Boat)model.Slots.Add(new S4VehicleSlot{Id="propulsor",Family=id+"-propulsor",Kind=S4VehiclePartKind.WaterPropulsor});
            if(kind==S4VehicleCategory.Helicopter)model.Slots.Add(new S4VehicleSlot{Id="rotor",Family=id+"-rotor",Kind=S4VehiclePartKind.Rotor});
            return model;
        }
    }
    [Serializable] public sealed class S4VehicleSeat
    {
        public int Index;
        public Guid CharacterId, BodyId;
    }
    [Serializable] public sealed class S4VehicleGrant
    {
        public Guid SubjectId;
        public bool Rank;
        public S4VehicleRight Rights;
    }
    [Serializable] public sealed class S4VehiclePart
    {
        public Guid Id, HolderId, HolderBodyId;
        public string ContentId="", Family="", FluidFamily="", SlotId="", Origin="";
        public S4VehiclePartKind Kind;
        public S4VehiclePartLocation Location;
        public int DryGrams, FillMl, CapacityMl, FluidGramsPerLitre=1000;
        public float Health=100, Maximum=100;
        public int WeightGrams=>checked(DryGrams+(int)(((long)FillMl*FluidGramsPerLitre+999)/1000));
    }
    [Serializable] public sealed class S4Vehicle
    {
        public Guid Id, OwnerId, IssueReservationId;
        public string ModelId="", StationId="";
        public S4VehicleOwnerKind OwnerKind;
        public S4VehicleLocation Location;
        public S4VehicleLock Lock;
        public S4VehiclePose Pose=new S4VehiclePose();
        public bool Wreck, EngineOn;
        public float LockHealth=100;
        public long EvacuationRemainingMilliseconds, EmptyWreckAgeMilliseconds, LockRevision, LastPoseSimulationMilliseconds;
        // Optional additive JSON field; absence in old world snapshots means 0, never reset on runtime change.
        public long LastCombatUnixSeconds;
        public List<S4VehicleSeat> Seats=new List<S4VehicleSeat>();
        public List<S4VehicleGrant> Access=new List<S4VehicleGrant>();
        public List<S3StorageItem> Cargo=new List<S3StorageItem>();
    }
    [Serializable] public sealed class S4VehicleWork
    {
        public Guid Id, ActorId, BodyId, RuntimeEpoch, VehicleId, PartId, TargetPartId, ToolId;
        public S4VehicleWorkKind Kind;
        public S4VehiclePayment Payment;
        public string SlotId="", StationId="";
        public long StartedSimulationMilliseconds, DurationMilliseconds, LockRevision;
        public List<string> RestoreSlots=new List<string>();
    }
    [Serializable] public sealed class S4VehicleReceipt
    {
        public Guid OperationId, ActorId, VehicleId, WorkId;
        public string Fingerprint="", Message="";
        public long Charged;
        public bool Success=true, RepairCompleted;
    }
    [Serializable] public sealed class S4VehicleState
    {
        public int Format=1;
        public Guid ServerId, RuntimeEpoch;
        public long LastSimulationMilliseconds;
        public List<S4Vehicle> Vehicles=new List<S4Vehicle>();
        // Один UID детали находится ровно в одном месте: узел, груз или руки персонажа.
        public List<S4VehiclePart> Parts=new List<S4VehiclePart>();
        // Явно израсходованные recipe UID запрещено повторно регистрировать/восстанавливать.
        public List<Guid> RetiredPartIds=new List<Guid>();
        public List<S4VehicleWork> Work=new List<S4VehicleWork>();
        // Не обрезать без durable архива операций и постоянной проверки replay на внешней границе.
        public List<S4VehicleReceipt> Receipts=new List<S4VehicleReceipt>();
    }
    [Serializable] public sealed class S4VehicleCommand
    {
        public S4VehicleAction Action;
        public Guid VehicleId, ItemId, PartId, WorkId, SubjectId;
        public string SlotId="", StationId="";
        public int SeatIndex, Millilitres;
        public S4VehicleRight Rights;
        public S4VehiclePayment Payment;
        public List<string> RestoreSlots=new List<string>();
    }

    // Это внутренние снимки сервера, НЕ сетевые DTO. Их нельзя строить из payload клиента.
    public sealed class S4VehicleObservation
    {
        public Guid ServerId, VehicleId, RuntimeEpoch;
        public long SimulationMilliseconds;
        public S4VehiclePose Pose;
        public float SpeedMetersPerSecond;
        public long LastCombatUnixSeconds;
    }
    public sealed class S4VehicleSpaceReservation
    {
        public Guid ServerId, Id, VehicleId, RuntimeEpoch;
        public string StationId="";
        public long SimulationMilliseconds;
        public S4VehiclePose Pose;
        // Проверены реальными Unity colliders, water/landing rules, NLR и живым reservation collider.
        public bool GeometryClear, EnvironmentAllowed, NlrAllowed;
    }
    public sealed class S4VehicleContext
    {
        public Guid ServerId, ActorId, BodyId, RuntimeEpoch;
        public long UnixSeconds, SimulationMilliseconds, LastCombatUnixSeconds;
        public S4VehiclePose ActorPose;
        public bool Conscious, Technician;
        public S4VehicleObservation Vehicle;
        public S4VehicleSpaceReservation Reservation;
        public S4VehiclePose ExitPose;
        public bool ExitSpaceApproved;
        // Runtime tracker обнуляет hold при любом пропущенном/отпущенном действии, движении,
        // потере сознания, инструмента, доступа, disconnect или смене тела/epoch.
        public Guid ActiveWorkId;
        public long ContinuousWorkSinceSimulationMilliseconds;
        public float ToolQuality=1;
        // Резервы craft/repair/auction и прочих текущих действий из общего серверного агрегата.
        public HashSet<Guid> ReservedItemIds=new HashSet<Guid>();
        // Одно независимое серверное случайное значение [0;1), только при завершении взлома.
        public double HackRoll;
    }
    public sealed class S4VehicleDamage
    {
        public Guid PartId;
        public float Amount;
    }
}
