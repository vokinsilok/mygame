using System;
using DevGame.Checkpoints;
using Newtonsoft.Json.Linq;

namespace DevGame.CheckpointRecovery
{
    /// <summary>Неизменяемое обязательство; не разрешает mutation и не заменяет canonical load.</summary>
    public sealed class PendingCheckpoint
    {
        public const int MaximumBodyBytes = 32768;
        private readonly byte[] raw;
        internal readonly JObject Body;
        public Guid CharacterId { get; }
        public Guid OperationId { get; }
        public int SchemaVersion { get; }
        public string RequestSha256 { get; }
        public string Environment => (string)Body["authority"]["environment"];
        public string ServerId => (string)Body["authority"]["server_id"];
        public long ExpectedRevision { get; }
        public long StateSequence { get; }
        public string Checksum { get; }
        public Guid? LifeId => SchemaVersion == 2 ? RecoveryWire.Uuid(Body["life"]["life_id"]) : (Guid?)null;
        public long? LifeEpoch => SchemaVersion == 2 ? RecoveryWire.Long(Body["life"]["life_epoch"]) : (long?)null;
        private PendingCheckpoint(Guid character, byte[] bytes)
        {
            RecoveryWire.Require(character != Guid.Empty); CharacterId = character;
            raw = (byte[])bytes.Clone(); Body = RecoveryWire.Parse(raw, MaximumBodyBytes);
            SchemaVersion = (int)RecoveryWire.Integer(Body["schema_version"], 1, 2);
            RecoveryWire.Members(Body, "type schema_version authority operation_id expected_revision state_sequence checksum capture" +
                (SchemaVersion == 2 ? " life" : ""));
            RecoveryWire.Require(RecoveryWire.Text(Body["type"]) == "character_checkpoint_save");
            RecoveryWire.Authority(Body["authority"]);
            if (SchemaVersion == 2) RecoveryWire.Life(Body["life"]);
            OperationId = RecoveryWire.Uuid(Body["operation_id"]);
            ExpectedRevision = RecoveryWire.Long(Body["expected_revision"]);
            RecoveryWire.Require(ExpectedRevision < long.MaxValue);
            StateSequence = RecoveryWire.Long(Body["state_sequence"], 1);
            Checksum = RecoveryWire.Hash(Body["checksum"]);
            RecoveryWire.Members(RecoveryWire.Object(Body["capture"]), "format coordinate_frame position_m rotation vitals");
            RecoveryWire.Require(SchemaVersion != 1 || raw.Length <= 16384);
            RequestSha256 = RecoveryWire.Digest(raw);
        }
        public static PendingCheckpoint FromPrepared(CheckpointRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var pending = FromValidatedBytes(request.CharacterId, request.GetBytes());
            RecoveryWire.Require(pending.SchemaVersion == 1 && pending.OperationId == request.OperationId &&
                pending.ExpectedRevision == request.ExpectedRevision && pending.StateSequence == request.Sequence && pending.Checksum == request.Checksum);
            return pending;
        }
        /// <summary>Caller обязан сначала проверить полный capture/version через принятый codec. Здесь проверяется envelope, не vitals/map.</summary>
        public static PendingCheckpoint FromValidatedBytes(Guid characterId, byte[] exactPreparedBytes)
        {
            if (exactPreparedBytes == null) throw new ArgumentNullException(nameof(exactPreparedBytes));
            return new PendingCheckpoint(characterId, exactPreparedBytes);
        }
        public byte[] GetBytes() => (byte[])raw.Clone();
        internal JObject Envelope() => new JObject
        {
            ["version"] = 1, ["character_id"] = CharacterId.ToString("D"),
            ["request_sha256"] = RequestSha256, ["request_body_base64"] = Convert.ToBase64String(raw)
        };
        internal static PendingCheckpoint FromEnvelope(JObject envelope)
        {
            RecoveryWire.Members(envelope, "version character_id request_sha256 request_body_base64");
            RecoveryWire.Integer(envelope["version"], 1, 1);
            var pending = FromValidatedBytes(RecoveryWire.Uuid(envelope["character_id"]),
                RecoveryWire.Base64(envelope["request_body_base64"], MaximumBodyBytes));
            RecoveryWire.Require(pending.RequestSha256 == RecoveryWire.Hash(envelope["request_sha256"]));
            return pending;
        }
    }
}
