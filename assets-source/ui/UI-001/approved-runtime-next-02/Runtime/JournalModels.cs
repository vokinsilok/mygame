using System;

namespace DevGame.Presentation
{
    [Serializable] public sealed class QuestOfferSnapshot
    {
        public string Id = "", Title = "", Description = "", RewardSummary = "", Requirements = "";
        public bool Group;
        public UiPermissionSnapshot Accept = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class QuestObjectiveSnapshot
    {
        public string Id = "", Title = "", Requirements = "";
        public long Count, Required;
        public bool AcceptsItems;
        public UiPermissionSnapshot Submit = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class QuestRunSnapshot
    {
        public string Id = "", Title = "", Description = "", Status = "";
        public bool Group;
        public QuestObjectiveSnapshot[] Objectives = Array.Empty<QuestObjectiveSnapshot>();
        public UiPermissionSnapshot Complete = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class SubmissionItemSnapshot
    {
        public string Id = "", Name = "", Provenance = "";
        public int Quantity;
    }
    [Serializable] public sealed class RewardItemSnapshot
    {
        // Id — ID строки права награды, не UID вещи инвентаря.
        public string Id = "", Name = "";
        public int Remaining;
        public UiPermissionSnapshot Claim = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class QuestRewardSnapshot
    {
        public string Id = "", Title = "", Settlement = "";
        public RewardItemSnapshot[] Items = Array.Empty<RewardItemSnapshot>();
    }
    [Serializable] public sealed class JournalSnapshot
    {
        public ViewState State = ViewState.Loading;
        public string Revision = "", Message = "", QuestLimit = "";
        public bool HasMore;
        public bool GroupAccess; // Отзывается сразу при утрате текущего членства, не касается личных прав наград.
        public QuestOfferSnapshot[] Offers = Array.Empty<QuestOfferSnapshot>();
        public QuestRunSnapshot[] Runs = Array.Empty<QuestRunSnapshot>();
        public QuestRewardSnapshot[] Rewards = Array.Empty<QuestRewardSnapshot>();
        public SubmissionItemSnapshot[] SubmissionItems = Array.Empty<SubmissionItemSnapshot>();
    }
    public enum QuestIntentKind { Accept, Submit, Complete, Claim }
    public readonly struct QuestIntent
    {
        // Локальный корреляционный номер. НЕ Operation GUID; адаптер сохраняет Operation/payload.
        public readonly long LocalRequestId;
        public readonly QuestIntentKind Kind;
        public readonly string Revision, QuestId, RunId, ObjectiveId, RewardId, ItemId;
        public readonly int Quantity;
        public readonly bool Group;
        public QuestIntent(long localRequestId, QuestIntentKind kind, string revision, string questId = "", string runId = "", string objectiveId = "", string rewardId = "", string itemId = "", int quantity = 0, bool group = false)
        { LocalRequestId = localRequestId; Kind = kind; Revision = revision; QuestId = questId; RunId = runId; ObjectiveId = objectiveId; RewardId = rewardId; ItemId = itemId; Quantity = quantity; Group = group; }
    }
}
