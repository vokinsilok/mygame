using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.Prototype.Core
{
    public struct InventoryEntry : INetworkSerializable, IEquatable<InventoryEntry>
    {
        public FixedString64Bytes Id;
        public FixedString32Bytes Type;
        public long Version;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Id);
            serializer.SerializeValue(ref Type);
            serializer.SerializeValue(ref Version);
        }

        public bool Equals(InventoryEntry other) => Id.Equals(other.Id) && Type.Equals(other.Type) && Version == other.Version;
    }

    public struct GroundItemEntry : INetworkSerializable, IEquatable<GroundItemEntry>
    {
        public InventoryEntry Item;
        public Vector3 Position;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Item);
            serializer.SerializeValue(ref Position);
        }

        public bool Equals(GroundItemEntry other) => Item.Equals(other.Item) && Position.Equals(other.Position);
    }

}
