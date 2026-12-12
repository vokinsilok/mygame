using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.World.Server
{
    // Непрозрачные снимки уже проверенного авторитетным доменом перехода.
    public sealed class CharacterWrite
    {
        public Guid CharacterId { get; }
        public long ExpectedVersion { get; }
        public int FormatVersion { get; }
        private readonly byte[] state;
        public byte[] State => (byte[])state.Clone();
        public CharacterWrite(Guid characterId, long expectedVersion, int formatVersion, byte[] state)
        {
            WorldTransaction.Validate(characterId, expectedVersion, formatVersion, state);
            CharacterId = characterId; ExpectedVersion = expectedVersion; FormatVersion = formatVersion;
            this.state = (byte[])state.Clone();
        }
    }
    public sealed class EntityWrite
    {
        public Guid EntityId { get; }
        public string Kind { get; }
        public long ExpectedVersion { get; }
        public int FormatVersion { get; }
        private readonly byte[] payload;
        public byte[] Payload => (byte[])payload.Clone();
        public bool Tombstone { get; }
        public DateTimeOffset? ExpiresAt { get; }
        public EntityWrite(Guid entityId, string kind, long expectedVersion, int formatVersion,
            byte[] payload, bool tombstone = false, DateTimeOffset? expiresAt = null)
        {
            WorldTransaction.Validate(entityId, expectedVersion, formatVersion, payload);
            if (string.IsNullOrEmpty(kind) || kind.Length > 64 || kind.Any(c => c < 33 || c > 126))
                throw new ArgumentException("Kind должен содержать 1..64 печатных ASCII символа.", nameof(kind));
            EntityId = entityId; Kind = kind; ExpectedVersion = expectedVersion; FormatVersion = formatVersion;
            this.payload = (byte[])payload.Clone(); Tombstone = tombstone;
            ExpiresAt = expiresAt.HasValue ? new DateTimeOffset(expiresAt.Value.UtcTicks - expiresAt.Value.UtcTicks % 10, TimeSpan.Zero) : (DateTimeOffset?)null;
        }
    }
    public sealed class WorldTransaction
    {
        public const int MaximumCharacters = 128;
        public const int MaximumEntities = 128;
        public Guid ServerId { get; }
        public Guid ActorCharacterId { get; }
        public Guid OperationId { get; }
        public IReadOnlyList<CharacterWrite> Characters { get; }
        public IReadOnlyList<EntityWrite> Entities { get; }
        public WorldResourceMutation OptionalResourceMutation { get; }
        public WorldIdentityWrite OptionalIdentityWrite { get; }
        private readonly byte[] result;
        public byte[] Result => (byte[])result.Clone();
        public WorldTransaction(Guid serverId, Guid actorCharacterId, Guid operationId,
            IEnumerable<CharacterWrite> characters, IEnumerable<EntityWrite> entities, byte[] result,
            WorldResourceMutation optionalResourceMutation = null, WorldIdentityWrite optionalIdentityWrite = null)
        {
            if (serverId == Guid.Empty || actorCharacterId == Guid.Empty || operationId == Guid.Empty)
                throw new ArgumentException("Необходимы постоянные идентификаторы.");
            var cs = (characters ?? throw new ArgumentNullException(nameof(characters))).Take(MaximumCharacters + 1).ToArray();
            var es = (entities ?? throw new ArgumentNullException(nameof(entities))).Take(MaximumEntities + 1).ToArray();
            if (cs.Length < 1 || cs.Length > MaximumCharacters || es.Length > MaximumEntities || cs.Any(c => c == null) || es.Any(e => e == null))
                throw new ArgumentException("Превышено ограничение числа участников атомарной транзакции.");
            if (cs.Select(c => c.CharacterId).Distinct().Count() != cs.Length ||
                es.Select(e => e.EntityId).Distinct().Count() != es.Length || !cs.Any(c => c.CharacterId == actorCharacterId))
                throw new ArgumentException("Идентификаторы не должны повторяться; actor должен участвовать в записи.");
            if (result == null || result.Length > 1024 * 1024) throw new ArgumentException("Размер результата вне границ.");
            if (optionalResourceMutation != null)
            {
                var mutation = optionalResourceMutation;
                if (mutation.Kind == WorldResourceMutationKind.TransferOwnership)
                { if (!cs.Any(c => c.CharacterId == mutation.NewOwnerCharacterId)) throw new ArgumentException("Получатель должен участвовать в записи."); }
                else if (mutation.Kind == WorldResourceMutationKind.RetireOwned)
                { if (!cs.Any(c => c.CharacterId == mutation.ExpectedOwnerCharacterId)) throw new ArgumentException("Владелец должен участвовать в записи."); }
                else if (mutation.Kind != WorldResourceMutationKind.Claim && mutation.Kind != WorldResourceMutationKind.ConsumeAndReform)
                    throw new ArgumentException("Неизвестный переход общего ресурса.");
            }
            if (optionalIdentityWrite != null && optionalIdentityWrite.CharacterId != actorCharacterId)
                throw new ArgumentException("Identity изменяет только actor.");
            OptionalIdentityWrite = optionalIdentityWrite;
            OptionalResourceMutation = optionalResourceMutation;
            ServerId = serverId; ActorCharacterId = actorCharacterId; OperationId = operationId;
            Characters = Array.AsReadOnly(cs.OrderBy(c => c.CharacterId.ToString("N"), StringComparer.Ordinal).ToArray());
            Entities = Array.AsReadOnly(es.OrderBy(e => e.EntityId.ToString("N"), StringComparer.Ordinal).ToArray());
            this.result = (byte[])result.Clone();
        }
        internal static void Validate(Guid id, long expected, int format, byte[] bytes)
        {
            if (id == Guid.Empty || expected < 0 || expected == long.MaxValue || format <= 0)
                throw new ArgumentException("Некорректный ID, версия или формат.");
            if (bytes == null || bytes.Length < 1 || bytes.Length > 4 * 1024 * 1024)
                throw new ArgumentException("Размер снимка вне границ.");
        }
    }
    public sealed class CommittedWorldVersion
    {
        public Guid Id { get; }
        public long Version { get; }
        public CommittedWorldVersion(Guid id, long version) { Id = id; Version = version; }
    }
    public sealed class WorldTransactionResult
    {
        public Guid ActorCharacterId { get; }
        public IReadOnlyList<CommittedWorldVersion> Characters { get; }
        public IReadOnlyList<CommittedWorldVersion> Entities { get; }
        private readonly byte[] result;
        public byte[] Result => (byte[])result.Clone();
        public bool Replayed { get; }
        internal WorldTransactionResult(Guid actor, CommittedWorldVersion[] characters, CommittedWorldVersion[] entities, byte[] result, bool replayed)
        { ActorCharacterId = actor; Characters = Array.AsReadOnly(characters); Entities = Array.AsReadOnly(entities); this.result = (byte[])result.Clone(); Replayed = replayed; }
    }
    public sealed class WorldEntityRecord
    {
        public Guid EntityId { get; }
        public string Kind { get; }
        public long Version { get; }
        public int FormatVersion { get; }
        private readonly byte[] payload;
        public byte[] Payload => (byte[])payload.Clone();
        public bool Tombstone { get; }
        public DateTimeOffset? ExpiresAt { get; }
        internal WorldEntityRecord(Guid id, string kind, long version, int format, byte[] payload, bool tombstone, DateTimeOffset? expiresAt)
        { EntityId = id; Kind = kind; Version = version; FormatVersion = format; this.payload = (byte[])payload.Clone(); Tombstone = tombstone; ExpiresAt = expiresAt; }
    }
}
