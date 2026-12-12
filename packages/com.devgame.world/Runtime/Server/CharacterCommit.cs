using System;

namespace DevGame.World.Server
{
    // Только результат уже проверенной сервером команды. Клиент не конструирует этот объект.
    public sealed class CharacterCommit
    {
        public Guid ServerId { get; }
        public Guid CharacterId { get; }
        public Guid OperationId { get; }
        public long ExpectedVersion { get; }
        public int FormatVersion { get; }
        private readonly byte[] state;
        private readonly byte[] result;
        public byte[] State => (byte[])state.Clone();
        public byte[] Result => (byte[])result.Clone();
        public WorldResourceMutation OptionalResourceMutation { get; }

        public CharacterCommit(Guid serverId, Guid characterId, Guid operationId, long expectedVersion,
            int formatVersion, byte[] state, byte[] result)
            : this(serverId, characterId, operationId, expectedVersion, formatVersion, state, result, null) { }

        public CharacterCommit(Guid serverId, Guid characterId, Guid operationId, long expectedVersion,
            int formatVersion, byte[] state, byte[] result, WorldResourceMutation optionalResourceMutation)
        {
            if (serverId == Guid.Empty || characterId == Guid.Empty || operationId == Guid.Empty)
                throw new ArgumentException("Необходимы постоянные идентификаторы.");
            if (expectedVersion < 0 || expectedVersion == long.MaxValue || formatVersion <= 0)
                throw new ArgumentOutOfRangeException(nameof(expectedVersion));
            if (state == null || state.Length == 0 || state.Length > 4 * 1024 * 1024)
                throw new ArgumentException("Размер снимка вне допустимых границ.", nameof(state));
            if (result == null || result.Length > 1024 * 1024)
                throw new ArgumentException("Размер результата вне допустимых границ.", nameof(result));
            if (optionalResourceMutation != null && (optionalResourceMutation.Kind == WorldResourceMutationKind.TransferOwnership || optionalResourceMutation.Kind == WorldResourceMutationKind.RetireOwned))
                throw new ArgumentException("TransferOwnership/RetireOwned требуют WorldTransaction.", nameof(optionalResourceMutation));
            ServerId = serverId; CharacterId = characterId; OperationId = operationId;
            ExpectedVersion = expectedVersion; FormatVersion = formatVersion;
            this.state = (byte[])state.Clone(); this.result = (byte[])result.Clone();
            OptionalResourceMutation = optionalResourceMutation;
        }
    }

    public sealed class CharacterSnapshot
    {
        public long Version { get; }
        public int FormatVersion { get; }
        public byte[] State { get; }
        public CharacterSnapshot(long version, int formatVersion, byte[] state)
        { Version = version; FormatVersion = formatVersion; State = state; }
    }

    public sealed class WorldCharacterRecord
    {
        public Guid CharacterId { get; }
        public CharacterSnapshot Snapshot { get; }
        public WorldCharacterRecord(Guid characterId, CharacterSnapshot snapshot)
        { CharacterId = characterId; Snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot)); }
    }

    public sealed class PersistedOperation
    {
        public Guid CharacterId { get; }
        public long Version { get; }
        public byte[] Result { get; }
        public PersistedOperation(Guid characterId, long version, byte[] result)
        { CharacterId = characterId; Version = version; Result = result; }
    }

    public sealed class CommitResult
    {
        public long Version { get; }
        public byte[] Result { get; }
        public bool Replayed { get; }
        public CommitResult(long version, byte[] result, bool replayed)
        { Version = version; Result = result; Replayed = replayed; }
    }
}
