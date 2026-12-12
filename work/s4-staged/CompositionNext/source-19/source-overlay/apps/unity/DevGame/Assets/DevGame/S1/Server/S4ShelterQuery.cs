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
        readonly Func<string,Vector3,float,bool> geometryReady;
        readonly Func<string,PhysicsScene> physicsScene;
        readonly int layerMask;
        readonly RaycastHit[] hits = new RaycastHit[32];
        readonly float roofMeters, wallMeters;

        // Старые surface callers сохраняют явный default PhysicsScene; S4 actor callers передают точный space.
        public S4ShelterQuery(IPrototypeWorldStreaming streaming,int layers,float roofMeters=32,float wallMeters=12)
            :this(streaming==null?throw new ArgumentNullException(nameof(streaming)):new Func<Vector3,float,bool>(streaming.IsCollisionReady),layers,roofMeters,wallMeters){}
        public S4ShelterQuery(Func<Vector3,float,bool> ready,int layers,float roofMeters=32,float wallMeters=12)
            :this((space,p,r)=>space==S4InterestIndex.Surface&&ready(p,r),space=>space==S4InterestIndex.Surface?Physics.defaultPhysicsScene:throw new InvalidOperationException("S4_SHELTER_SPACE_UNBOUND"),layers,roofMeters,wallMeters){}
        public S4ShelterQuery(Func<string,Vector3,float,bool> ready,Func<string,PhysicsScene> physics,int layers,float roofMeters=32,float wallMeters=12)
        {
            geometryReady=ready??throw new ArgumentNullException(nameof(ready));physicsScene=physics??throw new ArgumentNullException(nameof(physics));
            if(layers==0||!Finite(roofMeters)||roofMeters<=0||roofMeters>64||!Finite(wallMeters)||wallMeters<=0||wallMeters>32)throw new ArgumentException("S4_SHELTER_SETTINGS");
            layerMask=layers;this.roofMeters=roofMeters;this.wallMeters=wallMeters;
        }

        public S4ShelterResult Sample(Vector3 authoritativeEye)=>Sample(S4InterestIndex.Surface,authoritativeEye);
        public S4ShelterResult Sample(string space,Vector3 authoritativeEye)
        {
            if (!Finite(authoritativeEye.x) || !Finite(authoritativeEye.y) || !Finite(authoritativeEye.z))
                throw new ArgumentException("S4_SHELTER_POSITION");
            // Используем фактический collision streaming, не visibility index и не авторский volume.
            float walls=space==S4InterestIndex.Surface?wallMeters:Mathf.Max(wallMeters,32);
            if (!geometryReady(space,authoritativeEye, Mathf.Max(roofMeters, walls))) return Unknown();
            if (!Ray(space,authoritativeEye, Vector3.up, roofMeters, null, true, out var roof, out bool roofFound)) return Unknown();
            if (!roofFound) return new S4ShelterResult(true, false, 0, null);
            int closed = 0;
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4;
                if (!Ray(space,authoritativeEye, new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)), walls, roof, false,
                    out _, out bool wallFound)) return Unknown();
                if (wallFound) closed++;
            }
            return new S4ShelterResult(true, true, closed, roof.StructureId);
        }

        bool Ray(string space,Vector3 origin, Vector3 direction, float distance, S4ShelterStructure required, bool roofOnly,
            out S4ShelterStructure structure, out bool found)
        {
            structure = null; found = false;
            int count = physicsScene(space).Raycast(origin,direction,hits,distance,layerMask,QueryTriggerInteraction.Ignore);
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
