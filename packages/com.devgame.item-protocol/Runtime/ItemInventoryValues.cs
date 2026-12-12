using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DevGame.ItemProtocol
{
    public enum ItemNodeStatus { Active, Quarantined, EscrowEmpty }
    public sealed class ItemNode
    {
        public Guid Uid { get; }
        public string Kind { get; }
        public string TypeId { get; }
        public long? CatalogRevision { get; }
        public int Quantity { get; }
        public long ReservedQuantity { get; }
        public long EscrowQuantity { get; }
        public long UnitMassGrams { get; }
        public int ConditionBasisPoints { get; }
        public string Slot { get; }
        public ItemNodeStatus Status { get; }
        public long Version { get; }
        public Guid? ParentUid { get; }
        public bool AvailableForOrdinaryUse => Status == ItemNodeStatus.Active && Quantity > ReservedQuantity && EscrowQuantity == 0;
        internal ItemNode(Guid uid, string kind, string type, long? catalog, int quantity, long reserved, long escrow, long mass, int condition, string slot, ItemNodeStatus status, long version, Guid? parent)
        { Uid = uid; Kind = kind; TypeId = type; CatalogRevision = catalog; Quantity = quantity; ReservedQuantity = reserved; EscrowQuantity = escrow; UnitMassGrams = mass; ConditionBasisPoints = condition; Slot = slot; Status = status; Version = version; ParentUid = parent; }
    }
    public sealed class ItemPage
    {
        public int SchemaVersion { get; }
        public Guid RootUid { get; }
        public long RootVersion { get; }
        public Guid? BodyId { get; }
        public IReadOnlyList<ItemNode> Items { get; }
        public Guid? NextCursor { get; }
        // V1 body wire не содержит общую массу; отсутствие не заменяется нулём.
        public long? TotalMassGrams { get; }
        internal ItemPage(int version, Guid root, long rootVersion, Guid? body, IEnumerable<ItemNode> items, Guid? cursor, long? mass)
        { SchemaVersion = version; RootUid = root; RootVersion = rootVersion; BodyId = body; Items = Array.AsReadOnly(items.ToArray()); NextCursor = cursor; TotalMassGrams = mass; }
    }
    public sealed class ItemMutation
    {
        internal readonly JObject Body;
        public string Kind => (string)Body["kind"];
        private ItemMutation(string kind, Guid uid, long version, JObject extra)
        {
            ItemJson.Need(version >= 1); Body = new JObject { ["kind"] = kind, ["uid"] = uid.ToString("D"), ["expected_version"] = ItemJson.Long(version, 1) };
            foreach (var p in extra.Properties()) Body.Add(p.Name, p.Value.DeepClone());
        }
        public static ItemMutation Split(Guid uid, long version, int quantity, Guid destination, long destinationVersion)
        { ItemJson.Need(quantity >= 1 && quantity <= 1000000 && destinationVersion >= 1); return new ItemMutation("split", uid, version, new JObject { ["quantity"] = quantity, ["destination_uid"] = destination.ToString("D"), ["expected_destination_version"] = ItemJson.Long(destinationVersion, 1) }); }
        public static ItemMutation Merge(Guid uid, long version, int quantity, Guid target, long targetVersion)
        { ItemJson.Need(quantity >= 1 && quantity <= 1000000 && targetVersion >= 1); return new ItemMutation("merge", uid, version, new JObject { ["quantity"] = quantity, ["target_uid"] = target.ToString("D"), ["expected_target_version"] = ItemJson.Long(targetVersion, 1) }); }
        public static ItemMutation Equip(Guid uid, long version, string slot)
        { ItemJson.Enum(new JValue(slot), "hands", "head", "torso", "legs", "feet", "back", "radio"); return new ItemMutation("equip", uid, version, new JObject { ["slot"] = slot }); }
        public static ItemMutation Unequip(Guid uid, long version, Guid destination, long destinationVersion)
        { ItemJson.Need(destinationVersion >= 1); return new ItemMutation("unequip", uid, version, new JObject { ["destination_uid"] = destination.ToString("D"), ["expected_destination_version"] = ItemJson.Long(destinationVersion, 1) }); }
    }
    public sealed class ItemMutationResult
    {
        public Guid OperationId { get; }
        public IReadOnlyDictionary<Guid, long> Versions { get; }
        public IReadOnlyDictionary<Guid, long> RootVersions { get; }
        public IReadOnlyList<Guid> CreatedUids { get; }
        public IReadOnlyList<Guid> RetiredUids { get; }
        internal ItemMutationResult(Guid operation, IDictionary<Guid, long> versions, IDictionary<Guid, long> roots, Guid[] created, Guid[] retired)
        { OperationId = operation; Versions = new ReadOnlyDictionary<Guid, long>(new Dictionary<Guid, long>(versions)); RootVersions = new ReadOnlyDictionary<Guid, long>(new Dictionary<Guid, long>(roots)); CreatedUids = Array.AsReadOnly((Guid[])created.Clone()); RetiredUids = Array.AsReadOnly((Guid[])retired.Clone()); }
    }
    /// <summary>Серверное свидетельство доступа к телу; само DTO не является разрешением.</summary>
    public sealed class ItemWorldProof
    {
        internal readonly JObject Body;
        public ItemWorldProof(string mapId, string mapRevision, string mapSha256, string vitalsConfigurationId, decimal x, decimal y, decimal z, long simulationTick)
        {
            ItemJson.Id(new JValue(mapId)); ItemJson.Id(new JValue(mapRevision)); ItemJson.Hash(new JValue(mapSha256)); ItemJson.Id(new JValue(vitalsConfigurationId));
            ItemJson.Need(Math.Abs(x) <= 1000000m && Math.Abs(y) <= 1000000m && Math.Abs(z) <= 1000000m && simulationTick >= 0);
            Body = new JObject { ["format"] = new JObject { ["state_schema_version"] = 1, ["capture_version"] = 1, ["vitals_snapshot_version"] = 2, ["map_id"] = mapId, ["map_revision"] = mapRevision, ["map_sha256"] = mapSha256, ["vitals_configuration_id"] = vitalsConfigurationId },
                ["position_m"] = new JObject { ["x"] = ItemJson.Decimal(x), ["y"] = ItemJson.Decimal(y), ["z"] = ItemJson.Decimal(z) }, ["within_reach"] = true, ["line_of_sight"] = true, ["simulation_tick"] = ItemJson.Long(simulationTick) };
        }
    }
}
