using System;

namespace DevGame.World.Server
{
    public enum WorldResourceState { Unclaimed, Owned, Consumed }
    public enum WorldResourceMutationKind { Claim, ConsumeAndReform, TransferOwnership, RetireOwned }

    public sealed class WorldResourceSnapshot
    {
        public string Key { get; }
        public long Generation { get; }
        public Guid ItemId { get; }
        public Guid? OwnerCharacterId { get; }
        public WorldResourceState State { get; }
        // Подготовленное событие, сформировавшее это поколение; null у начального.
        public Guid? PreparedEventId { get; }
        public WorldResourceSnapshot(string key, long generation, Guid itemId, Guid? ownerCharacterId,
            WorldResourceState state, Guid? preparedEventId)
        { Key = key; Generation = generation; ItemId = itemId; OwnerCharacterId = ownerCharacterId; State = state; PreparedEventId = preparedEventId; }
    }

    public sealed class WorldResourceMutation
    {
        public WorldResourceMutationKind Kind { get; }
        public string Key { get; }
        public long ExpectedGeneration { get; }
        public Guid ExpectedItemId { get; }
        public Guid PreparedEventId { get; }
        public Guid NewItemId { get; }
        public Guid ExpectedOwnerCharacterId { get; private set; }
        public Guid NewOwnerCharacterId { get; private set; }

        private WorldResourceMutation(WorldResourceMutationKind kind, string key, long generation, Guid itemId, Guid eventId, Guid newItemId)
        {
            ValidateKey(key);
            if (generation <= 0 || generation == long.MaxValue || itemId == Guid.Empty)
                throw new ArgumentException("Требуется существующее поколение/UID ресурса.");
            Kind = kind; Key = key; ExpectedGeneration = generation; ExpectedItemId = itemId;
            PreparedEventId = eventId; NewItemId = newItemId;
        }
        public static WorldResourceMutation Claim(string key, long expectedGeneration, Guid expectedItemId)
            => new WorldResourceMutation(WorldResourceMutationKind.Claim, key, expectedGeneration, expectedItemId, Guid.Empty, Guid.Empty);

        public static WorldResourceMutation ConsumeAndReform(string key, long expectedGeneration, Guid ownedItemId, Guid preparedEventId, Guid newItemId)
        {
            if (preparedEventId == Guid.Empty || newItemId == Guid.Empty || newItemId == ownedItemId)
                throw new ArgumentException("Подготовленное событие и новый отличный UID обязательны.");
            return new WorldResourceMutation(WorldResourceMutationKind.ConsumeAndReform, key, expectedGeneration, ownedItemId, preparedEventId, newItemId);
        }
        public static WorldResourceMutation TransferOwnership(string key, long expectedGeneration, Guid itemUID,
            Guid expectedOwnerCharacterId, Guid newOwnerCharacterId)
        {
            if (expectedOwnerCharacterId == Guid.Empty || newOwnerCharacterId == Guid.Empty || expectedOwnerCharacterId == newOwnerCharacterId)
                throw new ArgumentException("Требуются два разных постоянных владельца.");
            return new WorldResourceMutation(WorldResourceMutationKind.TransferOwnership, key, expectedGeneration, itemUID, Guid.Empty, Guid.Empty)
            { ExpectedOwnerCharacterId = expectedOwnerCharacterId, NewOwnerCharacterId = newOwnerCharacterId };
        }
        public static WorldResourceMutation RetireOwned(string key, long expectedGeneration, Guid itemUID,
            Guid ownerCharacterId, Guid eventID)
        {
            if (ownerCharacterId == Guid.Empty || eventID == Guid.Empty) throw new ArgumentException("Владелец и событие обязательны.");
            return new WorldResourceMutation(WorldResourceMutationKind.RetireOwned, key, expectedGeneration, itemUID, eventID, Guid.Empty)
            { ExpectedOwnerCharacterId = ownerCharacterId };
        }
        internal static void ValidateKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length > 128) throw new ArgumentException("Некорректный ключ ресурса.", nameof(key));
            foreach (char c in key)
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_'))
                    throw new ArgumentException("Ключ ресурса должен быть каноническим ASCII.", nameof(key));
        }
    }
}
