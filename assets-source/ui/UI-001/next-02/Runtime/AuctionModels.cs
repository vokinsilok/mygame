using System;

namespace DevGame.Presentation
{
    public enum AuctionLotKind { FixedPrice, Bidding }
    public enum AuctionLotState { Active, PendingCollection, Issued, Deleted }
    [Serializable] public sealed class AuctionLotSnapshot
    {
        public string Id = "", Title = "", SellerCallsign = "", Ends = "", HeldForThisLot = "", MinimumBid = "", StorageDeadline = "";
        public long Version;
        public AuctionLotKind Kind;
        public AuctionLotState Status;
        public int Initial, Bid, Buyout;
        public bool Own, Recipient;
        public UiPermissionSnapshot BidPermission = new UiPermissionSnapshot(), BuyPermission = new UiPermissionSnapshot(), CancelPermission = new UiPermissionSnapshot(), CollectPermission = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class AuctionListingItemSnapshot
    {
        public string Id = "", Name = "", Condition = "";
        public UiPermissionSnapshot List = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class AuctionSnapshot
    {
        public ViewState State = ViewState.Loading;
        public string Revision = "", Message = "", ReservedTotal = "";
        public bool HasMore;
        public AuctionLotSnapshot[] Lots = Array.Empty<AuctionLotSnapshot>();
        public AuctionListingItemSnapshot[] OwnItems = Array.Empty<AuctionListingItemSnapshot>();
    }
    public readonly struct AuctionListingDraft
    {
        public readonly string Revision, ItemId;
        public readonly AuctionLotKind Kind;
        public readonly int Initial, Buyout, DurationSeconds;
        public AuctionListingDraft(string revision, string itemId, AuctionLotKind kind, int initial, int buyout, int duration)
        { Revision = revision; ItemId = itemId; Kind = kind; Initial = initial; Buyout = buyout; DurationSeconds = duration; }
        internal bool Same(AuctionListingDraft other) => Revision == other.Revision && ItemId == other.ItemId && Kind == other.Kind && Initial == other.Initial && Buyout == other.Buyout && DurationSeconds == other.DurationSeconds;
    }
    [Serializable] public sealed class AuctionListingTermsSnapshot
    {
        // Опциональные серверные условия. Нельзя заполнять выдуманной комиссией.
        public bool Authoritative;
        public int Fee;
        public string SaleCommission = "", Terms = "";
        public UiPermissionSnapshot Confirm = new UiPermissionSnapshot();
    }
    public enum AuctionIntentKind { List, Bid, Buy, Cancel, Collect }
    public readonly struct AuctionIntent
    {
        public readonly long LocalRequestId, LotVersion;
        public readonly AuctionIntentKind Kind;
        public readonly string Revision, LotId, ItemId;
        public readonly int Amount, Initial, Buyout, DurationSeconds;
        public readonly AuctionLotKind LotKind;
        public AuctionIntent(long id, AuctionIntentKind kind, string revision, string lotId = "", long version = 0, int amount = 0, string itemId = "", AuctionLotKind lotKind = AuctionLotKind.FixedPrice, int initial = 0, int buyout = 0, int duration = 0)
        { LocalRequestId = id; Kind = kind; Revision = revision; LotId = lotId; LotVersion = version; Amount = amount; ItemId = itemId; LotKind = lotKind; Initial = initial; Buyout = buyout; DurationSeconds = duration; }
    }
    [Serializable] public sealed class AuctionWarningSnapshot
    {
        public string LotId = "", Token = "", Message = "";
        public int Kind;
        public bool Blocks;
    }
    public readonly struct WarningPaintedIntent
    {
        public readonly string LotId, Token;
        public readonly int Kind;
        public WarningPaintedIntent(string lot, int kind, string token) { LotId = lot; Kind = kind; Token = token; }
    }
}
