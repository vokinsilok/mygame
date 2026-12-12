using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace DevGame.ItemProtocol
{
    public sealed class ItemTransferPosition
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public ItemTransferPosition(double x, double y, double z)
        { foreach (double v in new[] { x, y, z }) ItemJson.Need(!double.IsNaN(v) && !double.IsInfinity(v) && Math.Abs(v) <= 100000); X = x; Y = y; Z = z; }
        internal JObject Json() => new JObject { ["x"] = X, ["y"] = Y, ["z"] = Z };
    }
    public sealed class ItemTransferResult
    {
        public bool Transferred => Code == "TRANSFERRED";
        public string Code { get; }
        public Guid OperationId { get; }
        public Guid? NodeId { get; }
        public Guid? SourceId { get; }
        public Guid? DestinationId { get; }
        public ItemTransferPosition Position { get; }
        public IReadOnlyDictionary<Guid, long> Versions { get; }
        internal ItemTransferResult(string code, Guid operation, Guid? node, Guid? source, Guid? destination, ItemTransferPosition position, IDictionary<Guid, long> versions)
        { Code = code; OperationId = operation; NodeId = node; SourceId = source; DestinationId = destination; Position = position; Versions = new ReadOnlyDictionary<Guid, long>(new Dictionary<Guid, long>(versions)); }
    }
    /// <summary>Legacy ordinary transfer и body transfer — разные закрытые frames.</summary>
    public sealed class ItemTransferCodec
    {
        private readonly ItemScope scope;
        private readonly Guid character;
        public ItemTransferCodec(ItemScope scope, Guid characterId) { this.scope = scope ?? throw new ArgumentNullException(nameof(scope)); character = characterId; }
        private static void V4(Guid id) { ItemJson.Pattern(id.ToString("D"), "[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}"); }
        public PreparedItemRequest Prepare(ItemAuthorityContext authority, Guid operation, Guid node, long expectedVersion, Guid? destination, ItemTransferPosition position, long? expectedSourceVersion, long? expectedDestinationVersion)
        {
            ItemJson.Need(authority != null); V4(authority.RuntimeLeaseId); V4(authority.CharacterSessionId); V4(operation); V4(node); if (destination.HasValue) V4(destination.Value);
            ItemJson.Need(expectedVersion >= 1 && expectedVersion <= ItemJson.SafeInteger && (!expectedSourceVersion.HasValue || (expectedSourceVersion >= 1 && expectedSourceVersion <= ItemJson.SafeInteger)) && (!expectedDestinationVersion.HasValue || (expectedDestinationVersion >= 1 && expectedDestinationVersion <= ItemJson.SafeInteger)));
            ItemJson.Need(destination.HasValue == expectedDestinationVersion.HasValue && destination.HasValue == (position == null));
            var command = new JObject { ["operation_id"] = operation.ToString("D"), ["node_id"] = node.ToString("D"), ["expected_version"] = expectedVersion, ["destination_id"] = destination?.ToString("D"), ["position"] = position == null ? JValue.CreateNull() : (JToken)position.Json(), ["expected_source_version"] = expectedSourceVersion.HasValue ? new JValue(expectedSourceVersion.Value) : JValue.CreateNull(), ["expected_destination_version"] = expectedDestinationVersion.HasValue ? new JValue(expectedDestinationVersion.Value) : JValue.CreateNull() };
            return new PreparedItemRequest(scope, character, null, "/runtime/v1/inventory/transfers", operation, new JObject { ["type"] = "inventory_transfer_request", ["schema_version"] = 1, ["authority_context"] = authority.Json(), ["command"] = command }, legacyTransferNumbers: true);
        }
        public PreparedItemRequest PrepareBody(ItemAuthorityContext authority, ItemLifeRef life, Guid bodyId, ItemWorldProof proof, Guid operation, Guid node, long expectedVersion, Guid destination, long expectedSourceVersion, long expectedDestinationVersion)
        {
            ItemJson.Need(life != null && proof != null);
            var ordinary = Prepare(authority, operation, node, expectedVersion, destination, null, expectedSourceVersion, expectedDestinationVersion);
            return new PreparedItemRequest(scope, character, life, "/runtime/v1/bodies/" + bodyId.ToString("D") + ":transfer", operation, new JObject { ["type"] = "inventory_body_transfer", ["schema_version"] = 1, ["body_id"] = bodyId.ToString("D"), ["life"] = life.Json(), ["intent"] = ordinary.Body.DeepClone(), ["world_proof"] = proof.Body.DeepClone() }, 32768);
        }
        private static ItemTransferPosition ReadPosition(JToken token)
        {
            if (ItemJson.Null(token)) return null; var o = ItemJson.Object(token); ItemJson.Fields(o, "x y z");
            Func<JToken, double> number = t => { ItemJson.Need(t.Type == JTokenType.Integer || t.Type == JTokenType.Float); double v; ItemJson.Need(double.TryParse(t.ToString(Newtonsoft.Json.Formatting.None), NumberStyles.Float, CultureInfo.InvariantCulture, out v)); return v; };
            return new ItemTransferPosition(number(o["x"]), number(o["y"]), number(o["z"]));
        }
        public ItemTransferResult Decode(PreparedItemRequest request, int status, byte[] raw)
        {
            ItemJson.Need(request != null && request.Scope.Environment == scope.Environment && request.Scope.ServerId == scope.ServerId && request.CharacterId == character && request.Target == ItemServiceTarget.Inventory && (request.Kind == "inventory_transfer_request" || request.Kind == "inventory_body_transfer"), "ITEM_PROTOCOL_BINDING");
            var o = ItemJson.Parse(raw, 32768, true);
            if (status != 200)
            {
                ItemJson.Need(status >= 400 && status <= 599);
                string type = ItemJson.Text(o["type"]); bool bodyError = type == "inventory_body_error";
                ItemJson.Fields(o, bodyError ? "type schema_version code outcome" : "type schema_version code correlation_id retryable outcome");
                ItemJson.Need(bodyError || type == "admission_error"); ItemJson.Integer(o["schema_version"], 1, 1);
                string code = ItemJson.Text(o["code"], 64); ItemJson.Pattern(code, "[A-Z][A-Z0-9_]{0,63}");
                throw new ItemProtocolException(code, ItemJson.Enum(o["outcome"], "rejected", "unknown"), !bodyError && ItemJson.Bool(o["retryable"]), bodyError ? (Guid?)null : ItemJson.Uuid(o["correlation_id"]));
            }
            Guid operation = ItemJson.Uuid(o["operation_id"]); ItemJson.Need(operation == request.OperationId, "ITEM_PROTOCOL_BINDING");
            string resultCode = ItemJson.Enum(o["code"], "TRANSFERRED", "INVALID_COMMAND", "INVALID_LOCATION", "BODY_ACCESS_DENIED", "NOT_FOUND", "FORBIDDEN", "STALE_VERSION", "STALE_SOURCE", "STALE_DESTINATION", "NOT_CONTAINER", "NO_CHANGE", "CONTAINER_CYCLE", "MAX_DEPTH", "CAPACITY_EXCEEDED", "WEIGHT_EXCEEDED", "INVENTORY_LIMIT", "CATALOG_MIGRATION_REQUIRED", "ITEM_RESERVED", "ITEM_EQUIPPED");
            if (resultCode != "TRANSFERRED")
            { ItemJson.Fields(o, "code operation_id"); return new ItemTransferResult(resultCode, operation, null, null, null, null, new Dictionary<Guid, long>()); }
            ItemJson.Fields(o, "code operation_id node_id source_id destination_id position versions");
            var command = request.Kind == "inventory_body_transfer" ? request.Body["intent"]["command"] : request.Body["command"];
            Guid node = ItemJson.Uuid(o["node_id"]); Guid? source = ItemJson.Null(o["source_id"]) ? (Guid?)null : ItemJson.Uuid(o["source_id"]), destination = ItemJson.Null(o["destination_id"]) ? (Guid?)null : ItemJson.Uuid(o["destination_id"]);
            ItemJson.Need(node == ItemJson.Uuid(command["node_id"]) && destination == (ItemJson.Null(command["destination_id"]) ? (Guid?)null : ItemJson.Uuid(command["destination_id"])) && source.HasValue == !ItemJson.Null(command["expected_source_version"]), "ITEM_PROTOCOL_BINDING");
            var position = ReadPosition(o["position"]); var expectedPosition = ReadPosition(command["position"]);
            ItemJson.Need((position == null) == (expectedPosition == null) && (position == null || (position.X == expectedPosition.X && position.Y == expectedPosition.Y && position.Z == expectedPosition.Z)), "ITEM_PROTOCOL_BINDING");
            var versionsObject = ItemJson.Object(o["versions"]); ItemJson.Need(versionsObject.Count <= 4096); var versions = new Dictionary<Guid, long>();
            foreach (var p in versionsObject.Properties()) versions.Add(ItemJson.Uuid(new JValue(p.Name)), ItemJson.Integer(p.Value, 1, long.MaxValue));
            ItemJson.Need(versions.ContainsKey(node) && versions[node] == ItemJson.Integer(command["expected_version"], 1, ItemJson.SafeInteger) + 1);
            if (source.HasValue) ItemJson.Need(versions.ContainsKey(source.Value) && versions[source.Value] == ItemJson.Integer(command["expected_source_version"], 1, ItemJson.SafeInteger) + 1, "ITEM_PROTOCOL_BINDING");
            if (destination.HasValue) ItemJson.Need(versions.ContainsKey(destination.Value) && versions[destination.Value] == ItemJson.Integer(command["expected_destination_version"], 1, ItemJson.SafeInteger) + 1, "ITEM_PROTOCOL_BINDING");
            return new ItemTransferResult(resultCode, operation, node, source, destination, position, versions);
        }
    }
}
