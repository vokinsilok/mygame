using System;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1
{
    // Visible pose and confirmed effects only. No item/body UID, ammunition or condition.
    public struct S5FirearmMotion : INetworkSerializable, IEquatable<S5FirearmMotion>
    {
        public byte Template, Flags, Action;
        public short Pitch;
        public double ActionStarted, ShotStarted;
        public float ActionDuration;
        public uint ShotSequence;
        public bool Aiming => (Flags & 1) != 0;
        public bool BoltOpen => (Flags & 2) != 0;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Template); serializer.SerializeValue(ref Flags);
            serializer.SerializeValue(ref Action); serializer.SerializeValue(ref Pitch);
            serializer.SerializeValue(ref ActionStarted); serializer.SerializeValue(ref ActionDuration);
            serializer.SerializeValue(ref ShotSequence); serializer.SerializeValue(ref ShotStarted);
        }
        public bool Equals(S5FirearmMotion other) => Template == other.Template && Flags == other.Flags &&
            Action == other.Action && Pitch == other.Pitch && ActionStarted.Equals(other.ActionStarted) &&
            ActionDuration.Equals(other.ActionDuration) && ShotSequence == other.ShotSequence && ShotStarted.Equals(other.ShotStarted);
        public float ReloadPhase(double now) => Action == 1 && ActionDuration > 0 &&
            double.IsFinite(now) && now >= ActionStarted && now < ActionStarted + ActionDuration
            ? Mathf.Clamp01((float)((now - ActionStarted) / ActionDuration)) : -1;
        public static byte VisualAction(int action) => (ExpeditionAction)action switch {
            ExpeditionAction.ReloadMagazine => 1, ExpeditionAction.OpenBolt => 2,
            ExpeditionAction.CloseBolt => 3, ExpeditionAction.LoadFixedRound => 4,
            ExpeditionAction.ClearWeaponMalfunction => 5, _ => 0 };
        public static bool TryPitch(Vector3 aim, float yaw, out short pitch)
        {
            pitch = 0;
            if (!float.IsFinite(yaw) || !float.IsFinite(aim.sqrMagnitude) || aim.sqrMagnitude < .9f || aim.sqrMagnitude > 1.1f) return false;
            var horizontal = new Vector3(aim.x, 0, aim.z);
            if (horizontal.sqrMagnitude < .0001f || Vector3.Dot(Quaternion.Euler(0, yaw, 0) * Vector3.forward, horizontal.normalized) < .5f) return false;
            pitch = (short)Mathf.RoundToInt(Mathf.Clamp(-Mathf.Asin(aim.normalized.y) * Mathf.Rad2Deg, -85, 85) * 100);
            return true;
        }
    }
}
