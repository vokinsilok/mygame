using System;
using Unity.Netcode;

namespace DevGame.S1
{
    // Public cosmetic attempt timeline. It is not a damage or persistence receipt.
    public struct S5MeleeMotion : INetworkSerializable, IEquatable<S5MeleeMotion>
    {
        public uint Sequence;
        public double Started;
        public byte Style; // 0 stopped, 1 bare hands, 2 existing knife
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        { serializer.SerializeValue(ref Sequence); serializer.SerializeValue(ref Started); serializer.SerializeValue(ref Style); }
        public bool Equals(S5MeleeMotion other) => Sequence == other.Sequence && Started.Equals(other.Started) && Style == other.Style;
    }
}
