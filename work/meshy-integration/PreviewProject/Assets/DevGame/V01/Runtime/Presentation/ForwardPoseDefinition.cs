using System;
using UnityEngine;

namespace DevGame.V01.Presentation
{
    [Serializable]
    public sealed class ForwardLegDefinition
    {
        public string hipPath, kneePath, footPath;
        public Vector3 contactLocal;
        public Vector3[] soleLocal = Array.Empty<Vector3>();
    }

    /// <summary>Подготовленные данные модели; ядро не знает имён тематического rig.</summary>
    [CreateAssetMenu(menuName = "DevGame/Forward pose definition")]
    public sealed class ForwardPoseDefinition : ScriptableObject
    {
        public AnimationClip idle, jog, run;
        public ForwardLegDefinition left, right;
        public LayerMask groundMask = 1 << 8;
        public bool Valid => idle != null && jog != null && run != null && left != null && right != null;
    }

    /// <summary>Измеренное горизонтальное перемещение, метры/секунду; разрывы сбрасывают clocks и опоры.</summary>
    public sealed class ForwardPoseInput
    {
        public const float SmoothingSeconds = .10f;
        private Vector3 previous, velocity;
        private bool sampled;
        public bool ResetThisFrame { get; private set; }
        public float RawSpeed { get; private set; }
        public Vector3 Displacement { get; private set; }
        public float Speed => velocity.magnitude;
        public void Reset() { sampled = false; velocity = Vector3.zero; RawSpeed = 0; Displacement = Vector3.zero; ResetThisFrame = true; }
        public bool Step(Vector3 position, Vector3 forward, float dt, bool ready)
        {
            ResetThisFrame = false;
            if (!ready || !Finite(position) || !float.IsFinite(dt) || dt <= 0 || dt > .25f)
            { Reset(); return false; }
            if (!sampled) { previous = position; sampled = true; velocity = Vector3.zero; RawSpeed = 0; ResetThisFrame = true; return true; }
            Vector3 delta = position - previous; previous = position;
            if (delta.sqrMagnitude > 4) { Reset(); previous = position; sampled = true; return true; }
            delta.y = 0; Displacement = delta; Vector3 measured = delta / dt; RawSpeed = measured.magnitude;
            velocity = Vector3.Lerp(velocity, measured, 1 - Mathf.Exp(-dt / SmoothingSeconds));
            if (RawSpeed == 0 && Speed < .001f) velocity = Vector3.zero;
            return Speed <= 6.6001f && (RawSpeed <= .001f || Speed < .001f || Vector3.Dot(velocity.normalized, forward) >= .94f);
        }
        private static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    }
}
