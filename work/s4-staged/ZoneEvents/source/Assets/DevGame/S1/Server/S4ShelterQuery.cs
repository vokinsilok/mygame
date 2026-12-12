using System;
using DevGame.Prototype.Core;
using UnityEngine;
using S4ShelterStructure = DevGame.S1.S4ShelterStructure;

namespace DevGame.S1.Server
{
    public readonly struct S4ShelterResult
    {
        public readonly bool GeometryReady, Roof;
        public readonly int ClosedDirections;
        public readonly string StructureId;
        public bool Protected => GeometryReady && Roof && ClosedDirections >= 6;
        public S4ShelterResult(bool ready, bool roof, int closed, string structure)
        { GeometryReady = ready; Roof = roof; ClosedDirections = closed; StructureId = structure; }
    }

    // Dedicated/main thread, после physics/синхронизации дверей. Нет camera/клиентских shelter flags.
    public sealed class S4ShelterQuery
    {
        readonly Func<Vector3, float, bool> geometryReady;
        readonly int layerMask;
        readonly RaycastHit[] hits = new RaycastHit[32];
        readonly float roofMeters, wallMeters;

        public S4ShelterQuery(IPrototypeWorldStreaming streaming, int buildingLayers, float roofMeters = 32, float wallMeters = 12)
            : this(streaming == null ? throw new ArgumentNullException(nameof(streaming)) : new Func<Vector3, float, bool>(streaming.IsCollisionReady),
                buildingLayers, roofMeters, wallMeters) { }

        // Для отдельно загруженной комнаты Root подтверждает весь набор геометрии, а не walkable-радиус её пола.
        public S4ShelterQuery(Func<Vector3, float, bool> geometryReady, int buildingLayers, float roofMeters = 32, float wallMeters = 12)
        {
            this.geometryReady = geometryReady ?? throw new ArgumentNullException(nameof(geometryReady));
            if (buildingLayers == 0 || !Finite(roofMeters) || roofMeters <= 0 || roofMeters > 64 ||
                !Finite(wallMeters) || wallMeters <= 0 || wallMeters > 32) throw new ArgumentException("S4_SHELTER_SETTINGS");
            layerMask = buildingLayers; this.roofMeters = roofMeters; this.wallMeters = wallMeters;
        }

        public S4ShelterResult Sample(Vector3 authoritativeEye)
        {
            if (!Finite(authoritativeEye.x) || !Finite(authoritativeEye.y) || !Finite(authoritativeEye.z))
                throw new ArgumentException("S4_SHELTER_POSITION");
            // Используем фактический collision streaming, не visibility index и не авторский volume.
            if (!geometryReady(authoritativeEye, Mathf.Max(roofMeters, wallMeters))) return Unknown();
            if (!Ray(authoritativeEye, Vector3.up, roofMeters, null, true, out var roof, out bool roofFound)) return Unknown();
            if (!roofFound) return new S4ShelterResult(true, false, 0, null);
            int closed = 0;
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4;
                if (!Ray(authoritativeEye, new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)), wallMeters, roof, false,
                    out _, out bool wallFound)) return Unknown();
                if (wallFound) closed++;
            }
            return new S4ShelterResult(true, true, closed, roof.StructureId);
        }

        bool Ray(Vector3 origin, Vector3 direction, float distance, S4ShelterStructure required, bool roofOnly,
            out S4ShelterStructure structure, out bool found)
        {
            structure = null; found = false;
            int count = Physics.RaycastNonAlloc(origin, direction, hits, distance, layerMask, QueryTriggerInteraction.Ignore);
            // При переполнении порядок/полнота не известны. Не превращаем недостаток данных в безопасное здание.
            if (count >= hits.Length) return false;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var collider = hits[i].collider;
                if (collider == null || !collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy) continue;
                if (roofOnly && Mathf.Abs(hits[i].normal.y) < .5f) continue;
                var candidate = collider.GetComponentInParent<S4ShelterStructure>();
                if (candidate == null || !candidate.isActiveAndEnabled || string.IsNullOrWhiteSpace(candidate.StructureId) ||
                    required != null && !required.SameStructure(candidate) || hits[i].distance >= closest) continue;
                closest = hits[i].distance; structure = candidate; found = true;
            }
            return true;
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static S4ShelterResult Unknown() => new S4ShelterResult(false, false, 0, null);
    }
}
