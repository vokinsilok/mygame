using System;
using DevGame.Checkpoints;
using Newtonsoft.Json.Linq;

namespace DevGame.ItemProtocol
{
    /// <summary>Exact v2 SAVE от будущего coordinator; capture проверяется существующим public codec.</summary>
    public sealed class ItemPreparedSave
    {
        private readonly byte[] raw;
        public Guid CharacterId { get; }
        public Guid UseId { get; }
        public ItemLifeRef Life { get; }
        public ItemScope Scope { get; }
        public ItemCompleteSource Source { get; }
        public long StateSequence { get; }
        public string Checksum { get; }
        public string RequestSha256 { get; }
        private ItemPreparedSave(CheckpointCodec codec, ItemCharacterAuthority authority, Guid character, ItemLifeRef life, Guid use, ItemCompleteSource source, byte[] bytes)
        {
            if (codec == null || authority == null || life == null || source == null || bytes == null) throw new ArgumentNullException();
            raw = (byte[])bytes.Clone(); var body = ItemJson.Parse(raw, 32768);
            ItemJson.Fields(body, "type schema_version authority operation_id expected_revision state_sequence checksum capture life");
            ItemJson.Need(ItemJson.Text(body["type"]) == "character_checkpoint_save"); ItemJson.Integer(body["schema_version"], 2, 2);
            ItemJson.Need(ItemJson.Uuid(body["operation_id"]) == use && ItemLifeRef.Read(body["life"]).Same(life) && JToken.DeepEquals(body["authority"], authority.Json()), "ITEM_PROTOCOL_BINDING");
            ItemJson.Need(ItemJson.Long(body["expected_revision"]) == source.Revision && ItemJson.Long(body["state_sequence"], 1) == source.StateSequence + 1, "ITEM_PROTOCOL_BINDING");
            Checksum = ItemJson.Hash(body["checksum"]);
            try
            {
                var capture = codec.DecodeCapture(ItemJson.Encode(ItemJson.Object(body["capture"])));
                ItemJson.Need(codec.Checksum(capture) == Checksum, "ITEM_PROTOCOL_CHECKSUM");
            }
            catch (CheckpointException) { throw new ItemProtocolException("ITEM_PROTOCOL_CAPTURE"); }
            CharacterId = character; UseId = use; Life = life; Scope = authority.Scope; Source = source;
            StateSequence = source.StateSequence + 1; RequestSha256 = ItemJson.Sha(raw);
        }
        public static ItemPreparedSave FromValidatedBytes(CheckpointCodec codec, ItemCharacterAuthority expectedAuthority, Guid characterId, ItemLifeRef life, Guid useId, ItemCompleteSource source, byte[] exactPreparedV2Save)
            => new ItemPreparedSave(codec, expectedAuthority, characterId, life, useId, source, exactPreparedV2Save);
        public byte[] GetBytes() => (byte[])raw.Clone();
    }
    public sealed partial class ItemUseCodec
    {
        public ItemCompleteResult DecodeComplete(PreparedItemRequest request, int status, byte[] raw)
        {
            Binding(request); ItemJson.Need(request.Kind == "item_use_complete" && request.Target == ItemServiceTarget.Character);
            var o = ItemJson.Parse(raw); if (status != 200) ItemInventoryCodec.Error(o, status, request.OperationId, true);
            ItemJson.Fields(o, "type schema_version operation_id character_id revision state_sequence checksum life");
            ItemJson.Need(ItemJson.Text(o["type"]) == "character_checkpoint_saved"); ItemJson.Integer(o["schema_version"], 2, 2);
            var original = ItemJson.Parse(Convert.FromBase64String(ItemJson.Text(request.Body["original_save_base64"], 43692)), 32768);
            long revision = ItemJson.Long(o["revision"], 1), sequence = ItemJson.Long(o["state_sequence"], 1); string checksum = ItemJson.Hash(o["checksum"]);
            ItemJson.Need(ItemJson.Uuid(o["operation_id"]) == request.OperationId && ItemJson.Uuid(o["character_id"]) == character && ItemLifeRef.Read(o["life"]).Same(request.Life) && revision == ItemJson.Long(original["expected_revision"]) + 1 && sequence == ItemJson.Long(original["state_sequence"], 1) && checksum == ItemJson.Hash(original["checksum"]), "ITEM_PROTOCOL_BINDING");
            return new ItemCompleteResult(request.OperationId.Value, character, request.Life, revision, sequence, checksum);
        }
        public PreparedItemRequest PrepareComplete(ItemUseIdentity identity, string debitReceiptSha256, ItemPreparedSave save)
        {
            Binding(identity); ItemJson.Hash(new JValue(debitReceiptSha256));
            ItemJson.Need(save != null && save.CharacterId == character && save.UseId == identity.UseId && save.Life.Same(identity.Life) && save.Scope.Environment == scope.Environment && save.Scope.ServerId == scope.ServerId, "ITEM_PROTOCOL_BINDING");
            // Только outer envelope: оригинальный SAVE не пересериализуется.
            return new PreparedItemRequest(scope, character, identity.Life, CharacterRoute("complete"), identity.UseId, new JObject { ["type"] = "item_use_complete", ["schema_version"] = 1, ["use_id"] = identity.UseId.ToString("D"), ["identity_sha256"] = identity.IdentitySha256, ["debit_sha256"] = debitReceiptSha256, ["source"] = save.Source.Json(), ["original_save_base64"] = Convert.ToBase64String(save.GetBytes()), ["original_save_sha256"] = save.RequestSha256 }, 65536, ItemServiceTarget.Character);
        }
    }
}
