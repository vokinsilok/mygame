using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DevGame.ItemProtocol
{
    public sealed class ItemInventoryCodec
    {
        private readonly ItemScope scope;
        private readonly Guid character;
        public ItemInventoryCodec(ItemScope scope, Guid characterId) { this.scope = scope ?? throw new ArgumentNullException(nameof(scope)); character = characterId; }
        public PreparedItemRequest PreparePage(ItemAuthorityContext authority, ItemLifeRef life, Guid root, int pageSize = 64, Guid? cursor = null, long? expectedRootVersion = null, int schemaVersion = 2)
        {
            ItemJson.Need(authority != null && life != null && pageSize >= 1 && pageSize <= 64 && (schemaVersion == 1 || schemaVersion == 2));
            ItemJson.Need(!expectedRootVersion.HasValue || expectedRootVersion >= 1); ItemJson.Need(!cursor.HasValue || expectedRootVersion.HasValue);
            return new PreparedItemRequest(scope, character, life, "/runtime/v" + schemaVersion + "/items/page", null, new JObject { ["type"] = "item_page_request", ["schema_version"] = schemaVersion, ["authority_context"] = authority.Json(), ["life"] = life.Json(), ["root_uid"] = root.ToString("D"), ["page_size"] = pageSize, ["cursor"] = cursor?.ToString("D"), ["expected_root_version"] = expectedRootVersion.HasValue ? ItemJson.Long(expectedRootVersion.Value, 1) : null });
        }
        public PreparedItemRequest PrepareBodyPage(ItemAuthorityContext authority, ItemLifeRef life, Guid body, ItemWorldProof worldProof, int pageSize = 32, Guid? cursor = null, long? expectedRootVersion = null, int schemaVersion = 2)
        {
            ItemJson.Need(authority != null && life != null && worldProof != null && pageSize >= 1 && pageSize <= 32 && (schemaVersion == 1 || schemaVersion == 2));
            ItemJson.Need(cursor.HasValue == expectedRootVersion.HasValue && (!expectedRootVersion.HasValue || expectedRootVersion >= 1));
            return new PreparedItemRequest(scope, character, life, "/runtime/v" + schemaVersion + "/items/body-page", null, new JObject { ["type"] = "item_body_page_request", ["schema_version"] = schemaVersion, ["authority_context"] = authority.Json(), ["life"] = life.Json(), ["body_id"] = body.ToString("D"), ["world_proof"] = worldProof.Body.DeepClone(), ["page_size"] = pageSize, ["cursor"] = cursor?.ToString("D"), ["expected_body_root_version"] = expectedRootVersion.HasValue ? new JValue(expectedRootVersion.Value) : JValue.CreateNull() });
        }
        public PreparedItemRequest PrepareMutation(ItemAuthorityContext authority, ItemLifeRef life, Guid operationId, IReadOnlyDictionary<Guid, long> expectedRoots, ItemMutation mutation)
        {
            ItemJson.Need(authority != null && life != null && mutation != null && expectedRoots != null && expectedRoots.Count >= 1 && expectedRoots.Count <= 2);
            var roots = new JObject(); foreach (var root in expectedRoots) roots.Add(root.Key.ToString("D"), ItemJson.Long(root.Value, 1));
            return new PreparedItemRequest(scope, character, life, "/runtime/v1/items/mutate", operationId, new JObject { ["type"] = "item_command", ["schema_version"] = 1, ["operation_id"] = operationId.ToString("D"), ["authority_context"] = authority.Json(), ["life"] = life.Json(), ["expected_root_versions"] = roots, ["command"] = mutation.Body.DeepClone() });
        }
        private void Binding(PreparedItemRequest request)
        { ItemJson.Need(request != null && request.Scope.Environment == scope.Environment && request.Scope.ServerId == scope.ServerId && request.CharacterId == character && request.Target == ItemServiceTarget.Inventory, "ITEM_PROTOCOL_BINDING"); }
        internal static void Error(JObject o, int status, Guid? operation, bool use)
        {
            ItemJson.Need(status >= 400 && status <= 599);
            string id = use ? "use_id" : "operation_id";
            ItemJson.Fields(o, "type schema_version code correlation_id " + id + " outcome retryable");
            ItemJson.Need(ItemJson.Text(o["type"]) == (use ? "item_use_error" : "item_error")); ItemJson.Integer(o["schema_version"], 1, 1);
            string code = ItemJson.Text(o["code"], 64); ItemJson.Pattern(code, "[A-Z][A-Z0-9_]{0,63}");
            if (!use) ItemJson.Need(("BODY_ACCESS_REQUIRED BODY_ACCESS_DENIED NLR_FORBIDDEN WORLD_PROOF_INVALID BODY_CHANGED BODY_CURSOR_INVALID LIFE_INVALID BODY_EXPIRED STALE_LIFE OUT_OF_REACH INVALID_COMMAND NOT_FOUND FORBIDDEN ITEM_CAPABILITY_REQUIRED RATE_LIMITED LOCAL_ACCESS_DENIED INVENTORY_UNAVAILABLE RECOVERY_REQUIRED TRUST_STALE CLOCK_UNTRUSTED STALE_VERSION STALE_DESTINATION ROOT_REVISION_CONFLICT CATALOG_MIGRATION_REQUIRED ITEM_RESERVED INVALID_QUANTITY INVALID_SLOT SLOT_OCCUPIED NO_CHANGE STACK_INCOMPATIBLE STACK_LIMIT LIFE_CLOSED IDEMPOTENCY_CONFLICT CAPACITY_EXCEEDED WEIGHT_EXCEEDED MAX_DEPTH CONTAINER_CYCLE INVENTORY_LIMIT NOT_CONTAINER RESPONSE_LIMIT STALE_AUTHORITY LEASE_EXPIRED SERVER_NOT_FOUND DEPLOYMENT_MISMATCH AUTHORITY_REQUIRED ITEM_EQUIPPED INVALID_CURSOR").Split(' ').Contains(code));
            if (!ItemJson.Null(o[id])) ItemJson.Need(ItemJson.Uuid(o[id]) == operation);
            throw new ItemProtocolException(code, ItemJson.Enum(o["outcome"], "rejected", "unknown"), ItemJson.Bool(o["retryable"]), ItemJson.Uuid(o["correlation_id"]));
        }
        public ItemPage DecodePage(PreparedItemRequest request, int status, byte[] raw)
        {
            Binding(request); ItemJson.Need(request.Kind == "item_page_request" || request.Kind == "item_body_page_request");
            var o = ItemJson.Parse(raw); if (status != 200) Error(o, status, null, false);
            bool body = request.Kind == "item_body_page_request"; int version = (int)ItemJson.Integer(request.Body["schema_version"], 1, 2);
            ItemJson.Fields(o, body ? "type schema_version body_id body_root_id body_root_version items next_cursor" + (version == 2 ? " total_mass_grams" : "") : "type schema_version root_uid root_version items next_cursor total_mass_grams");
            ItemJson.Need(ItemJson.Text(o["type"]) == (body ? "item_body_page" : "item_page")); ItemJson.Integer(o["schema_version"], version, version);
            Guid root = ItemJson.Uuid(o[body ? "body_root_id" : "root_uid"]); long rootVersion = ItemJson.Long(o[body ? "body_root_version" : "root_version"], 1);
            Guid? bodyId = body ? (Guid?)ItemJson.Uuid(o["body_id"]) : null;
            ItemJson.Need(body ? bodyId == ItemJson.Uuid(request.Body["body_id"]) : root == ItemJson.Uuid(request.Body["root_uid"]));
            var expected = request.Body[body ? "expected_body_root_version" : "expected_root_version"];
            if (!ItemJson.Null(expected)) ItemJson.Need(rootVersion == (body ? ItemJson.Integer(expected, 1, long.MaxValue) : ItemJson.Long(expected, 1)), "ITEM_PROTOCOL_BINDING");
            var nodes = ItemJson.Array(o["items"], body ? 32 : 64).Select(t => ReadNode(t, version)).ToArray();
            ItemJson.Need(nodes.Length <= ItemJson.Integer(request.Body["page_size"], 1, 64));
            var local = new Dictionary<Guid, ItemNode>(); foreach (var node in nodes) { ItemJson.Need(!local.ContainsKey(node.Uid)); local.Add(node.Uid, node); }
            foreach (var node in nodes)
            {
                var seen = new HashSet<Guid>(); var current = node; int depth = 0;
                while (true)
                {
                    ItemJson.Need(seen.Add(current.Uid) && depth++ <= 8);
                    if (!current.ParentUid.HasValue || !local.TryGetValue(current.ParentUid.Value, out current)) break;
                }
            }
            Guid? cursor = ItemJson.Null(o["next_cursor"]) ? (Guid?)null : ItemJson.Uuid(o["next_cursor"]);
            ItemJson.Need(!cursor.HasValue || (nodes.Length > 0 && cursor == nodes[nodes.Length - 1].Uid));
            long? mass = body && version == 1 ? (long?)null : ItemJson.Integer(o["total_mass_grams"], 0, 1000000000000);
            return new ItemPage(version, root, rootVersion, bodyId, nodes, cursor, mass);
        }
        private static ItemNode ReadNode(JToken token, int version)
        {
            var o = ItemJson.Object(token); ItemJson.Fields(o, "uid kind type_id catalog_revision quantity reserved_quantity escrow_quantity unit_mass_grams condition_bp slot status version parent_uid");
            Guid uid = ItemJson.Uuid(o["uid"]); string kind = ItemJson.Enum(o["kind"], "item", "container");
            string type = ItemJson.Null(o["type_id"]) ? null : ItemJson.Text(o["type_id"], 4096);
            long? catalog = ItemJson.Null(o["catalog_revision"]) ? (long?)null : ItemJson.Long(o["catalog_revision"], 1);
            int quantity = (int)ItemJson.Integer(o["quantity"], version == 1 ? 1 : 0, 1000000);
            long reserved = ItemJson.Integer(o["reserved_quantity"], 0, 1000000), escrow = ItemJson.Integer(o["escrow_quantity"], 0, 1000000), mass = ItemJson.Integer(o["unit_mass_grams"], 0, 1000000000);
            string status = version == 1 ? ItemJson.Enum(o["status"], "ACTIVE", "QUARANTINED") : ItemJson.Enum(o["status"], "ACTIVE", "QUARANTINED", "ESCROW_EMPTY");
            ItemJson.Need(reserved <= quantity && (status == "ESCROW_EMPTY" ? quantity == 0 && escrow > 0 : quantity > 0));
            Guid? parent = ItemJson.Null(o["parent_uid"]) ? (Guid?)null : ItemJson.Uuid(o["parent_uid"]); ItemJson.Need(parent != uid);
            return new ItemNode(uid, kind, type, catalog, quantity, reserved, escrow, mass, (int)ItemJson.Integer(o["condition_bp"], 0, 10000), ItemJson.Enum(o["slot"], "storage", "hands", "head", "torso", "legs", "feet", "back", "radio"), status == "ACTIVE" ? ItemNodeStatus.Active : status == "QUARANTINED" ? ItemNodeStatus.Quarantined : ItemNodeStatus.EscrowEmpty, ItemJson.Long(o["version"], 1), parent);
        }
        internal static Dictionary<Guid, long> Versions(JToken token, int max, long min = 1)
        { var o = ItemJson.Object(token); ItemJson.Need(o.Count <= max); var result = new Dictionary<Guid, long>(); foreach (var p in o.Properties()) result.Add(ItemJson.Uuid(new JValue(p.Name)), ItemJson.Long(p.Value, min)); return result; }
        public ItemMutationResult DecodeMutation(PreparedItemRequest request, int status, byte[] raw)
        {
            Binding(request); ItemJson.Need(request.Kind == "item_command"); var o = ItemJson.Parse(raw); if (status != 200) Error(o, status, request.OperationId, false);
            ItemJson.Fields(o, "type schema_version operation_id outcome versions root_versions created_uids retired_uids");
            ItemJson.Need(ItemJson.Text(o["type"]) == "item_mutated" && ItemJson.Text(o["outcome"]) == "committed" && ItemJson.Uuid(o["operation_id"]) == request.OperationId); ItemJson.Integer(o["schema_version"], 1, 1);
            var versions = Versions(o["versions"], 32); var roots = Versions(o["root_versions"], 32);
            var created = ItemJson.Array(o["created_uids"], 1).Select(ItemJson.Uuid).ToArray(); var retired = ItemJson.Array(o["retired_uids"], 1).Select(ItemJson.Uuid).ToArray();
            var command = request.Body["command"]; Guid uid = ItemJson.Uuid(command["uid"]);
            ItemJson.Need(versions.ContainsKey(uid) && versions[uid] == ItemJson.Long(command["expected_version"], 1) + 1 && roots.Count >= 1, "ITEM_PROTOCOL_BINDING");
            foreach (var root in roots)
            {
                var expected = request.Body["expected_root_versions"][root.Key.ToString("D")];
                ItemJson.Need(expected != null && root.Value == ItemJson.Long(expected, 1) + 1 && versions.ContainsKey(root.Key) && versions[root.Key] == root.Value, "ITEM_PROTOCOL_BINDING");
            }
            string kind = ItemJson.Text(command["kind"]); ItemJson.Need(created.Length == (kind == "split" ? 1 : 0) && (kind == "merge" || retired.Length == 0));
            if (created.Length != 0) ItemJson.Need(created[0] != uid && versions.ContainsKey(created[0]) && versions[created[0]] == 1);
            if (retired.Length != 0) ItemJson.Need(retired[0] == uid && kind == "merge");
            return new ItemMutationResult(request.OperationId.Value, versions, roots, created, retired);
        }
    }
}
