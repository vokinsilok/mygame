using System;

namespace DevGame.Presentation
{
    public enum StorageContainerKind { Personal, Warehouse, Cupboard }
    public enum StorageIntentKind { Deposit, Withdraw, FirstPersonalDeposit }
    [Serializable] public sealed class StoredItemSnapshot
    {
        public string Id = "", Name = "";
        public int Quantity;
        public UiPermissionSnapshot Withdraw = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class StorageContainerSnapshot
    {
        public string Id = "", Title = "", AccessPointId = "", AccessPointName = "", BunkerId = "", EquipmentId = "", AccessReason = "";
        public StorageContainerKind Kind;
        public bool CanRead, HasMore;
        public long WeightGrams, CapacityGrams;
        public UiPermissionSnapshot Deposit = new UiPermissionSnapshot();
        public StoredItemSnapshot[] Items = Array.Empty<StoredItemSnapshot>();
    }
    [Serializable] public sealed class StorageSnapshot
    {
        public ViewState State = ViewState.Loading;
        public string Revision = "", Message = "", FirstPersonalPointId = "", FirstPersonalPointName = "";
        public bool HasMore;
        public StorageContainerSnapshot[] Containers = Array.Empty<StorageContainerSnapshot>();
        public ItemSnapshot[] OwnItems = Array.Empty<ItemSnapshot>();
        public UiPermissionSnapshot FirstPersonalDeposit = new UiPermissionSnapshot();
    }
    public readonly struct StorageIntent
    {
        public readonly long LocalRequestId;
        public readonly StorageIntentKind Kind;
        public readonly StorageContainerKind ContainerKind;
        public readonly string Revision, ContainerId, ItemId, PointId, BunkerId, EquipmentId;
        public StorageIntent(long localRequestId, StorageIntentKind kind, StorageContainerKind containerKind, string revision, string containerId, string itemId, string pointId, string bunkerId = "", string equipmentId = "")
        { LocalRequestId = localRequestId; Kind = kind; ContainerKind = containerKind; Revision = revision; ContainerId = containerId; ItemId = itemId; PointId = pointId; BunkerId = bunkerId; EquipmentId = equipmentId; }
    }
}
