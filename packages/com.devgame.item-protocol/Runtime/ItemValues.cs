using System;
using Newtonsoft.Json.Linq;

namespace DevGame.ItemProtocol
{
    public sealed class ItemProtocolException : Exception
    {
        public string Code { get; }
        public string Outcome { get; }
        public bool Retryable { get; }
        public Guid? CorrelationId { get; }
        public ItemProtocolException(string code, string outcome = "unknown", bool retryable = false, Guid? correlationId = null) : base(code)
        { Code = code; Outcome = outcome; Retryable = retryable; CorrelationId = correlationId; }
    }
    /// <summary>Ожидаемый binding; полномочия подтверждает транспорт и backend.</summary>
    public sealed class ItemScope
    {
        public string Environment { get; }
        public string ServerId { get; }
        public ItemScope(string environment, string serverId)
        { ItemJson.Need(environment == "test" || environment == "staging" || environment == "production"); ItemJson.Id(new JValue(serverId)); Environment = environment; ServerId = serverId; }
        internal JObject Json() => new JObject { ["environment"] = Environment, ["server_id"] = ServerId };
    }
    public sealed class ItemLifeRef
    {
        public Guid LifeId { get; }
        public long LifeEpoch { get; }
        public ItemLifeRef(Guid lifeId, long lifeEpoch) { ItemJson.Need(lifeEpoch >= 1); LifeId = lifeId; LifeEpoch = lifeEpoch; }
        internal JObject Json() => new JObject { ["life_id"] = LifeId.ToString("D"), ["life_epoch"] = ItemJson.Long(LifeEpoch, 1) };
        internal static ItemLifeRef Read(JToken value)
        { var o = ItemJson.Object(value); ItemJson.Fields(o, "life_id life_epoch"); return new ItemLifeRef(ItemJson.Uuid(o["life_id"]), ItemJson.Long(o["life_epoch"], 1)); }
        internal bool Same(ItemLifeRef other) => other != null && LifeId == other.LifeId && LifeEpoch == other.LifeEpoch;
    }
    public sealed class ItemAuthorityContext
    {
        public Guid RuntimeLeaseId { get; }
        public long DeploymentGeneration { get; }
        public long RuntimeEpoch { get; }
        public Guid CharacterSessionId { get; }
        public long CharacterEpoch { get; }
        public ItemAuthorityContext(Guid lease, long generation, long runtimeEpoch, Guid session, long characterEpoch)
        { ItemJson.Need(generation >= 1 && generation <= ItemJson.SafeInteger && runtimeEpoch >= 1 && runtimeEpoch <= ItemJson.SafeInteger && characterEpoch >= 1 && characterEpoch <= ItemJson.SafeInteger); RuntimeLeaseId = lease; DeploymentGeneration = generation; RuntimeEpoch = runtimeEpoch; CharacterSessionId = session; CharacterEpoch = characterEpoch; }
        internal JObject Json() => new JObject { ["runtime_lease_id"] = RuntimeLeaseId.ToString("D"), ["deployment_generation"] = DeploymentGeneration, ["runtime_epoch"] = RuntimeEpoch, ["character_session_id"] = CharacterSessionId.ToString("D"), ["character_epoch"] = CharacterEpoch };
    }
    public sealed class ItemCharacterAuthority
    {
        public ItemScope Scope { get; }
        public ItemAuthorityContext Context { get; }
        public Guid RuntimeId { get; }
        public string RuntimeReleaseId { get; }
        public string ProfileLockRevision { get; }
        public Guid ConnectionId { get; }
        public ItemCharacterAuthority(ItemScope scope, ItemAuthorityContext context, Guid runtimeId, string releaseId, string profileLockRevision, Guid connectionId)
        {
            Scope = scope ?? throw new ArgumentNullException(nameof(scope)); Context = context ?? throw new ArgumentNullException(nameof(context));
            ItemJson.Id(new JValue(releaseId)); ItemJson.Id(new JValue(profileLockRevision));
            RuntimeId = runtimeId; RuntimeReleaseId = releaseId; ProfileLockRevision = profileLockRevision; ConnectionId = connectionId;
        }
        internal JObject Json() => new JObject { ["environment"] = Scope.Environment, ["server_id"] = Scope.ServerId,
            ["runtime_binding"] = new JObject { ["runtime_id"] = RuntimeId.ToString("D"), ["runtime_lease_id"] = Context.RuntimeLeaseId.ToString("D"), ["deployment_generation"] = Context.DeploymentGeneration, ["runtime_epoch"] = Context.RuntimeEpoch, ["runtime_release_id"] = RuntimeReleaseId, ["profile_lock_revision"] = ProfileLockRevision },
            ["connection_id"] = ConnectionId.ToString("D"), ["character_session_id"] = Context.CharacterSessionId.ToString("D"), ["character_epoch"] = Context.CharacterEpoch };
    }
    /// <summary>Неизменяемая команда: retry отправляет те же bytes и business ID.</summary>
    public enum ItemServiceTarget { Inventory, Character }
    public sealed class PreparedItemRequest
    {
        private readonly byte[] bytes;
        public string Route { get; }
        public ItemServiceTarget Target { get; }
        public string Kind { get; }
        public Guid? OperationId { get; }
        public string RequestSha256 { get; }
        public ItemScope Scope { get; }
        public Guid CharacterId { get; }
        public ItemLifeRef Life { get; }
        internal readonly JObject Body;
        internal PreparedItemRequest(ItemScope scope, Guid character, ItemLifeRef life, string route, Guid? operation, JObject body, int cap = 16384, ItemServiceTarget target = ItemServiceTarget.Inventory, bool legacyTransferNumbers = false)
        {
            Scope = scope; CharacterId = character; Life = life; Route = route; Target = target; OperationId = operation; bytes = ItemJson.Encode(body, legacyTransferNumbers); ItemJson.Need(bytes.Length <= cap); Body = ItemJson.Parse(bytes, cap, legacyTransferNumbers); Kind = (string)Body["type"];
            RequestSha256 = ItemJson.Sha(bytes);
        }
        public byte[] GetBytes() => (byte[])bytes.Clone();
    }
}
