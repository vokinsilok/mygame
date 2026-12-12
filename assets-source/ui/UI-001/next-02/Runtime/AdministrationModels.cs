using System;

namespace DevGame.Presentation
{
    [Serializable] public sealed class AdminSettingSnapshot
    {
        public string Key = "", Name = "", Unit = "", Effect = "";
        public decimal Value, Minimum, Maximum;
        public UiPermissionSnapshot Change = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class AdminRoleOptionSnapshot
    {
        public int Bit;
        public string Name = "";
        public UiPermissionSnapshot Change = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class AdminTargetSnapshot
    {
        public string PublicId = "", Callsign = "";
        public bool RightsKnown, BalanceKnown;
        public int Rights;
        public long Balance;
        public UiPermissionSnapshot ChangeRights = new UiPermissionSnapshot(), ChangeBalance = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class AdminAuditSnapshot
    {
        public string Time = "", Actor = "", Action = "", Reason = "", Before = "", After = "";
    }
    [Serializable] public sealed class AdministrationSnapshot
    {
        public ViewState State = ViewState.Loading;
        public long Revision;
        public string WorldName = "", Message = "";
        public bool HasMore;
        public AdminSettingSnapshot[] Settings = Array.Empty<AdminSettingSnapshot>();
        public AdminRoleOptionSnapshot[] RoleOptions = Array.Empty<AdminRoleOptionSnapshot>();
        public AdminAuditSnapshot[] Audit = Array.Empty<AdminAuditSnapshot>();
        public UiPermissionSnapshot TargetReview = new UiPermissionSnapshot(), AuditRead = new UiPermissionSnapshot();
    }
    public enum AdministrationIntentKind { ChangeSetting, ChangeRoles, ChangeBalance }
    public readonly struct AdministrationIntent
    {
        public readonly long LocalRequestId, Revision;
        public readonly AdministrationIntentKind Kind;
        public readonly string Key, RecipientPublicId, Reason;
        public readonly decimal Value;
        public readonly int Rights, Balance;
        public AdministrationIntent(long id, AdministrationIntentKind kind, long revision, string key, string recipient, string reason, decimal value = 0, int rights = 0, int balance = 0)
        { LocalRequestId = id; Kind = kind; Revision = revision; Key = key; RecipientPublicId = recipient; Reason = reason; Value = value; Rights = rights; Balance = balance; }
    }
}
