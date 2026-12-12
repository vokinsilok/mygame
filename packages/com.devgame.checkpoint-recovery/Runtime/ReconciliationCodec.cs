using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace DevGame.CheckpointRecovery
{
    public enum ReconciliationKind { Unknown, Committed, FencedAbsent, Error }
    public sealed class ReconciliationObservation
    {
        public ReconciliationKind Kind { get; }
        public string Code { get; }
        public bool Retryable { get; }
        public Guid? CorrelationId { get; }
        public bool IsTerminal => Kind == ReconciliationKind.Committed || Kind == ReconciliationKind.FencedAbsent;
        internal ReconciliationObservation(ReconciliationKind kind, string code = null, bool retryable = false, Guid? correlation = null)
        { Kind = kind; Code = code; Retryable = retryable; CorrelationId = correlation; }
    }

    /// <summary>Проверяет wire и exact binding. Transport обязан подтвердить current runtime/peer; proof не даёт mutation permission.</summary>
    public sealed class ReconciliationCodec
    {
        public const int MaximumEnvelopeBytes = 65536;
        public byte[] Prepare(PendingCheckpoint pending, byte[] currentRuntimeBindingJson)
        {
            if (pending == null) throw new ArgumentNullException(nameof(pending));
            var current = RecoveryWire.Parse(currentRuntimeBindingJson, 4096);
            RecoveryWire.Runtime(current);
            var body = new JObject
            {
                ["type"] = "character_checkpoint_reconcile", ["schema_version"] = 1,
                ["scope"] = Scope(pending), ["current_runtime_binding"] = current,
                ["checkpoint_schema_version"] = pending.SchemaVersion,
                ["operation_id"] = pending.OperationId.ToString("D"), ["request_sha256"] = pending.RequestSha256,
                ["request_body_base64"] = Convert.ToBase64String(pending.GetBytes())
            };
            byte[] raw = RecoveryWire.Encode(body);
            RecoveryWire.Require(raw.Length <= MaximumEnvelopeBytes); return raw;
        }
        private static JObject Scope(PendingCheckpoint pending) => new JObject
        { ["environment"] = pending.Environment, ["server_id"] = pending.ServerId };

        public ReconciliationObservation Decode(PendingCheckpoint pending, int status, byte[] raw)
        {
            if (pending == null) throw new ArgumentNullException(nameof(pending));
            var response = RecoveryWire.Parse(raw, MaximumEnvelopeBytes);
            if (status != 200)
            {
                RecoveryWire.Require(status >= 400 && status <= 599);
                RecoveryWire.Members(response, "type schema_version code correlation_id retryable outcome");
                RecoveryWire.Require(RecoveryWire.Text(response["type"]) == "character_checkpoint_reconciliation_error");
                RecoveryWire.Integer(response["schema_version"], 1, 1);
                string code = RecoveryWire.Pattern(response["code"], "[A-Z][A-Z0-9_]{1,127}");
                string outcome = RecoveryWire.Text(response["outcome"]);
                RecoveryWire.Require(outcome == "unknown" || outcome == "rejected");
                RecoveryWire.Require(response["retryable"].Type == JTokenType.Boolean);
                return new ReconciliationObservation(ReconciliationKind.Error, code, (bool)response["retryable"], RecoveryWire.Uuid(response["correlation_id"]));
            }
            RecoveryWire.Members(response, "type schema_version scope character_id checkpoint_schema_version operation_id request_sha256 original_authority life mutation_permission proof");
            RecoveryWire.Require(RecoveryWire.Text(response["type"]) == "character_checkpoint_reconciled");
            RecoveryWire.Integer(response["schema_version"], 1, 1);
            RecoveryWire.Require(RecoveryWire.Integer(response["checkpoint_schema_version"], 1, 2) == pending.SchemaVersion &&
                RecoveryWire.Uuid(response["character_id"]) == pending.CharacterId &&
                RecoveryWire.Uuid(response["operation_id"]) == pending.OperationId &&
                RecoveryWire.Hash(response["request_sha256"]) == pending.RequestSha256 &&
                JToken.DeepEquals(response["scope"], Scope(pending)) &&
                JToken.DeepEquals(response["original_authority"], pending.Body["authority"]) &&
                JToken.DeepEquals(response["life"], pending.SchemaVersion == 2 ? pending.Body["life"] : JValue.CreateNull()) &&
                response["mutation_permission"].Type == JTokenType.Boolean && !(bool)response["mutation_permission"], "RECOVERY_PROOF_BINDING");
            var proof = RecoveryWire.Object(response["proof"]);
            string result = RecoveryWire.Text(proof["result"]);
            if (result == "COMMITTED")
            {
                RecoveryWire.Members(proof, "result original_receipt_base64 original_receipt_sha256");
                var receipt = RecoveryWire.Base64(proof["original_receipt_base64"], 4096);
                RecoveryWire.Require(RecoveryWire.Digest(receipt) == RecoveryWire.Hash(proof["original_receipt_sha256"]), "RECOVERY_RECEIPT_DIGEST");
                ValidateReceipt(pending, receipt);
                return new ReconciliationObservation(ReconciliationKind.Committed);
            }
            if (result == "FENCED_ABSENT")
            {
                RecoveryWire.Members(proof, "result fence");
                return ValidateFence(pending, RecoveryWire.Object(proof["fence"]))
                    ? new ReconciliationObservation(ReconciliationKind.FencedAbsent)
                    : new ReconciliationObservation(ReconciliationKind.Unknown, "RECOVERY_UNKNOWN_FENCE");
            }
            if (result == "UNKNOWN")
            {
                RecoveryWire.Members(proof, "result reason retry_after_ms");
                string reason = RecoveryWire.Text(proof["reason"]);
                RecoveryWire.Require(reason == "WRITER_NOT_CLOSED" || reason == "HISTORY_UNAVAILABLE" || reason == "FENCE_NOT_PROVEN");
                RecoveryWire.Integer(proof["retry_after_ms"], 1000, 1000);
                return new ReconciliationObservation(ReconciliationKind.Unknown, reason, true);
            }
            // Будущая ветка union не освобождает запись старого consumer.
            return new ReconciliationObservation(ReconciliationKind.Unknown, "RECOVERY_UNKNOWN_RESULT");
        }
        private static void ValidateReceipt(PendingCheckpoint pending, byte[] raw)
        {
            var receipt = RecoveryWire.Parse(raw, 4096);
            RecoveryWire.Members(receipt, "type schema_version operation_id character_id revision state_sequence checksum" +
                (pending.SchemaVersion == 2 ? " life" : ""));
            RecoveryWire.Require(RecoveryWire.Text(receipt["type"]) == "character_checkpoint_saved" &&
                RecoveryWire.Integer(receipt["schema_version"], 1, 2) == pending.SchemaVersion &&
                RecoveryWire.Uuid(receipt["operation_id"]) == pending.OperationId &&
                RecoveryWire.Uuid(receipt["character_id"]) == pending.CharacterId &&
                RecoveryWire.Long(receipt["revision"], 1) == pending.ExpectedRevision + 1 &&
                RecoveryWire.Long(receipt["state_sequence"], 1) == pending.StateSequence &&
                RecoveryWire.Hash(receipt["checksum"]) == pending.Checksum &&
                (pending.SchemaVersion == 1 || JToken.DeepEquals(receipt["life"], pending.Body["life"])), "RECOVERY_RECEIPT_BINDING");
        }
        private static bool ValidateFence(PendingCheckpoint pending, JObject fence)
        {
            string kind = RecoveryWire.Text(fence["kind"]);
            if (kind == "LIFE_CLOSED")
            {
                RecoveryWire.Members(fence, "kind life death_id death_operation_id");
                RecoveryWire.Require(pending.SchemaVersion == 2 && JToken.DeepEquals(fence["life"], pending.Body["life"]), "RECOVERY_FENCE_BINDING");
                RecoveryWire.Uuid(fence["death_id"]); RecoveryWire.Uuid(fence["death_operation_id"]);
                return true;
            }
            if (kind != "ACTOR_CLOSED" && kind != "ACTOR_RECOVERY_FENCED") return false;
            RecoveryWire.Members(fence, kind == "ACTOR_CLOSED"
                ? "kind connection_id character_session_id character_epoch close_transition_id"
                : "kind connection_id character_session_id character_epoch recovery_id fence_epoch writer_proofs");
            var authority = pending.Body["authority"];
            foreach (string field in new[] { "connection_id", "character_session_id", "character_epoch" })
                RecoveryWire.Require(JToken.DeepEquals(fence[field], authority[field]), "RECOVERY_FENCE_BINDING");
            if (kind == "ACTOR_CLOSED") { RecoveryWire.Uuid(fence["close_transition_id"]); return true; }
            RecoveryWire.Uuid(fence["recovery_id"]);
            long epoch = RecoveryWire.Integer(fence["fence_epoch"], 1, RecoveryWire.SafeInteger);
            RecoveryWire.Require(epoch > (long)authority["runtime_binding"]["runtime_epoch"], "RECOVERY_FENCE_BINDING");
            RecoveryWire.Require(fence["writer_proofs"] is JArray);
            var writers = (JArray)fence["writer_proofs"]; RecoveryWire.Require(writers.Count == 2);
            var calls = new HashSet<Guid>();
            for (int i = 0; i < 2; i++)
            {
                var writer = RecoveryWire.Object(writers[i]);
                RecoveryWire.Members(writer, "writer fence_call_id observation_call_id");
                RecoveryWire.Require(RecoveryWire.Text(writer["writer"]) == (i == 0 ? "economy-service" : "inventory-service"));
                RecoveryWire.Require(calls.Add(RecoveryWire.Uuid(writer["fence_call_id"])) && calls.Add(RecoveryWire.Uuid(writer["observation_call_id"])));
            }
            return true;
        }
    }
}
