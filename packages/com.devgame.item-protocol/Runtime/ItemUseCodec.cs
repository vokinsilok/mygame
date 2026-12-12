using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace DevGame.ItemProtocol
{
    public sealed partial class ItemUseCodec
    {
        private readonly ItemScope scope;
        private readonly Guid character;
        public ItemUseCodec(ItemScope scope, Guid characterId) { this.scope = scope ?? throw new ArgumentNullException(nameof(scope)); character = characterId; }
        private string CharacterRoute(string phase) => "/runtime/v1/characters/" + character.ToString("D") + "/item-use/" + phase;
        private void Binding(ItemUseIdentity identity)
        { ItemJson.Need(identity != null && identity.Scope.Environment == scope.Environment && identity.Scope.ServerId == scope.ServerId && identity.CharacterId == character, "ITEM_PROTOCOL_BINDING"); }
        private void Binding(PreparedItemRequest request)
        { ItemJson.Need(request != null && request.Scope.Environment == scope.Environment && request.Scope.ServerId == scope.ServerId && request.CharacterId == character, "ITEM_PROTOCOL_BINDING"); }
        public PreparedItemRequest PrepareReserve(ItemAuthorityContext authority, ItemLifeRef life, Guid useId, Guid itemUid, long expectedVersion, long expectedRootVersion)
        {
            ItemJson.Need(authority != null && life != null && expectedVersion >= 1 && expectedRootVersion >= 1);
            return new PreparedItemRequest(scope, character, life, "/runtime/v1/item-use/reserve", useId, new JObject { ["type"] = "item_use_reserve", ["schema_version"] = 1, ["use_id"] = useId.ToString("D"), ["authority_context"] = authority.Json(), ["life"] = life.Json(), ["item_uid"] = itemUid.ToString("D"), ["expected_version"] = ItemJson.Long(expectedVersion, 1), ["expected_root_version"] = ItemJson.Long(expectedRootVersion, 1) });
        }
        public PreparedItemRequest PreparePhase(ItemUsePhase phase, ItemAuthorityContext authority, ItemUseIdentity identity, ItemCancelReason? reason = null)
        {
            Binding(identity); ItemJson.Need(authority != null && (int)phase >= 0 && (int)phase <= 2 && (phase == ItemUsePhase.Cancel) == reason.HasValue);
            if (reason.HasValue) ItemJson.Need((int)reason.Value >= 0 && (int)reason.Value <= 4);
            string name = phase.ToString().ToLowerInvariant();
            var body = new JObject { ["type"] = "item_use_" + name, ["schema_version"] = 1, ["use_id"] = identity.UseId.ToString("D"), ["authority_context"] = authority.Json(), ["life"] = identity.Life.Json(), ["identity_sha256"] = identity.IdentitySha256 };
            if (reason.HasValue) body["reason"] = reason.Value.ToString().ToUpperInvariant();
            return new PreparedItemRequest(scope, character, identity.Life, "/runtime/v1/item-use/" + name, identity.UseId, body);
        }
        public PreparedItemRequest PrepareRegister(ItemCharacterAuthority authority, ItemUseIdentity identity)
        {
            Binding(identity); ItemJson.Need(authority != null && authority.Scope.Environment == scope.Environment && authority.Scope.ServerId == scope.ServerId);
            return new PreparedItemRequest(scope, character, identity.Life, CharacterRoute("register"), identity.UseId, new JObject { ["type"] = "item_use_register", ["schema_version"] = 1, ["use_id"] = identity.UseId.ToString("D"), ["authority"] = authority.Json(), ["life"] = identity.Life.Json(), ["identity_sha256"] = identity.IdentitySha256 }, target: ItemServiceTarget.Character);
        }
        public PreparedItemRequest PrepareObserve(ItemUseIdentity identity, bool characterService)
        {
            Binding(identity);
            return new PreparedItemRequest(scope, character, identity.Life, "/internal/v1/item-use/observe", identity.UseId, new JObject { ["type"] = "item_use_observe", ["schema_version"] = 1, ["use_id"] = identity.UseId.ToString("D"), ["identity_sha256"] = identity.IdentitySha256 }, target: characterService ? ItemServiceTarget.Character : ItemServiceTarget.Inventory);
        }
        public PreparedItemRequest PrepareResolve(ItemUseIdentity identity)
        {
            Binding(identity); return new PreparedItemRequest(scope, character, identity.Life, "/internal/v1/item-use/resolve", identity.UseId, new JObject { ["type"] = "item_use_resolve", ["schema_version"] = 1, ["use_id"] = identity.UseId.ToString("D"), ["identity_sha256"] = identity.IdentitySha256 });
        }
        public PreparedItemRequest PrepareFence(ItemUseIdentity identity, ItemFenceReason reason)
        {
            Binding(identity); ItemJson.Need((int)reason >= 0 && (int)reason <= 6);
            return new PreparedItemRequest(scope, character, identity.Life, "/internal/v1/item-use/fence", identity.UseId, new JObject { ["type"] = "item_use_fence", ["schema_version"] = 1, ["identity"] = identity.Body.DeepClone(), ["identity_sha256"] = identity.IdentitySha256, ["reason"] = reason.ToString().ToUpperInvariant() }, target: ItemServiceTarget.Character);
        }
        public ItemUseResult DecodeInventoryState(PreparedItemRequest request, int status, byte[] raw)
        {
            Binding(request); ItemJson.Need(request.Kind == "item_use_reserve" || request.Kind == "item_use_debit" || request.Kind == "item_use_status" || request.Kind == "item_use_cancel" || request.Kind == "item_use_observe" || request.Kind == "item_use_resolve"); ItemJson.Need(request.Target == ItemServiceTarget.Inventory);
            var o = ItemJson.Parse(raw); if (status != 200) ItemInventoryCodec.Error(o, status, request.OperationId, true);
            ItemJson.Fields(o, "type schema_version use_id identity identity_sha256 state phase_receipts"); ItemJson.Need(ItemJson.Text(o["type"]) == "item_use_state"); ItemJson.Integer(o["schema_version"], 1, 1);
            var identity = new ItemUseIdentity(ItemJson.Object(o["identity"])); Binding(identity);
            ItemJson.Need(identity.UseId == request.OperationId && ItemJson.Uuid(o["use_id"]) == identity.UseId && identity.IdentitySha256 == ItemJson.Hash(o["identity_sha256"]) && request.Life.Same(identity.Life), "ITEM_PROTOCOL_BINDING");
            if (request.Kind == "item_use_reserve") ItemJson.Need(identity.ItemUid == ItemJson.Uuid(request.Body["item_uid"]), "ITEM_PROTOCOL_BINDING");
            else ItemJson.Need(identity.IdentitySha256 == ItemJson.Hash(request.Body["identity_sha256"]), "ITEM_PROTOCOL_BINDING");
            string state = ItemJson.Enum(o["state"], "RESERVED", "DEBITED_PENDING_EFFECT", "COMMITTED", "CANCELLED", "RECOVERY_REQUIRED");
            var phases = ItemJson.Object(o["phase_receipts"]); ItemJson.Need(phases.Count <= 4); var receipts = new Dictionary<string, ItemPhaseReceipt>(StringComparer.Ordinal);
            foreach (var p in phases.Properties())
            {
                ItemJson.Enum(new JValue(p.Name), "RESERVE", "DEBIT", "CANCEL", "RESOLVE");
                var r = ItemJson.Object(p.Value); ItemJson.Fields(r, "request_sha256 receipt_sha256 receipt");
                string requestDigest = ItemJson.Hash(r["request_sha256"]), receiptDigest = ItemJson.Hash(r["receipt_sha256"]); var receipt = ItemJson.Object(r["receipt"]); byte[] receiptBytes = ItemJson.Encode(receipt);
                ItemJson.Need(ItemJson.Sha(receiptBytes) == receiptDigest, "ITEM_PROTOCOL_CHECKSUM");
                string receiptState = ItemJson.Text(receipt["state"]); var versions = new Dictionary<Guid, long>(); ItemUseCause proof = null;
                if (p.Name == "RESERVE" || p.Name == "DEBIT")
                { ItemJson.Fields(receipt, "state versions"); ItemJson.Need(receiptState == (p.Name == "RESERVE" ? "RESERVED" : "DEBITED_PENDING_EFFECT")); versions = ItemInventoryCodec.Versions(receipt["versions"], 16, 0); }
                else if (p.Name == "CANCEL") { ItemJson.Fields(receipt, "state"); ItemJson.Need(receiptState == "CANCEL_PENDING"); }
                else
                {
                    ItemJson.Fields(receipt, "state versions proof"); ItemJson.Enum(receipt["state"], "COMMITTED", "FENCED_ABSENT"); versions = ItemInventoryCodec.Versions(receipt["versions"], 16, 0);
                    proof = ReadCause(ItemJson.Object(receipt["proof"]), identity);
                    ItemJson.Need(receiptState == "COMMITTED" ? proof.State == ItemCauseState.Committed : proof.State == ItemCauseState.FencedAbsent);
                }
                receipts.Add(p.Name, new ItemPhaseReceipt(p.Name, requestDigest, receiptDigest, receiptState, versions, proof, receiptBytes));
            }
            string requestPhase = request.Kind == "item_use_reserve" ? "RESERVE" : request.Kind == "item_use_debit" ? "DEBIT" : request.Kind == "item_use_cancel" ? "CANCEL" : request.Kind == "item_use_resolve" ? "RESOLVE" : null;
            if (requestPhase != null) ItemJson.Need(receipts.ContainsKey(requestPhase) && receipts[requestPhase].RequestSha256 == request.RequestSha256, "ITEM_PROTOCOL_BINDING");
            ItemJson.Need(receipts.ContainsKey("RESERVE"));
            if (state == "DEBITED_PENDING_EFFECT" || state == "COMMITTED") ItemJson.Need(receipts.ContainsKey("DEBIT"));
            if (state == "COMMITTED" || state == "CANCELLED") ItemJson.Need(receipts.ContainsKey("RESOLVE") && receipts["RESOLVE"].State == (state == "COMMITTED" ? "COMMITTED" : "FENCED_ABSENT"));
            return new ItemUseResult(identity, state == "RESERVED" ? ItemUseState.Reserved : state == "DEBITED_PENDING_EFFECT" ? ItemUseState.DebitedPendingEffect : state == "COMMITTED" ? ItemUseState.Committed : state == "CANCELLED" ? ItemUseState.Cancelled : ItemUseState.RecoveryRequired, receipts);
        }
        private static ItemUseCause ReadCause(JObject o, ItemUseIdentity identity)
        {
            ItemJson.Fields(o, "type schema_version use_id identity_sha256 state action_id start_time_ms ready_at_ms receipt");
            ItemJson.Need(ItemJson.Text(o["type"]) == "item_use_cause" && ItemJson.Uuid(o["use_id"]) == identity.UseId && ItemJson.Hash(o["identity_sha256"]) == identity.IdentitySha256, "ITEM_PROTOCOL_BINDING"); ItemJson.Integer(o["schema_version"], 1, 1);
            string state = ItemJson.Enum(o["state"], "UNKNOWN", "REGISTERED", "COMMITTED", "FENCED_ABSENT");
            long? action = ItemJson.Null(o["action_id"]) ? (long?)null : ItemJson.Long(o["action_id"], 1);
            long? start = ItemJson.Null(o["start_time_ms"]) ? (long?)null : ItemJson.Long(o["start_time_ms"]);
            long? ready = ItemJson.Null(o["ready_at_ms"]) ? (long?)null : ItemJson.Long(o["ready_at_ms"]);
            ItemSaveReceipt receipt = ItemJson.Null(o["receipt"]) ? null : new ItemSaveReceipt(ItemJson.Object(o["receipt"]));
            ItemJson.Need(start.HasValue == ready.HasValue);
            if (start.HasValue) ItemJson.Need(start.Value <= long.MaxValue - identity.Profile.DurationMilliseconds && ready.Value == start.Value + identity.Profile.DurationMilliseconds);
            if (state == "UNKNOWN") ItemJson.Need(action == null && start == null && receipt == null);
            if (state == "REGISTERED" || state == "COMMITTED") ItemJson.Need(start.HasValue && (identity.Profile.Kind == "treatment" ? action.HasValue : !action.HasValue));
            if (identity.Profile.Kind == "nutrition") ItemJson.Need(action == null);
            ItemJson.Need((state == "COMMITTED") == (receipt != null));
            if (receipt != null) ItemJson.Need(receipt.OperationId == identity.UseId);
            return new ItemUseCause(identity.UseId, identity.IdentitySha256, state == "UNKNOWN" ? ItemCauseState.Unknown : state == "REGISTERED" ? ItemCauseState.Registered : state == "COMMITTED" ? ItemCauseState.Committed : ItemCauseState.FencedAbsent, action, start, ready, receipt);
        }
        public ItemUseCause DecodeCause(PreparedItemRequest request, ItemUseIdentity identity, int status, byte[] raw, ItemPreparedSave expectedSave = null)
        {
            Binding(request); Binding(identity); ItemJson.Need(request.Kind == "item_use_register" || request.Kind == "item_use_observe" || request.Kind == "item_use_fence"); ItemJson.Need(request.Target == ItemServiceTarget.Character);
            ItemJson.Need(request.OperationId == identity.UseId && request.Life.Same(identity.Life) && ItemJson.Hash(request.Body["identity_sha256"]) == identity.IdentitySha256);
            var o = ItemJson.Parse(raw); if (status != 200) ItemInventoryCodec.Error(o, status, request.OperationId, true);
            var cause = ReadCause(o, identity);
            if (request.Kind == "item_use_register") ItemJson.Need(cause.State != ItemCauseState.Unknown);
            if (expectedSave != null)
            {
                ItemJson.Need(expectedSave.CharacterId == character && expectedSave.UseId == identity.UseId && expectedSave.Life.Same(identity.Life), "ITEM_PROTOCOL_BINDING");
                if (cause.State == ItemCauseState.Committed) ItemJson.Need(cause.Receipt.RequestSha256 == expectedSave.RequestSha256 && cause.Receipt.Checksum == expectedSave.Checksum && cause.Receipt.Revision == expectedSave.Source.Revision + 1, "ITEM_PROTOCOL_BINDING");
            }
            return cause;
        }
    }
}
