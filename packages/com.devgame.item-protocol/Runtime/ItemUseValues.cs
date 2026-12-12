using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Newtonsoft.Json.Linq;

namespace DevGame.ItemProtocol
{
    public enum ItemUsePhase { Debit, Status, Cancel }
    public enum ItemCancelReason { User, Damage, Movement, Disconnect, Deadline }
    public enum ItemFenceReason { User, Damage, Movement, Disconnect, Deadline, Death, Recovery }
    public enum ItemUseState { Reserved, DebitedPendingEffect, Committed, Cancelled, RecoveryRequired }
    public enum ItemCauseState { Unknown, Registered, Committed, FencedAbsent }
    public sealed class ItemUseProfile
    {
        public string ProfileId { get; }
        public string Kind { get; }
        public int DurationMilliseconds { get; }
        public decimal HealAmount { get; }
        public decimal HungerRelief { get; }
        public decimal ThirstRelief { get; }
        public bool StopBleeding { get; }
        public bool CancelOnDamage { get; }
        public bool CancelOnExertion { get; }
        internal ItemUseProfile(JObject o)
        {
            ItemJson.Fields(o, "profile_id kind duration_ms heal_amount hunger_relief thirst_relief stop_bleeding cancel_on_damage cancel_on_exertion");
            ProfileId = ItemJson.Text(o["profile_id"], 128); ItemJson.Need(ProfileId.Length >= 1);
            Kind = ItemJson.Enum(o["kind"], "nutrition", "treatment"); DurationMilliseconds = (int)ItemJson.Integer(o["duration_ms"], 1, 86400000);
            HealAmount = ItemJson.Decimal(o["heal_amount"]); HungerRelief = ItemJson.Decimal(o["hunger_relief"]); ThirstRelief = ItemJson.Decimal(o["thirst_relief"]);
            ItemJson.Need(HealAmount >= 0 && HungerRelief >= 0 && ThirstRelief >= 0);
            StopBleeding = ItemJson.Bool(o["stop_bleeding"]); CancelOnDamage = ItemJson.Bool(o["cancel_on_damage"]); CancelOnExertion = ItemJson.Bool(o["cancel_on_exertion"]);
        }
    }
    public sealed class ItemUseIdentity
    {
        internal readonly JObject Body;
        public ItemScope Scope { get; }
        public Guid CharacterId { get; }
        public ItemLifeRef Life { get; }
        public Guid UseId { get; }
        public Guid ItemUid { get; }
        public string TypeId { get; }
        public long CatalogRevision { get; }
        public ItemUseProfile Profile { get; }
        public string IdentitySha256 { get; }
        internal ItemUseIdentity(JObject o)
        {
            ItemJson.Fields(o, "scope character_id life use_id item_uid type_id catalog_revision profile");
            var s = ItemJson.Object(o["scope"]); ItemJson.Fields(s, "environment server_id"); Scope = new ItemScope(ItemJson.Text(s["environment"]), ItemJson.Text(s["server_id"]));
            CharacterId = ItemJson.Uuid(o["character_id"]); Life = ItemLifeRef.Read(o["life"]); UseId = ItemJson.Uuid(o["use_id"]); ItemUid = ItemJson.Uuid(o["item_uid"]);
            TypeId = ItemJson.Id(o["type_id"]); CatalogRevision = ItemJson.Long(o["catalog_revision"], 1); Profile = new ItemUseProfile(ItemJson.Object(o["profile"]));
            Body = (JObject)o.DeepClone(); IdentitySha256 = ItemJson.Sha(ItemJson.Encode(Body));
        }
        public byte[] GetCanonicalBytes() => ItemJson.Encode(Body);
    }
    public sealed class ItemSaveReceipt
    {
        public Guid OperationId { get; }
        public string RequestSha256 { get; }
        public string Checksum { get; }
        public long Revision { get; }
        internal ItemSaveReceipt(JObject o)
        { ItemJson.Fields(o, "operation_id request_sha256 checksum revision"); OperationId = ItemJson.Uuid(o["operation_id"]); RequestSha256 = ItemJson.Hash(o["request_sha256"]); Checksum = ItemJson.Hash(o["checksum"]); Revision = ItemJson.Long(o["revision"], 1); }
    }
    /// <summary>Исторический факт use; Unknown не разрешает refund, лечение или mutation.</summary>
    public sealed class ItemUseCause
    {
        public Guid UseId { get; }
        public string IdentitySha256 { get; }
        public ItemCauseState State { get; }
        public long? ActionId { get; }
        public long? StartTimeMilliseconds { get; }
        public long? ReadyAtMilliseconds { get; }
        public ItemSaveReceipt Receipt { get; }
        internal ItemUseCause(Guid use, string digest, ItemCauseState state, long? action, long? start, long? ready, ItemSaveReceipt receipt)
        { UseId = use; IdentitySha256 = digest; State = state; ActionId = action; StartTimeMilliseconds = start; ReadyAtMilliseconds = ready; Receipt = receipt; }
    }
    public sealed class ItemPhaseReceipt
    {
        private readonly byte[] receiptBytes;
        public string Phase { get; }
        public string RequestSha256 { get; }
        public string ReceiptSha256 { get; }
        public string State { get; }
        public IReadOnlyDictionary<Guid, long> Versions { get; }
        public ItemUseCause Proof { get; }
        internal ItemPhaseReceipt(string phase, string requestDigest, string receiptDigest, string state, IDictionary<Guid, long> versions, ItemUseCause proof, byte[] raw)
        { Phase = phase; RequestSha256 = requestDigest; ReceiptSha256 = receiptDigest; State = state; Versions = new ReadOnlyDictionary<Guid, long>(new Dictionary<Guid, long>(versions)); Proof = proof; receiptBytes = (byte[])raw.Clone(); }
        public byte[] GetReceiptBytes() => (byte[])receiptBytes.Clone();
    }
    public sealed class ItemUseResult
    {
        public ItemUseIdentity Identity { get; }
        public ItemUseState State { get; }
        public IReadOnlyDictionary<string, ItemPhaseReceipt> PhaseReceipts { get; }
        internal ItemUseResult(ItemUseIdentity identity, ItemUseState state, IDictionary<string, ItemPhaseReceipt> receipts)
        { Identity = identity; State = state; PhaseReceipts = new ReadOnlyDictionary<string, ItemPhaseReceipt>(new Dictionary<string, ItemPhaseReceipt>(receipts, StringComparer.Ordinal)); }
    }
    public sealed class ItemCompleteResult
    {
        public Guid UseId { get; }
        public Guid CharacterId { get; }
        public ItemLifeRef Life { get; }
        public long Revision { get; }
        public long StateSequence { get; }
        public string Checksum { get; }
        internal ItemCompleteResult(Guid use, Guid character, ItemLifeRef life, long revision, long sequence, string checksum)
        { UseId = use; CharacterId = character; Life = life; Revision = revision; StateSequence = sequence; Checksum = checksum; }
    }
    public sealed class ItemCompleteSource
    {
        public long Revision { get; }
        public long StateSequence { get; }
        public string Checksum { get; }
        public ItemCompleteSource(long revision, long stateSequence, string checksum)
        { ItemJson.Need(revision >= 1 && revision < long.MaxValue && stateSequence >= 1 && stateSequence < long.MaxValue); ItemJson.Hash(new JValue(checksum)); Revision = revision; StateSequence = stateSequence; Checksum = checksum; }
        internal JObject Json() => new JObject { ["revision"] = ItemJson.Long(Revision, 1), ["state_sequence"] = ItemJson.Long(StateSequence, 1), ["checksum"] = Checksum };
    }
}
