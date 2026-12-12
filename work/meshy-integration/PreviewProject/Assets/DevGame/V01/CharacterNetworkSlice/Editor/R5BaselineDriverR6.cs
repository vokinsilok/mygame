using System;
using DevGame.V01.Presentation;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace DevGame.V01.CharacterNetworkSlice.EditorTools
{
    /// <summary>Локальная проекция трёх клипов и двух опор. Не пишет actor/root и не сканирует mesh.</summary>
    public sealed class R5BaselineDriver : IDisposable
    {
        public const float MaximumCorrection = .12f;
        private readonly PlayableGraph graph;
        private readonly AnimationMixerPlayable mixer;
        private readonly AnimationClipPlayable idle, jog, run;
        private readonly Leg[] legs = new Leg[2];
        private readonly int groundMask;
        private double phase, idleTime;
        public float MaximumRequestedCorrection { get; private set; }
        public float MaximumAppliedCorrection { get; private set; }
        public float MaximumReachError { get; private set; }
        public ForwardBlendFrame Frame { get; private set; }
        private sealed class Leg
        {
            public Transform hip, knee, foot;
            public ForwardLegDefinition definition;
            public bool locked, groundValid;
            public Vector3 worldLock, groundPoint, groundNormal, samplePosition;
            public float cacheSeconds;
        }
        public R5BaselineDriver(Animator animator, ForwardPoseDefinition definition)
        {
            if (!definition.Valid) throw new ArgumentException("CHAR_R5_DEFINITION_REQUIRED");
            groundMask = definition.groundMask;
            var definitions = new[] { definition.left, definition.right };
            for (int side = 0; side < 2; side++)
            {
                var d = definitions[side];
                var l = new Leg { definition = d, hip = animator.transform.Find(d.hipPath), knee = animator.transform.Find(d.kneePath), foot = animator.transform.Find(d.footPath) };
                if (l.hip == null || l.knee == null || l.foot == null || d.soleLocal == null || d.soleLocal.Length == 0) throw new ArgumentException("CHAR_R5_RIG_REQUIRED");
                legs[side] = l;
            }
            animator.runtimeAnimatorController = null; animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; animator.enabled = true;
            graph = PlayableGraph.Create("Forward presentation r5"); graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 3);
            idle = Clip(definition.idle, 0); jog = Clip(definition.jog, 1); run = Clip(definition.run, 2);
            var output = AnimationPlayableOutput.Create(graph, "Character", animator); output.SetSourcePlayable(mixer); graph.Play();
        }
        private AnimationClipPlayable Clip(AnimationClip clip, int port)
        {
            var playable = AnimationClipPlayable.Create(graph, clip); playable.SetApplyFootIK(false); playable.SetSpeed(0);
            graph.Connect(playable, 0, mixer, port); return playable;
        }
        public void Reset()
        {
            phase = 0; idleTime = 0;
            for (int i = 0; i < 2; i++) { legs[i].locked = false; legs[i].groundValid = false; legs[i].cacheSeconds = 0; }
        }
        public Vector3 Contact(int side) => legs[side].foot.TransformPoint(legs[side].definition.contactLocal);
        public Vector3 WorldLock(int side) => legs[side].worldLock;
        public bool IsLocked(int side) => legs[side].locked;
        public float SolePlaneDistance(int side)
        {
            var l = legs[side]; if (!l.groundValid) return float.NaN;
            float low = float.PositiveInfinity;
            for (int i = 0; i < l.definition.soleLocal.Length; i++)
                low = Mathf.Min(low, Vector3.Dot(l.foot.TransformPoint(l.definition.soleLocal[i]) - l.groundPoint, l.groundNormal));
            return low;
        }
        public void Evaluate(float speed, float dt)
        {
            if (!float.IsFinite(speed) || speed < 0 || speed > 6.6001f || !float.IsFinite(dt) || dt < 0 || dt > .25f) throw new ArgumentOutOfRangeException(nameof(speed));
            float jogWeight, runWeight = 0, idleWeight = 0;
            if (speed <= 3.5f) { jogWeight = speed / 3.5f; idleWeight = 1 - jogWeight; }
            else { runWeight = Mathf.Min(1, (speed - 3.5f) / 2.5f); jogWeight = 1 - runWeight; }
            float frequency = speed == 0 ? 0 : runWeight == 0 ? 1 / .7f : jogWeight == 0 ? speed / 6 / .6f : Mathf.Clamp(jogWeight / .7f + runWeight / .6f, .9f / .6f, 1.1f / .7f);
            phase = (phase + dt * frequency) % 1; idleTime = (idleTime + dt) % 4;
            idle.SetTime(idleTime); jog.SetTime(phase * .7); run.SetTime(phase * .6);
            mixer.SetInputWeight(0, idleWeight); mixer.SetInputWeight(1, jogWeight); mixer.SetInputWeight(2, runWeight); graph.Evaluate(0);
            Frame = new ForwardBlendFrame(speed == 0 ? PresentationMode.Idle : PresentationMode.ForwardBlend, speed, idleWeight, jogWeight, runWeight, (float)phase, jogWeight >= runWeight ? frequency * .7f : frequency * .6f, jogWeight > 0 ? frequency * .7f : 0, runWeight > 0 ? frequency * .6f : 0);
            MaximumRequestedCorrection = 0; MaximumAppliedCorrection = 0; MaximumReachError = 0;
            float stance = runWeight > 0 ? 1f / 6 : .28f;
            for (int side = 0; side < 2; side++)
            {
                var l = legs[side]; var proxy = Contact(side);
                l.cacheSeconds -= dt;
                if (l.cacheSeconds <= 0 || (proxy - l.samplePosition).sqrMagnitude > .0225f)
                {
                    l.groundValid = Physics.Raycast(proxy + Vector3.up * .35f, Vector3.down, out var hit, .9f, groundMask, QueryTriggerInteraction.Ignore);
                    if (l.groundValid) { l.groundPoint = hit.point; l.groundNormal = hit.normal; }
                    l.samplePosition = proxy; l.cacheSeconds = .05f;
                }
                float legPhase = Mathf.Repeat((float)phase + side * .5f, 1);
                bool contact = speed > 0 && legPhase <= stance && l.groundValid;
                if (contact && !l.locked) l.worldLock = proxy - l.groundNormal * Vector3.Dot(proxy - l.groundPoint, l.groundNormal);
                l.locked = contact;
                float envelope = contact ? Mathf.SmoothStep(0, 1, Mathf.Min(legPhase, stance - legPhase) / .025f) : 0;
                Vector3 requested = contact ? (l.worldLock - proxy) * envelope : Vector3.zero;
                Apply(l, requested, Vector3.zero, out var applied);
                float low = SolePlaneDistance(side);
                if (l.groundValid && low < 0) requested += l.groundNormal * -low;
                Apply(l, requested, applied, out _);
            }
        }
        private void Apply(Leg l, Vector3 requested, Vector3 previousApplied, out Vector3 applied)
        {
            MaximumRequestedCorrection = Mathf.Max(MaximumRequestedCorrection, requested.magnitude);
            applied = Vector3.ClampMagnitude(requested, MaximumCorrection);
            MaximumAppliedCorrection = Mathf.Max(MaximumAppliedCorrection, applied.magnitude);
            Vector3 target = l.foot.position + applied - previousApplied; Quaternion rotation = l.foot.rotation;
            Solve(l.hip, l.knee, l.foot, target); l.foot.rotation = rotation;
            MaximumReachError = Mathf.Max(MaximumReachError, Vector3.Distance(l.foot.position, target));
        }
        private static void Solve(Transform hip, Transform knee, Transform ankle, Vector3 target)
        {
            Vector3 origin = hip.position, oldKnee = knee.position;
            float a = Vector3.Distance(origin, oldKnee), b = Vector3.Distance(oldKnee, ankle.position);
            Vector3 direction = target - origin; float raw = direction.magnitude;
            if (a < 1e-6f || b < 1e-6f || raw < 1e-6f) return; direction /= raw;
            float distance = Mathf.Clamp(raw, Mathf.Abs(a - b) + 1e-5f, a + b - 1e-5f);
            Vector3 bend = Vector3.ProjectOnPlane(oldKnee - origin, direction).normalized;
            if (bend.sqrMagnitude < .5f) bend = Vector3.ProjectOnPlane(hip.forward, direction).normalized;
            float along = (a * a - b * b + distance * distance) / (2 * distance);
            float height = Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            Vector3 desired = origin + direction * along + bend * height;
            hip.rotation = Quaternion.FromToRotation(knee.position - origin, desired - origin) * hip.rotation;
            knee.rotation = Quaternion.FromToRotation(ankle.position - knee.position, target - knee.position) * knee.rotation;
        }
        public void Dispose() { if (graph.IsValid()) graph.Destroy(); }
    }
}
