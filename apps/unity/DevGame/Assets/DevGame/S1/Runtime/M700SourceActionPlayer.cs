// Source-only integration helper; Unity compilation belongs to the integrator.
// Visual transforms only. This class never requests actions or changes ammo.
using System;
using UnityEngine;

namespace DevGame.Art.SourceOnly
{
    public sealed class M700SourceActionPlayer
    {
        [Serializable] public sealed class BoneData { public string path; }
        [Serializable] public sealed class DeltaData { public float[] pq; }
        [Serializable] public sealed class RoundData { public bool visible; public float[] position; public float[] rotation; }
        [Serializable] public sealed class SampleData { public float t; public DeltaData[] delta; public RoundData round; }
        [Serializable] public sealed class ClipData { public string name; public float duration; public SampleData[] samples; }
        [Serializable] public sealed class ActionData { public string schema; public BoneData[] bones; public ClipData[] clips; public SampleData closedRest; public SampleData openRest; }

        readonly Transform wrapper;
        readonly Transform visualRound;
        readonly Transform[] bones;
        readonly Matrix4x4[] bind;
        readonly ActionData data;
        Vector3[] blendFromPosition, blendToPosition;
        Quaternion[] blendFromRotation, blendToRotation;
        float blendElapsed, blendDuration;
        bool blendOpen;
        public bool IsBlendingBack { get; private set; }

        // spaceRoot = OUTER camera-aligned FirstPerson, identity +Z/+Y basis.
        // lookupRoot = INNER imported FirstPerson (the fixed Y180 correction).
        // The JSON paths are relative to lookupRoot; every JSON delta/prop
        // coordinate is relative to spaceRoot. Do not rotate the data by Y180.
        // Capture the untouched v4 closed bind before any animation/network pose.
        public M700SourceActionPlayer(Transform spaceRoot, Transform lookupRoot, string actionJson, Transform singleRoundVisual = null)
        {
            if (spaceRoot == null) throw new ArgumentNullException(nameof(spaceRoot));
            if (lookupRoot == null) throw new ArgumentNullException(nameof(lookupRoot));
            if (lookupRoot != spaceRoot && !lookupRoot.IsChildOf(spaceRoot))
                throw new ArgumentException("lookupRoot must be inside spaceRoot", nameof(lookupRoot));
            wrapper = spaceRoot;
            visualRound = singleRoundVisual;
            data = JsonUtility.FromJson<ActionData>(actionJson);
            if (data == null || data.schema != "devgame.fp-bind-delta.v1" || data.bones == null || data.clips == null || data.closedRest == null || data.openRest == null)
                throw new ArgumentException("Unsupported M700 action data", nameof(actionJson));
            bones = new Transform[data.bones.Length];
            bind = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i] = lookupRoot.Find(data.bones[i].path);
                if (bones[i] == null) throw new InvalidOperationException("Missing v4 bone: " + data.bones[i].path);
                bind[i] = wrapper.worldToLocalMatrix * bones[i].localToWorldMatrix;
            }
            if (visualRound != null)
            {
                if (visualRound.parent != wrapper) throw new ArgumentException("Round visual wrapper must be a direct child of outer spaceRoot");
                visualRound.gameObject.SetActive(false);
            }
        }

        // Caller owns operation IDs, replicated WeaponAction/ActionEnds,
        // normalized server timeline, definitive ACK/rejection and deduplication.
        // Local input alone must never call this as an accepted game action.
        public void SampleNormalized(string clipName, float normalizedTime)
        {
            ClipData selected = FindClip(clipName);
            if (selected.samples == null || selected.samples.Length < 2) throw new InvalidOperationException("Empty M700 clip");
            IsBlendingBack = false;
            Apply(selected, Mathf.Clamp01(normalizedTime) * selected.duration);
        }

        // Exact closed-bind hands with the requested real bolt rest. The state
        // is supplied by the game; this method neither infers nor changes it.
        public void SetRest(bool boltOpen)
        {
            IsBlendingBack = false;
            SampleData rest = boltOpen ? data.openRest : data.closedRest;
            ApplySamples(rest, rest, 0);
            if (visualRound != null) visualRound.gameObject.SetActive(false);
        }

        // Short cancellation/rejection blend to an authoritative rest. Hides
        // the temporary prop immediately; never commits/ejects gameplay ammo.
        public void StopBlendBack(bool boltOpen, float seconds = .16f)
        {
            blendFromPosition = new Vector3[bones.Length]; blendToPosition = new Vector3[bones.Length];
            blendFromRotation = new Quaternion[bones.Length]; blendToRotation = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) { blendFromPosition[i] = bones[i].localPosition; blendFromRotation[i] = bones[i].localRotation; }
            SetRest(boltOpen);
            for (int i = 0; i < bones.Length; i++)
            {
                blendToPosition[i] = bones[i].localPosition; blendToRotation[i] = bones[i].localRotation;
                bones[i].localPosition = blendFromPosition[i]; bones[i].localRotation = blendFromRotation[i];
            }
            blendOpen = boltOpen; blendElapsed = 0; blendDuration = Mathf.Max(.001f, seconds); IsBlendingBack = true;
        }

        public void TickBlendBack(float deltaSeconds)
        {
            if (!IsBlendingBack) return;
            blendElapsed += Mathf.Max(0, deltaSeconds);
            float t = Mathf.Clamp01(blendElapsed / blendDuration); t = t * t * (3 - 2 * t);
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].localPosition = Vector3.Lerp(blendFromPosition[i], blendToPosition[i], t);
                bones[i].localRotation = Quaternion.Slerp(blendFromRotation[i], blendToRotation[i], t);
            }
            if (blendElapsed >= blendDuration) SetRest(blendOpen);
        }

        ClipData FindClip(string name)
        {
            foreach (ClipData clip in data.clips) if (clip.name == name) return clip;
            throw new ArgumentException("Unknown M700 clip: " + name);
        }

        void Apply(ClipData clip, float time)
        {
            int last = clip.samples.Length - 1;
            int lower = 0;
            while (lower < last - 1 && clip.samples[lower + 1].t <= time) lower++;
            SampleData a = clip.samples[lower], b = clip.samples[Mathf.Min(lower + 1, last)];
            float weight = b.t > a.t ? Mathf.Clamp01((time - a.t) / (b.t - a.t)) : 0;
            ApplySamples(a, b, weight);
        }

        void ApplySamples(SampleData a, SampleData b, float weight)
        {
            if (a.delta.Length != bones.Length || b.delta.Length != bones.Length) throw new InvalidOperationException("M700 bone count mismatch");
            // Data order is parent-first, including each hand's finger chains.
            for (int i = 0; i < bones.Length; i++)
            {
                float[] x = a.delta[i].pq, y = b.delta[i].pq;
                Vector3 position = Vector3.Lerp(new Vector3(x[0], x[1], x[2]), new Vector3(y[0], y[1], y[2]), weight);
                Quaternion rotation = Quaternion.Slerp(new Quaternion(x[3], x[4], x[5], x[6]), new Quaternion(y[3], y[4], y[5], y[6]), weight);
                Matrix4x4 desiredWrapper = Matrix4x4.TRS(position, rotation, Vector3.one) * bind[i];
                Matrix4x4 parentWrapper = wrapper.worldToLocalMatrix * bones[i].parent.localToWorldMatrix;
                Matrix4x4 local = parentWrapper.inverse * desiredWrapper;
                bones[i].localPosition = local.GetColumn(3);
                bones[i].localRotation = local.rotation;
                // Preserve the imported localScale exactly; no hand scaling.
            }
            if (visualRound != null)
            {
                RoundData round = weight < 1 ? a.round : b.round;
                visualRound.gameObject.SetActive(round.visible);
                visualRound.localPosition = Vector3.Lerp(ReadPosition(a.round.position), ReadPosition(b.round.position), weight);
                // Current frozen data is identity for every round sample;
                // preserve the explicit XYZW contract for future nonidentity.
                visualRound.localRotation = Quaternion.Slerp(ReadRotation(a.round.rotation), ReadRotation(b.round.rotation), weight);
            }
        }

        static Vector3 ReadPosition(float[] p) => new Vector3(p[0], p[1], p[2]);
        static Quaternion ReadRotation(float[] q)
        {
            if (q == null || q.Length != 4) throw new InvalidOperationException("Round rotation must contain XYZW");
            Quaternion rotation = new Quaternion(q[0], q[1], q[2], q[3]);
            if (q[0]*q[0] + q[1]*q[1] + q[2]*q[2] + q[3]*q[3] < .000000000001f)
                throw new InvalidOperationException("Round rotation must be nonzero");
            return rotation.normalized;
        }
    }
}
