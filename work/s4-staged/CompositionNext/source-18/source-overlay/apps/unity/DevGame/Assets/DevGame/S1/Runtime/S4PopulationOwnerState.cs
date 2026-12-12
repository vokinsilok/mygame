using System;
using Unity.Collections;
using Unity.Netcode;

namespace DevGame.S1
{
    // Единый owner-only snapshot. Admission — публичная session_id:generation, не credential/token.
    public struct S4PopulationOwnerState : INetworkSerializable, IEquatable<S4PopulationOwnerState>
    {
        public FixedString64Bytes Body;
        public FixedString128Bytes Admission;
        public ulong InjuryRevision;
        public double WorkingSeconds;
        public float Intensity, RemainingSeconds;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Body); serializer.SerializeValue(ref Admission);
            serializer.SerializeValue(ref InjuryRevision); serializer.SerializeValue(ref WorkingSeconds);
            serializer.SerializeValue(ref Intensity); serializer.SerializeValue(ref RemainingSeconds);
        }
        public bool Equals(S4PopulationOwnerState other)=>Body.Equals(other.Body)&&Admission.Equals(other.Admission)&&InjuryRevision==other.InjuryRevision
            &&WorkingSeconds==other.WorkingSeconds&&Intensity==other.Intensity&&RemainingSeconds==other.RemainingSeconds;
        public override bool Equals(object obj)=>obj is S4PopulationOwnerState other&&Equals(other);
        public override int GetHashCode()=>Body.GetHashCode()^Admission.GetHashCode()^InjuryRevision.GetHashCode()^WorkingSeconds.GetHashCode();
    }
}
