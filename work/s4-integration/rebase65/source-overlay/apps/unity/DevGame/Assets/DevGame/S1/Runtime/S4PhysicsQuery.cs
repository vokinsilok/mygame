using System;
using UnityEngine;

namespace DevGame.S1
{
    // Полнота составного query обязательна: переполнение закрывает действие, а не теряет препятствие.
    public static class S4PhysicsQuery
    {
        public static bool Linecast(PhysicsScene scene,Vector3 from,Vector3 to,out RaycastHit hit,int layers)
        {Vector3 delta=to-from;hit=default;return delta.sqrMagnitude>1e-10f&&scene.Raycast(from,delta.normalized,out hit,delta.magnitude,layers,QueryTriggerInteraction.Ignore);}
        public static RaycastHit[] RaycastAll(PhysicsScene scene,Vector3 from,Vector3 direction,float distance,int layers)
        {
            var hits=new RaycastHit[512];int count=scene.Raycast(from,direction,hits,distance,layers,QueryTriggerInteraction.Ignore);
            if(count>=hits.Length)throw new InvalidOperationException("S4_PHYSICS_RAY_RESULT_BUDGET");
            Array.Resize(ref hits,count);return hits;
        }
        public static Collider[] OverlapCapsule(PhysicsScene scene,Vector3 a,Vector3 b,float radius,int layers)
        {
            var hits=new Collider[512];int count=scene.OverlapCapsule(a,b,radius,hits,layers,QueryTriggerInteraction.Ignore);
            if(count>=hits.Length)throw new InvalidOperationException("S4_PHYSICS_OVERLAP_RESULT_BUDGET");
            Array.Resize(ref hits,count);return hits;
        }
    }
}
