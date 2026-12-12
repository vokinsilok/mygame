using System;

namespace DevGame.Presentation
{
    [Serializable] public sealed class PublicGroupSnapshot
    {
        public string Id = "", Name = "", Tag = "", Kind = "", Recruitment = "", Message = "";
        public UiPermissionSnapshot Join = new UiPermissionSnapshot(), Apply = new UiPermissionSnapshot(), AcceptInvitation = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class GroupMemberSnapshot
    {
        public string PublicId = "", Callsign = "", Rank = "";
        public UiPermissionSnapshot Kick = new UiPermissionSnapshot(), TransferLeadership = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class GroupApplicationSnapshot
    {
        public string PublicId = "", Callsign = "";
        public UiPermissionSnapshot Approve = new UiPermissionSnapshot(), Reject = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class CurrentGroupSnapshot
    {
        public string Id = "", Name = "", Tag = "", Kind = "", TreasuryLimit = "", PendingRefunds = "";
        public long Treasury;
        public bool TradeFunding;
        public GroupMemberSnapshot[] Members = Array.Empty<GroupMemberSnapshot>();
        public GroupApplicationSnapshot[] Applications = Array.Empty<GroupApplicationSnapshot>();
        public UiPermissionSnapshot Invite = new UiPermissionSnapshot(), Deposit = new UiPermissionSnapshot(), Withdraw = new UiPermissionSnapshot(), SetTradeFunding = new UiPermissionSnapshot(), Leave = new UiPermissionSnapshot(), Dissolve = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class GroupDeskSnapshot
    {
        public ViewState State = ViewState.Loading;
        public string Revision = "", Message = "", OwnCallsign = "";
        public bool HasMore;
        public CurrentGroupSnapshot Current;
        public PublicGroupSnapshot[] PublicGroups = Array.Empty<PublicGroupSnapshot>();
    }
    public enum GroupIntentKind { JoinOpen, ApplyToJoin, AcceptInvitation, Invite, ApproveApplication, RejectApplication, Kick, TransferLeadership, Deposit, Withdraw, SetTradeFunding, Leave, Dissolve }
    public readonly struct GroupIntent
    {
        public readonly long LocalRequestId;
        public readonly GroupIntentKind Kind;
        public readonly string Revision, GroupId, RecipientPublicId;
        public readonly int Amount;
        public readonly bool Enabled;
        public GroupIntent(long localRequestId, GroupIntentKind kind, string revision, string groupId, string recipientPublicId = "", int amount = 0, bool enabled = false)
        { LocalRequestId = localRequestId; Kind = kind; Revision = revision; GroupId = groupId; RecipientPublicId = recipientPublicId; Amount = amount; Enabled = enabled; }
    }
}
