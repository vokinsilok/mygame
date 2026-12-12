using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace DevGame.V01.Presentation
{
    /// <summary>Локальная проекция трёх клипов и двух опор. Не пишет actor/root и не сканирует mesh.</summary>
    public sealed class ForwardR7TraceDriver : IDisposable
    {
        public const float MaximumCorrection = .12f;
        private readonly PlayableGraph graph;
        private readonly AnimationMixerPlayable mixer;
        private readonly AnimationClipPlayable idle, jog, run;
        private readonly Leg[] legs = new Leg[2];
        private readonly int groundMask;
        private double phase, idleTime;
        private readonly Transform[] poseBones;
        private readonly Transform pelvis;
        private readonly Vector3[] stopPositions;
        private readonly Quaternion[] stopRotations;
        private bool evaluated, stopping;
        private float stopSeconds, stopJog, stopRun;
        private int supportSide;
        public string Transition => stopping ? stopSeconds >= .8f ? "NaturalIdle" : stopSeconds < .4f ? "PlaceFreeFoot" : "SettleSupport" : "Locomotion";
        public float StopSeconds => stopSeconds;
        public float MaximumRequestedCorrection { get; private set; }
        public float MaximumAppliedCorrection { get; private set; }
        public float MaximumReachError { get; private set; }
        public ForwardBlendFrame Frame { get; private set; }
        public Action<object> Trace;
        private sealed class Leg
        {
            public Transform hip, knee, foot;
            public ForwardLegDefinition definition;
            public bool locked, groundValid;
            public Vector3 worldLock, groundPoint, groundNormal, samplePosition;
            public float cacheSeconds, stopEnvelope;
            public bool stopSupport;
            public int traceSide, tracePass; public object traceSource; public Vector3 plannedTarget;
        }
        public ForwardR7TraceDriver(Animator animator, ForwardPoseDefinition definition)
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
            pelvis = legs[0].hip.parent;
            if (pelvis != legs[1].hip.parent || pelvis == animator.transform) throw new ArgumentException("CHAR_R6_PELVIS_REQUIRED");
            poseBones = animator.GetComponentsInChildren<Transform>();
            stopPositions = new Vector3[poseBones.Length]; stopRotations = new Quaternion[poseBones.Length];
            animator.runtimeAnimatorController = null; animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; animator.enabled = true;
            graph = PlayableGraph.Create("Forward presentation r6"); graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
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
            phase = 0; idleTime = 0; evaluated = false; stopping = false; stopSeconds = 0;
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
        public void Evaluate(float speed, float dt) => Evaluate(speed, speed, Vector3.zero, dt);
        public void Evaluate(float rawSpeed, float speed, Vector3 displacement, float dt)
        {
            if (!float.IsFinite(rawSpeed) || rawSpeed < 0 || !float.IsFinite(displacement.x) || !float.IsFinite(displacement.z)) throw new ArgumentOutOfRangeException(nameof(rawSpeed));
            if (!float.IsFinite(speed) || speed < 0 || speed > 6.6001f || !float.IsFinite(dt) || dt < 0 || dt > .25f) throw new ArgumentOutOfRangeException(nameof(speed));
            if (!stopping && evaluated && rawSpeed <= .001f && Frame.Speed > .001f) BeginStop();
            if (stopping && rawSpeed > .001f) { stopping = false; for (int i = 0; i < 2; i++) legs[i].locked = false; }
            if (stopping) { EvaluateStop(speed, dt); return; }
            evaluated = true;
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
                PrepareTrace(l, side, requested);
                Apply(l, requested, Vector3.zero, out var applied);
                float low = SolePlaneDistance(side);
                if (l.groundValid && low < 0) requested += l.groundNormal * -low;
                Apply(l, requested, applied, out _);
            }
        }
        private void BeginStop()
        {
            stopping = true; stopSeconds = 0; stopJog = Frame.JogWeight; stopRun = Frame.RunWeight; supportSide = legs[0].locked ? 0 : legs[1].locked ? 1 : -1;
            for (int i = 0; i < poseBones.Length; i++) { stopPositions[i] = poseBones[i].localPosition; stopRotations[i] = poseBones[i].localRotation; }
            for (int side = 0; side < 2; side++)
            {
                var l = legs[side]; l.stopSupport = l.locked;
                float lp = Mathf.Repeat((float)phase + side * .5f, 1), stance = Frame.RunWeight > 0 ? 1f / 6 : .28f;
                l.stopEnvelope = l.locked ? Mathf.SmoothStep(0, 1, Mathf.Min(lp, stance - lp) / .025f) : 0;
            }
        }
        private void EvaluateStop(float speed, float dt)
        {
            stopSeconds += dt; idleTime = (idleTime + dt) % 4;
            idle.SetTime(idleTime); mixer.SetInputWeight(0, 1); mixer.SetInputWeight(1, 0); mixer.SetInputWeight(2, 0); graph.Evaluate(0);
            // Сохраняем всю выходящую смешанную позу, затем отдельно ставим свободную ногу и переносим опору.
            float body = Mathf.SmoothStep(0, 1, stopSeconds / .8f);
            for (int i = 0; i < poseBones.Length; i++)
            {
                float blend = body;
                for (int side = 0; side < 2; side++)
                {
                    var l = legs[side];
                    if (poseBones[i] == l.hip || poseBones[i] == l.knee || poseBones[i] == l.foot)
                        blend = Mathf.SmoothStep(0, 1, (stopSeconds - (l.stopSupport ? .4f : 0)) / .4f);
                }
                poseBones[i].localPosition = Vector3.Lerp(stopPositions[i], poseBones[i].localPosition, blend);
                poseBones[i].localRotation = Quaternion.Slerp(stopRotations[i], poseBones[i].localRotation, blend);
            }
            // Мягкое приседание даёт запас длины ног при постановке из воздушной фазы и на склоне.
            // Меняется только визуальный pelvis: authority/root остаётся неподвижным.
            pelvis.position -= Vector3.up * (.028f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(stopSeconds / .8f)));
            MaximumRequestedCorrection = 0; MaximumAppliedCorrection = 0; MaximumReachError = 0;
            for (int side = 0; side < 2; side++)
            {
                var l = legs[side]; var proxy = Contact(side);
                l.groundValid = Physics.Raycast(proxy + Vector3.up * .35f, Vector3.down, out var hit, .9f, groundMask, QueryTriggerInteraction.Ignore);
                if (l.groundValid) { l.groundPoint = hit.point; l.groundNormal = hit.normal; }
                // Исходную опору освобождаем только после постановки другой ноги, а не по затухающему весу gait.
                bool shouldLock = l.stopSupport ? stopSeconds < .4f : stopSeconds >= .4f;
                if (supportSide < 0) shouldLock = stopSeconds >= .4f;
                if (stopSeconds >= .8f) shouldLock = true;
                if (shouldLock && !l.locked && l.groundValid) l.worldLock = proxy - l.groundNormal * Vector3.Dot(proxy - l.groundPoint, l.groundNormal);
                l.locked = shouldLock && l.groundValid;
                float envelope = l.stopSupport ? Mathf.Lerp(l.stopEnvelope, 1, Mathf.Clamp01(stopSeconds / .04f)) : 1;
                Vector3 requested = l.locked ? (l.worldLock - proxy) * envelope : Vector3.zero;
                PrepareTrace(l, side, requested);
                Apply(l, requested, Vector3.zero, out var applied);
                float low = SolePlaneDistance(side); if (l.groundValid && low < 0) requested += l.groundNormal * -low;
                Apply(l, requested, applied, out _);
            }
            Frame = new ForwardBlendFrame(stopSeconds >= .8f ? PresentationMode.Idle : PresentationMode.ForwardBlend, speed, body, (1 - body) * stopJog, (1 - body) * stopRun, (float)phase, 1);
            // После постановки обеих ног natural Idle продолжает собственный clock и обычную ground correction.
            // Обе опоры сохраняются и во время natural Idle до реального возобновления движения.
        }
        private static object V(Vector3 p) => new { x=p.x,y=p.y,z=p.z };
        private void PrepareTrace(Leg l, int side, Vector3 requested)
        {
            if (Trace == null) return;
            l.traceSide=side; l.tracePass=0;
            Vector3 p=l.foot.position, h=l.hip.position, k=l.knee.position;
            float a=Vector3.Distance(h,k),b=Vector3.Distance(k,p);
            Vector3 first=Vector3.ClampMagnitude(requested,MaximumCorrection);
            float low=SolePlaneDistance(side), predictedLow=low+Vector3.Dot(first,l.groundNormal);
            float lift=l.groundValid?Mathf.Max(0,-predictedLow):0;
            Vector3 finalRequested=requested+l.groundNormal*lift,finalApplied=Vector3.ClampMagnitude(finalRequested,MaximumCorrection);
            l.plannedTarget=p+finalApplied;
            float raw=Vector3.Distance(h,l.plannedTarget),lower=Mathf.Abs(a-b)+1e-5f,upper=a+b-1e-5f;
            int soleIndex=0; float soleMinimum=float.PositiveInfinity;
            for(int j=0;j<l.definition.soleLocal.Length;j++){float v=Vector3.Dot(l.foot.TransformPoint(l.definition.soleLocal[j])-l.groundPoint,l.groundNormal);if(v<soleMinimum){soleMinimum=v;soleIndex=j;}}
            var q=l.foot.rotation;
            l.traceSource=new { hip=V(h),knee=V(k),ankle=V(p),a,b,rotation=new{x=q.x,y=q.y,z=q.z,w=q.w},scale=V(l.foot.lossyScale),basisX=V(l.foot.TransformVector(Vector3.right)),basisY=V(l.foot.TransformVector(Vector3.up)),basisZ=V(l.foot.TransformVector(Vector3.forward)),pelvis=V(pelvis.position),settle=.028f*Mathf.Sin(Mathf.PI*Mathf.Clamp01(stopSeconds/.8f)),locked=l.locked,stopSupport=l.stopSupport,stopEnvelope=l.stopEnvelope,contact=V(Contact(side)),contactOffset=V(Contact(side)-p),soleCount=l.definition.soleLocal.Length,soleMinimumIndex=soleIndex,soleMinimumLocal=V(l.definition.soleLocal[soleIndex]),soleMinimumOffset=V(l.foot.TransformPoint(l.definition.soleLocal[soleIndex])-p),anchor=V(l.worldLock),ground=V(l.groundPoint),normal=V(l.groundNormal),groundValid=l.groundValid,soleLow=low,firstTarget=V(p+first),predictedLow,lift,finalRequested=V(finalRequested),finalApplied=V(finalApplied),finalTarget=V(l.plannedTarget),rawFinalDistance=raw,lowerReach=lower,upperReach=upper,finalReachExcess=Mathf.Max(0,Mathf.Max(raw-upper,lower-raw)) };
        }
        private void Apply(Leg l, Vector3 requested, Vector3 previousApplied, out Vector3 applied)
        {
            MaximumRequestedCorrection = Mathf.Max(MaximumRequestedCorrection, requested.magnitude);
            applied = Vector3.ClampMagnitude(requested, MaximumCorrection);
            MaximumAppliedCorrection = Mathf.Max(MaximumAppliedCorrection, applied.magnitude);
            Vector3 target = l.foot.position + applied - previousApplied; Quaternion rotation = l.foot.rotation;
            float a = Vector3.Distance(l.hip.position, l.knee.position), b = Vector3.Distance(l.knee.position, l.foot.position), raw = Vector3.Distance(l.hip.position, target);
            Solve(l.hip, l.knee, l.foot, target); l.foot.rotation = rotation;
            if (Trace != null) Trace(new { side = l.traceSide, pass = ++l.tracePass, source = l.traceSource, requested = V(requested), applied = V(applied), previousApplied = V(previousApplied), target = V(target), rawDistance = raw, clampedDistance = Mathf.Clamp(raw, Mathf.Abs(a-b)+1e-5f,a+b-1e-5f), a, b, hip = V(l.hip.position), knee = V(l.knee.position), ankle = V(l.foot.position), aAfter = Vector3.Distance(l.hip.position,l.knee.position), bAfter = Vector3.Distance(l.knee.position,l.foot.position), residual = V(l.foot.position-target), residualNorm = Vector3.Distance(l.foot.position,target), finalTargetResidual = V(l.foot.position-l.plannedTarget), finalTargetResidualNorm = Vector3.Distance(l.foot.position,l.plannedTarget), soleLow = SolePlaneDistance(l.traceSide), contact = V(Contact(l.traceSide)) });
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
