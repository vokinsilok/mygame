using System;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1
{
    public sealed partial class S1Player
    {
        public readonly NetworkVariable<S5FirearmMotion> FirearmMotion = new NetworkVariable<S5FirearmMotion>(default, NetworkVariableReadPermission.Everyone);
        Guid firearmVisualBody, firearmVisualItem;
        S1ItemTemplate firearmVisualTemplate;
        bool firearmVisualAllowed;
        short firearmVisualPitch;
        double nextFirearmLook;

        void ProjectFirearmState(ExpeditionState state)
        {
            var held = state.HeldFirearm;
            var template = held?.Template ?? default;
            if (firearmVisualBody != state.BodyId || firearmVisualItem != state.HandsId || firearmVisualTemplate != template)
            {
                firearmVisualBody = state.BodyId; firearmVisualItem = state.HandsId; firearmVisualTemplate = template;
                firearmVisualPitch = 0; nextFirearmLook = 0; WeaponAiming.Value = false;
                FirearmMotion.Value = new S5FirearmMotion { ShotSequence = FirearmMotion.Value.ShotSequence };
            }
            firearmVisualAllowed = held != null && held.H > 0 && S3WeaponCatalog.IsFirearm(template) &&
                state.Vitals.Life == S2LifeState.Conscious && !state.Vitals.Sleeping;
            RefreshFirearmMotion();
        }

        public bool ProjectFirearmLook(Vector3 aim, double now)
        {
            if (!IsServer || !firearmVisualAllowed || !Avatar.HasServerAuthority() || ArrivalSelectionAllowed.Value || S3ControlBlocked.Value ||
                !double.IsFinite(now) || now < nextFirearmLook || !S5FirearmMotion.TryPitch(aim, Avatar.Yaw.Value, out short pitch)) return false;
            nextFirearmLook = now + .09; firearmVisualPitch = pitch; RefreshFirearmMotion(); return true;
        }

        public void ProjectFirearmShot(Guid body, Guid weapon, Vector3 aim, double now)
        {
            // A committed shot survives a subsequent disconnect, but never migrates to another body or item.
            if (!IsServer || !firearmVisualAllowed || body != firearmVisualBody || weapon != firearmVisualItem ||
                !double.IsFinite(now) || !S5FirearmMotion.TryPitch(aim, Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg, out short pitch)) return;
            firearmVisualPitch = pitch;
            var motion = FirearmMotion.Value;
            motion.ShotSequence = unchecked(motion.ShotSequence + 1); if (motion.ShotSequence == 0) motion.ShotSequence = 1;
            motion.ShotStarted = now; FirearmMotion.Value = motion; RefreshFirearmMotion();
        }

        void RefreshFirearmMotion()
        {
            if (!IsServer || NetworkManager == null) return;
            var motion = FirearmMotion.Value;
            bool visible = firearmVisualAllowed && Life.Value == (int)S2LifeState.Conscious && !Sleeping.Value;
            motion.Template = visible ? (byte)firearmVisualTemplate : (byte)0;
            bool active = visible && Avatar.Ready.Value && !ArrivalSelectionAllowed.Value && !S3ControlBlocked.Value;
            if (!active && WeaponAiming.Value) WeaponAiming.Value = false;
            motion.Flags = (byte)((active && WeaponAiming.Value ? 1 : 0) | (visible && WeaponBolt.Value == (byte)S3BoltState.Open ? 2 : 0));
            motion.Pitch = active ? firearmVisualPitch : (short)0;
            byte action = S5FirearmMotion.VisualAction(WeaponAction.Value);
            bool timeline = active && action != 0 && float.IsFinite(ActionDuration.Value) && ActionDuration.Value > 0 && ActionDuration.Value <= 10 &&
                float.IsFinite(ActionEnds.Value) && ActionEnds.Value > NetworkManager.ServerTime.Time;
            motion.Action = timeline ? action : (byte)0;
            motion.ActionDuration = timeline ? ActionDuration.Value : 0;
            motion.ActionStarted = timeline ? (double)ActionEnds.Value - ActionDuration.Value : 0;
            if (!visible) motion.ShotStarted = 0;
            FirearmMotion.Value = motion;
        }
    }
}
