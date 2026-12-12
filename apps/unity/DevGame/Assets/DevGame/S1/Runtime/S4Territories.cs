using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.S1
{
    public enum S4TerritoryShape { Cylinder, Box }
    public enum S4TerritorySide { None, Attacker, Defender }
    public enum S4TerritoryBattleStatus { Waiting, Running, Suspended, Finished, Canceled }
    public enum S4TerritoryOutcome { None, Captured, Defended, Unclaimed, AttackerCanceled, OwnerChanged, LimitReduced }
    public enum S4TerritoryAction
    {
        BeginRun, Advance, DefineTerritory, ChangeOwner, SetGroupLimit, Declare, Cancel,
        InviteAlly, ConfirmAlly, WithdrawAlly, Abandon, RecordContribution, DeliverAwards, ClaimItems,
        Reconfigure, ResetGroupLimit
    }
    public enum S4TerritoryContributionKind { Damage, Heal, Rescue }

    [Serializable] public sealed class S4TerritoryWindow
    {
        // МСК UTC+03:00. Конец исключён; окно через полночь задаётся двумя интервалами.
        public int StartMinute=1080, EndMinute=1380;
        public S4TerritoryWindow Copy() => (S4TerritoryWindow)MemberwiseClone();
    }

    [Serializable] public sealed class S4TerritoryBenefits
    {
        public long CaptureMoney=5000, CaptureGroupXp=500, MoneyPerHour=1000, GroupXpPerHour=100;
        public long PayoutPeriodMilliseconds=3600000;
        public bool SpawnEnabled, NpcEnabled, SupplyEnabled;
        public int SupplyBonusPercent=10;
        public S4TerritoryBenefits Copy() => (S4TerritoryBenefits)MemberwiseClone();
    }

    [Serializable] public sealed class S4TerritoryDefinition
    {
        public Guid Id;
        public string Name="";
        public S4TerritoryShape Shape;
        public double X,Y,Z, Radius=60, HalfWidth=60, HalfDepth=60, LowerOffset=-10, UpperOffset=20;
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling=Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public List<S4TerritoryWindow> Windows=new List<S4TerritoryWindow>{new S4TerritoryWindow()};
        public S4TerritoryBenefits Benefits=new S4TerritoryBenefits();
        // Отсутствие флагов в старом документе сохраняет авторские значения.
        // Новый editor intent без соответствующих полей явно включает привязку к глобальному профилю.
        public bool UseGlobalBenefits, UseGlobalWindows, UseGlobalGeometry;
        public S4TerritoryDefinition Copy()
        {
            var n=(S4TerritoryDefinition)MemberwiseClone();
            n.Windows=Windows.Select(x=>x.Copy()).ToList();n.Benefits=Benefits.Copy();return n;
        }
    }

    [Serializable] public sealed class S4TerritoryRewardSettings
    {
        public decimal ZonePointsPerSecond=0.1m, UsefulPointsPerSecond=0.2m, DamagePointsPerHp=0.1m;
        public decimal KillPoints=20, HealPointsPerHp=0.1m, RescuePoints=30, MinimumPoints=100;
        public int TopCount=5, MoneyBase=100, MoneyCap=2000, XpBase=50, XpCap=1000;
        public decimal MoneyPerPoint=0.5m, XpPerPoint=0.2m, WinnerMultiplier=1.25m;
        public int WinnerReputation=5, OtherReputation=2;
        public string ReputationNpcId=S3ProgressRules.RegistrarNpcId;
        public S1ItemTemplate ItemTemplate=S1ItemTemplate.Medkit;
        public decimal SecondItemPoints=500;
        public int FirstItemCount=1, SecondItemCount=2;
        public List<S3AccessGrant> WinnerAccess=new List<S3AccessGrant>(), OtherAccess=new List<S3AccessGrant>();
        public S4TerritoryRewardSettings Copy()
        {
            var n=(S4TerritoryRewardSettings)MemberwiseClone();
            n.WinnerAccess=WinnerAccess.Select(x=>x.Copy()).ToList();n.OtherAccess=OtherAccess.Select(x=>x.Copy()).ToList();return n;
        }
    }

    [Serializable] public sealed class S4TerritorySettings
    {
        public int FactionLimit=5, SquadLimit=2, MaximumParallelMainBattles=1;
        public long DeclarationFee=3000, MinimumLeadMilliseconds=86400000, PlanningHorizonMilliseconds=604800000;
        public long RestMilliseconds=86400000, BattleMilliseconds=2700000;
        public decimal MaximumProgress=100, ProgressPerDifferencePerSecond=0.2m;
        public int MaximumCountDifference=5;
        public S4TerritoryRewardSettings Rewards=new S4TerritoryRewardSettings();
        public double DefaultRadius=60, DefaultLowerOffset=-10, DefaultUpperOffset=20;
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling=Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public List<S4TerritoryWindow> DefaultWindows=new List<S4TerritoryWindow>{new S4TerritoryWindow()};
        public S4TerritoryBenefits DefaultBenefits=new S4TerritoryBenefits();
        public S4TerritorySettings Copy()
        {
            var n=(S4TerritorySettings)MemberwiseClone();n.Rewards=Rewards.Copy();
            n.DefaultWindows=DefaultWindows.Select(x=>x.Copy()).ToList();n.DefaultBenefits=DefaultBenefits.Copy();return n;
        }
        public void Validate()
        {
            if(FactionLimit<0||SquadLimit<0||MaximumParallelMainBattles<1||DeclarationFee<0||MinimumLeadMilliseconds<0||
                PlanningHorizonMilliseconds<MinimumLeadMilliseconds||RestMilliseconds<0||BattleMilliseconds<1||
                MaximumProgress<=0||ProgressPerDifferencePerSecond<=0||MaximumCountDifference<1||Rewards==null)
                throw new InvalidOperationException("S4_TERRITORY_SETTINGS: недопустимый профиль");
            if(double.IsNaN(DefaultRadius)||double.IsInfinity(DefaultRadius)||DefaultRadius<=0||
                double.IsNaN(DefaultLowerOffset)||double.IsInfinity(DefaultLowerOffset)||
                double.IsNaN(DefaultUpperOffset)||double.IsInfinity(DefaultUpperOffset)||DefaultLowerOffset>=DefaultUpperOffset||
                DefaultWindows==null||DefaultWindows.Count==0||DefaultWindows.Any(x=>x==null||x.StartMinute<0||x.EndMinute>1440||x.StartMinute>=x.EndMinute)||
                DefaultBenefits==null||DefaultBenefits.CaptureMoney<0||DefaultBenefits.CaptureGroupXp<0||DefaultBenefits.MoneyPerHour<0||DefaultBenefits.GroupXpPerHour<0||
                DefaultBenefits.PayoutPeriodMilliseconds<60000||DefaultBenefits.PayoutPeriodMilliseconds>2592000000L||DefaultBenefits.SupplyBonusPercent<0)
                throw new InvalidOperationException("S4_TERRITORY_DEFAULTS: недопустимый профиль территории");
            var windows=DefaultWindows.OrderBy(x=>x.StartMinute).ToArray();
            for(int i=1;i<windows.Length;i++)if(windows[i].StartMinute<windows[i-1].EndMinute)
                throw new InvalidOperationException("S4_TERRITORY_DEFAULTS: пересекающиеся окна");
            var r=Rewards;
            if(r.ZonePointsPerSecond<0||r.UsefulPointsPerSecond<0||r.DamagePointsPerHp<0||r.KillPoints<0||r.HealPointsPerHp<0||
                r.RescuePoints<0||r.MinimumPoints<0||r.TopCount<1||r.MoneyBase<0||r.MoneyCap<r.MoneyBase||r.XpBase<0||r.XpCap<r.XpBase||
                r.MoneyPerPoint<0||r.XpPerPoint<0||r.WinnerMultiplier<0||r.WinnerReputation<0||r.OtherReputation<0||
                r.WinnerReputation>2000||r.OtherReputation>2000||string.IsNullOrWhiteSpace(r.ReputationNpcId)||
                !Enum.IsDefined(typeof(S1ItemTemplate),r.ItemTemplate)||r.SecondItemPoints<r.MinimumPoints||r.FirstItemCount<0||
                r.SecondItemCount<r.FirstItemCount||r.WinnerAccess==null||r.OtherAccess==null||
                r.WinnerAccess.Concat(r.OtherAccess).Any(x=>x==null||string.IsNullOrWhiteSpace(x.Key)||x.DurationSeconds<0))
                throw new InvalidOperationException("S4_TERRITORY_REWARDS: недопустимый профиль наград");
        }
    }

    [Serializable] public sealed class S4TerritoryIncomeAccount
    {
        public Guid GroupId;
        // ЦЕЛЫЕ числители; единый знаменатель IncomeHourMilliseconds. Decimal сохраняет их без потери долей.
        public decimal MoneyMilliseconds, XpMilliseconds;
        public long PaidMoney, PaidBaseXp, DroppedMoney, ForfeitedBaseXp;
    }
    [Serializable] public sealed class S4Territory
    {
        public S4TerritoryDefinition Definition;
        public Guid OwnerGroupId;
        public long CreatedUnixMilliseconds, RestUntilUnixMilliseconds, IncomeThroughUnixMilliseconds, NextPayoutUnixMilliseconds;
        public List<S4TerritoryIncomeAccount> Income=new List<S4TerritoryIncomeAccount>();
    }
    [Serializable] public sealed class S4TerritoryAlliance
    {
        public Guid GroupId, InviterId;
        public S4TerritorySide Side;
        public long InvitedUnixMilliseconds, ConfirmedUnixMilliseconds;
        public bool Confirmed, Withdrawn;
    }
    [Serializable] public sealed class S4TerritorySideContribution
    {
        public decimal Points;
        public long ZoneMilliseconds, DamageMilliHp, HealMilliHp, Kills, Rescues;
        public decimal UsefulMilliseconds;
    }
    [Serializable] public sealed class S4TerritoryContribution
    {
        public Guid CharacterId;
        public S4TerritorySide LastSide;
        public long LastUnixMilliseconds;
        public S4TerritorySideContribution Attacker=new S4TerritorySideContribution(), Defender=new S4TerritorySideContribution();
    }
    [Serializable] public sealed class S4TerritoryBattle
    {
        public Guid Id, TerritoryId, AttackerGroupId, DefenderGroupId, DeclaredBy, OwnerAfter;
        public S4TerritoryBattleStatus Status;
        public S4TerritoryOutcome Outcome;
        public long DeclaredUnixMilliseconds, ScheduledUnixMilliseconds, NotBeforeUnixMilliseconds, StartedUnixMilliseconds;
        public long CompletedUnixMilliseconds, RemainingMilliseconds, FeePaid, LastReminderForUnixMilliseconds;
        public decimal Progress, MaximumProgress, ProgressPerDifferencePerSecond;
        public int MaximumCountDifference;
        public string QueueReason="";
        public bool WasStarted, FeeRefunded;
        public S4TerritoryRewardSettings Rewards;
        public List<S4TerritoryAlliance> Alliances=new List<S4TerritoryAlliance>();
        public List<S4TerritoryContribution> Contributions=new List<S4TerritoryContribution>();
        public List<Guid> RewardRightIds=new List<Guid>();
    }
    [Serializable] public sealed class S4TerritoryGroupLimit { public Guid GroupId; public int Limit; }
    [Serializable] public sealed class S4TerritoryReceipt
    {
        public Guid OperationId, ActorId, EntityId;
        public long CreatedUnixMilliseconds;
        public string Fingerprint="", Message="";
    }
    [Serializable] public sealed class S4TerritoryEventReceipt { public Guid EventId; public string Fingerprint=""; }
    [Serializable] public sealed class S4TerritoryRewardRight
    {
        public Guid Id, BattleId, CharacterId, DeliveryOperationId;
        public S4TerritorySide FinalSide;
        public decimal Points;
        public bool WinningSide;
        public int GroupBonusPercent;
        public long GrantedUnixMilliseconds, DeliveredUnixMilliseconds;
        // Payload закрепляется в commit результата. Не пересчитывать при доставке/входе/смене группы.
        public S3QuestReward Reward;
        public Dictionary<string,int> ItemsClaimed=new Dictionary<string,int>();
    }
    [Serializable] public sealed class S4TerritoryState
    {
        public int Format=1;
        public Guid ServerId, RunId;
        public long BootUnixMilliseconds, LastAdvanceUptimeMilliseconds;
        public List<S4Territory> Territories=new List<S4Territory>();
        public List<S4TerritoryBattle> Battles=new List<S4TerritoryBattle>();
        public List<S4TerritoryGroupLimit> GroupLimits=new List<S4TerritoryGroupLimit>();
        public List<S4TerritoryRewardRight> RewardRights=new List<S4TerritoryRewardRight>();
        public List<S4TerritoryReceipt> Receipts=new List<S4TerritoryReceipt>();
        public List<S4TerritoryEventReceipt> ContributionEvents=new List<S4TerritoryEventReceipt>();
    }

    // Эти объекты создаёт сервер. Они НЕ DTO клиентского запроса.
    public sealed class S4TerritoryActor
    {
        public Guid CharacterId;
        public double X,Y,Z;
        public bool Connected, Alive, Conscious, InVehicle;
    }
    public sealed class S4TerritoryObservation
    {
        public long FromUptimeMilliseconds, ToUptimeMilliseconds;
        // Членство, флаги допуска и позиции достоверны на ВСЁМ полуинтервале [from,to).
        // Пересечение границы/смена членства/смерть/посадка делят наблюдение на сервере.
        public List<S4TerritoryActor> Actors=new List<S4TerritoryActor>();
    }
    public sealed class S4TerritoryContext
    {
        public Guid ServerId, RunId, SystemActorId;
        public long BootUnixMilliseconds, UptimeMilliseconds;
        public S3SocietySettings Society;
        public long CombatPeriodSeconds=120;
        public HashSet<Guid> Administrators=new HashSet<Guid>();
        public List<S4TerritoryActor> CurrentActors=new List<S4TerritoryActor>();
        public List<S4TerritoryObservation> Observations=new List<S4TerritoryObservation>();
        // UTC фиксируется при boot; ход внутри запуска — проверенный monotonic, без DateTime.Now внутри rules.
        public long NowUnixMilliseconds => checked(BootUnixMilliseconds+UptimeMilliseconds);
    }
    [Serializable] public sealed class S4TerritoryCommand
    {
        public S4TerritoryAction Action;
        public Guid TerritoryId, BattleId, GroupId, TargetGroupId, RewardRightId, EventId, EventActorId, EventTargetId;
        public S4TerritorySide Side;
        public long ScheduledUnixMilliseconds, MilliHp;
        public int Limit;
        public bool Killed;
        public S4TerritoryContributionKind ContributionKind;
        public S4TerritoryDefinition Definition;
        public List<Guid> AwardIds=new List<Guid>();
        public List<S3RewardChoice> Choices=new List<S3RewardChoice>();
    }
    public sealed class S4TerritoryNotice
    {
        public Guid Id, BattleId, TerritoryId;
        public string Kind="", Message="";
        public long UnixMilliseconds;
        // Только online в момент события. После commit отправить, после рестарта не догонять.
        public List<Guid> OnlineRecipients=new List<Guid>();
    }
    public sealed class S4TerritoryResult
    {
        public Guid EntityId;
        public string Message="";
        public bool Replayed;
        public List<S4TerritoryNotice> Notices=new List<S4TerritoryNotice>();
    }
    public sealed class S4TerritoryPublicBattle
    {
        public Guid Id,TerritoryId,AttackerGroupId,DefenderGroupId,OwnerAfter;
        public S4TerritoryBattleStatus Status;
        public S4TerritoryOutcome Outcome;
        public long DeclaredUnixMilliseconds,ScheduledUnixMilliseconds,NotBeforeUnixMilliseconds,StartedUnixMilliseconds,CompletedUnixMilliseconds;
        public string QueueReason;
        public List<Guid> AttackerAllies=new List<Guid>(),DefenderAllies=new List<Guid>();
    }
    public sealed class S4TerritoryPublicTerritory
    {
        public S4TerritoryDefinition Definition;
        public Guid OwnerGroupId;
        public long RestUntilUnixMilliseconds;
    }
    public sealed class S4TerritoryServiceAccess
    {
        public Guid TerritoryId,OwnerGroupId;
        public bool SpawnAvailable,NpcAvailable,SupplyAvailable;
        public string MainNpcId="",Reason="";
        public int SupplyBonusPercent;
    }
}
