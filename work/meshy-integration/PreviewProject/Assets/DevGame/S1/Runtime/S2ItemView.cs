using System;
using Unity.Collections;
using Unity.Netcode;
namespace DevGame.S1
{
    public enum S2Action { Hands, Use, Aid, Revive, Sleep, Wake, Gather, CraftBandage, CancelCraft, Repair, GiveUp, Respawn, LootCorpse, LootUnconscious, Purchase, StationTreatment, Profile, Radio, Equip, Melee, AcceptMission, CompleteMission, ProfessionalRepair, CraftMedkit, ProcessNutrition, WorkbenchWindow, ChooseArrival }
    public struct S2ItemView : INetworkSerializable, IEquatable<S2ItemView>
    {
        public FixedString64Bytes Id, Parent;
        public byte Template, Slot, BoltState, ChamberState;
        public int Quantity;
        // Charge: остаток воды в мл для Water, заряд в секундах для остальных шаблонов.
        public float Condition, Maximum, Charge;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Id); serializer.SerializeValue(ref Parent);
            serializer.SerializeValue(ref Template); serializer.SerializeValue(ref Slot); serializer.SerializeValue(ref Quantity);
            serializer.SerializeValue(ref Condition); serializer.SerializeValue(ref Maximum); serializer.SerializeValue(ref Charge);serializer.SerializeValue(ref BoltState);serializer.SerializeValue(ref ChamberState);
        }
        public bool Equals(S2ItemView other) => Id.Equals(other.Id) && Parent.Equals(other.Parent) && Template == other.Template && Slot == other.Slot && Quantity == other.Quantity && Condition == other.Condition && Maximum == other.Maximum && Charge == other.Charge && BoltState==other.BoltState && ChamberState==other.ChamberState;
    }
}
