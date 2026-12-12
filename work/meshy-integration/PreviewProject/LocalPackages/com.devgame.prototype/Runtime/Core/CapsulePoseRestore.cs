using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.Prototype.Core
{
    public struct CapsuleRestoreSupport
    {
        public Vector3 Point;
        public Vector3 Normal;
        public float Drop;
        public string Failure;
    }

    public static class CapsulePoseRestore
    {
        // Ранний срез не восстанавливает неподдержанную позу над пропастью и не выбирает новый spawn молча.
        public const float MaximumSupportDrop = 3;

        public static bool TryEnable(CharacterController controller, out CapsuleRestoreSupport support)
        {
            support = default;
            Transform body = controller.transform;
            Vector3 scale = body.lossyScale;
            if (controller.enabled || !Finite(body.position) ||
                (scale - Vector3.one).sqrMagnitude > .000001f || Vector3.Dot(body.up, Vector3.up) < .9999f ||
                controller.radius <= controller.skinWidth || controller.height < controller.radius * 2)
            { support.Failure = "PROTO_RESTORE_CONFIGURATION"; return false; }
            PhysicsScene physics = body.gameObject.scene.GetPhysicsScene();
            Vector3 center = body.TransformPoint(controller.center);
            Vector3 foot = center - Vector3.up * (controller.height * .5f);
            Physics.SyncTransforms();
            if (!physics.Raycast(foot + Vector3.up * controller.radius, Vector3.down, out RaycastHit hit,
                MaximumSupportDrop + controller.radius, ~0, QueryTriggerInteraction.Ignore) ||
                hit.point.y > foot.y + controller.skinWidth)
            { support.Failure = "PROTO_RESTORE_UNSUPPORTED"; return false; }
            support.Point = hit.point;
            support.Normal = hit.normal;
            support.Drop = foot.y - hit.point.y;
            // Допустимая skin-оболочка не считается проникновением; проверяем весь внутренний объём, а не центр-ray.
            float halfSegment = controller.height * .5f - controller.radius;
            var overlap = new Collider[1];
            if (physics.OverlapCapsule(center - Vector3.up * halfSegment, center + Vector3.up * halfSegment,
                controller.radius - controller.skinWidth, overlap, ~0, QueryTriggerInteraction.Ignore) != 0)
            { support.Failure = "PROTO_RESTORE_COLLISION"; return false; }
            // Ни Y, ни XZ snapshot не меняются: включение и обычный Move выполняют физику без нового ground-snap.
            controller.enabled = true;
            return true;
        }

        private static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    }
}
