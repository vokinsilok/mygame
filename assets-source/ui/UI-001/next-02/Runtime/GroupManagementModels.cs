using System;

namespace DevGame.Presentation
{
    public enum UiGroupRecruitment { Invitation, Application, Open }
    public enum UiGroupKind { Faction, Squad }
    [Serializable] public sealed class GroupRankSnapshot
    {
        public string Id = "", Name = "";
        public int Permissions;
        public UiPermissionSnapshot Edit = new UiPermissionSnapshot(), Assign = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class GroupRankMemberSnapshot
    {
        public string PublicId = "", Callsign = "", CurrentRankId = "", CurrentRankName = "";
        public bool RankKnown;
        public UiPermissionSnapshot Assign = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class GroupRightOptionSnapshot
    {
        public int Bit;
        public string Name = "";
        public UiPermissionSnapshot Change = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class GroupManagementSnapshot
    {
        public ViewState State = ViewState.Loading;
        public string Revision = "", GroupId = "", Name = "", Tag = "", Message = "", CreationRequirements = "";
        public UiGroupRecruitment Recruitment;
        public bool HasMore;
        public GroupRankSnapshot[] Ranks = Array.Empty<GroupRankSnapshot>();
        public GroupRankMemberSnapshot[] Members = Array.Empty<GroupRankMemberSnapshot>();
        public GroupRightOptionSnapshot[] Rights = Array.Empty<GroupRightOptionSnapshot>();
        public UiPermissionSnapshot Rename = new UiPermissionSnapshot(), ChangeRecruitment = new UiPermissionSnapshot(), CreateRank = new UiPermissionSnapshot(), CreateGroup = new UiPermissionSnapshot();
    }
    public enum GroupManagementIntentKind { Rename, Recruitment, DefineRank, AssignRank }
    public readonly struct GroupManagementIntent
    {
        public readonly long LocalRequestId;
        public readonly GroupManagementIntentKind Kind;
        public readonly string Revision, GroupId, Name, Tag, RankId, RecipientPublicId;
        public readonly int Permissions;
        public readonly UiGroupRecruitment Recruitment;
        public GroupManagementIntent(long id, GroupManagementIntentKind kind, string revision, string group, string name = "", string tag = "", string rank = "", string recipient = "", int permissions = 0, UiGroupRecruitment recruitment = UiGroupRecruitment.Invitation)
        { LocalRequestId = id; Kind = kind; Revision = revision; GroupId = group; Name = name; Tag = tag; RankId = rank; RecipientPublicId = recipient; Permissions = permissions; Recruitment = recruitment; }
    }
    public readonly struct GroupCreationDraft
    {
        public readonly string Revision, Name, Tag;
        public readonly UiGroupKind Kind;
        public GroupCreationDraft(string revision, string name, string tag, UiGroupKind kind) { Revision = revision; Name = name; Tag = tag; Kind = kind; }
    }
}
