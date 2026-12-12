using System;

namespace DevGame.Presentation
{
    public enum TerritorySection { Territories, Schedule, History, Rewards }
    public enum TerritoryInput { None, MoscowStart, ItemQuantity }

    // DTO представления. Идентификаторы никогда не выводятся вместо названия.
    [Serializable] public sealed class TerritoryMenuSnapshot
    {
        public ViewState State = ViewState.Loading;
        public string Message = "Получаем сведения о территориях…";
        public string Revision = "";
        public long PreparationRemainingMilliseconds;
        public TerritorySiteSnapshot[] Territories = Array.Empty<TerritorySiteSnapshot>();
        public TerritoryBattleSnapshot[] Schedule = Array.Empty<TerritoryBattleSnapshot>();
        public TerritoryBattleSnapshot[] History = Array.Empty<TerritoryBattleSnapshot>();
        public TerritoryRewardSnapshot[] Rewards = Array.Empty<TerritoryRewardSnapshot>();
        public TerritoryPageSnapshot SchedulePage = new TerritoryPageSnapshot();
        public TerritoryPageSnapshot HistoryPage = new TerritoryPageSnapshot();
        public TerritoryPageSnapshot RewardsPage = new TerritoryPageSnapshot();
        public TerritoryAllianceSnapshot Alliance = new TerritoryAllianceSnapshot();
        public bool Pending, RetryAvailable;
        public string PendingCaption = "";
    }
    [Serializable] public sealed class TerritoryPageSnapshot
    {
        public int Offset, Count, Total = -1;
        public bool HasMore;
    }
    [Serializable] public sealed class TerritoryAllianceSnapshot
    {
        public string BattleId = "", Query = "";
        public TerritoryPageSnapshot Page = new TerritoryPageSnapshot();
        public TerritoryActionSnapshot[] Options = Array.Empty<TerritoryActionSnapshot>();
    }
    [Serializable] public sealed class TerritorySiteSnapshot
    {
        public string Id = "", Name = "", Owner = "", Windows = "", Benefits = "";
        public double X, Z, Radius, HalfWidth, HalfDepth;
        public bool IsBox, HasGeometry;
        public long RestUntilUnixMilliseconds;
        public TerritoryActionSnapshot[] Actions = Array.Empty<TerritoryActionSnapshot>();
    }
    [Serializable] public sealed class TerritoryBattleSnapshot
    {
        public string Id = "", TerritoryId = "", Territory = "", Attacker = "", Defender = "";
        public string Status = "", Outcome = "", QueueReason = "", AttackerAllies = "", DefenderAllies = "";
        public long ScheduledUnixMilliseconds, NotBeforeUnixMilliseconds, CompletedUnixMilliseconds;
        public bool HasProgress;
        public float Progress, Maximum;
        public TerritoryActionSnapshot[] Actions = Array.Empty<TerritoryActionSnapshot>();
    }
    [Serializable] public sealed class TerritoryRewardSnapshot
    {
        public string Id = "", Territory = "", Side = "", ExtraAwards = "";
        public long GrantedUnixMilliseconds, DeliveredUnixMilliseconds, Money, GeneralXp;
        public decimal Points;
        public TerritoryRewardItemSnapshot[] Items = Array.Empty<TerritoryRewardItemSnapshot>();
    }
    [Serializable] public sealed class TerritoryRewardItemSnapshot
    {
        public string Id = "", Name = "";
        public int Remaining;
        public long UnitWeightGrams = -1;
        public TerritoryActionSnapshot Claim;
    }
    [Serializable] public sealed class TerritoryActionSnapshot
    {
        public string Key = "", Caption = "", Target = "", Reason = "", Effect = "", Warning = "";
        public string PaymentSource = "", Revision = "";
        public bool Allowed, HasPrice, PriceBound;
        public long Price, MinimumStartUnixMilliseconds, MaximumStartUnixMilliseconds;
        public int MaximumQuantity;
        public long UnitWeightGrams = -1;
        public TerritoryInput Input;
    }
    // Событие формы содержит выбор пользователя. Bridge заново сверяет admission.
    public sealed class TerritoryIntent
    {
        public string ActionKey, Revision;
        public long StartUnixMilliseconds;
        public int Quantity;
    }
    public sealed class TerritoryAlliancePageIntent
    {
        public string BattleId, Query;
        public int Offset;
    }
    public sealed class TerritoryPageIntent
    {
        public TerritorySection Section;
        public int Offset;
    }
}
