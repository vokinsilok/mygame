using System;
using DevGame.Prototype.Core;
using UnityEngine;

namespace DevGame.Prototype.Zone
{
    public sealed class PrototypeDanger
    {
        private const float DamagePerSecond = 5;
        private readonly Vector3 center;
        private readonly Vector2 radii;

        public PrototypeDanger(Vector3 center, Vector2 radii)
        {
            if (!float.IsFinite(center.x) || !float.IsFinite(center.y) || !float.IsFinite(center.z) ||
                !float.IsFinite(radii.x) || !float.IsFinite(radii.y) || radii.x <= 0 || radii.y <= 0)
                throw new ArgumentOutOfRangeException(nameof(radii), "PROTO_DANGER_BOUNDS_INVALID");
            this.center = center;
            this.radii = radii;
        }

        public bool Contains(Vector3 position)
        {
            float x = (position.x - center.x) / radii.x;
            float z = (position.z - center.z) / radii.y;
            return x * x + z * z <= 1;
        }

        public void Tick(PrototypeAvatar avatar, float deltaSeconds)
        {
            if (!avatar.IsServer || !avatar.HasServerAuthority()) return;
            bool inside = Contains(avatar.transform.position);
            avatar.SetHealth(avatar.Health.Value - (inside ? DamagePerSecond * deltaSeconds : 0), inside);
        }
    }
}
