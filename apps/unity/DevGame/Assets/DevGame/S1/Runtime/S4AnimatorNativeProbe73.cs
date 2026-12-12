using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text;
using DevGame.S1.Zone;
using DevGame.World.Population;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace DevGame.S1
{
    // Isolated diagnostic scene only. Never attaches to S1Game, spawns a NetworkObject, or opens a world.
    public sealed class S4AnimatorNativeProbe73 : MonoBehaviour
    {
        [Serializable] public sealed class Entry { public string Profile, ControllerAssetPath; public GameObject Prefab; }
        public Entry[] Entries;
        public string InputPinsSha256;
        readonly List<GameObject> owned = new List<GameObject>();
        readonly Stopwatch clock = new Stopwatch();
        JObject report; JArray roles; string output; bool finished;
        IReadOnlyDictionary<string, PopulationProfile> profiles;
        static string Error(Exception e) => e.GetType().Name + ": " + (e.Message ?? "").Replace('\n', ' ').Replace('\r', ' ').Substring(0, Math.Min((e.Message ?? "").Length, 240));
        static string Argument(string flag)
        { var a = Environment.GetCommandLineArgs(); var at = Enumerable.Range(0, a.Length).Where(i => a[i] == flag).ToArray(); if (at.Length != 1 || at[0] + 1 >= a.Length) throw new InvalidOperationException("ANIM73_EXPLICIT_PROOF_PATH"); return Path.GetFullPath(a[at[0] + 1]); }
        static bool Matches(S4PopulationReplica r, AnimatorControllerParameter[] parameters)
        {
            var required = new[] { Tuple.Create(r.BehaviourParameter, AnimatorControllerParameterType.Int), Tuple.Create(r.StageParameter, AnimatorControllerParameterType.Int), Tuple.Create(r.AttackKindParameter, AnimatorControllerParameterType.Int), Tuple.Create(r.HealthParameter, AnimatorControllerParameterType.Float), Tuple.Create(r.CarcassParameter, AnimatorControllerParameterType.Bool) };
            return parameters != null && required.All(t => !string.IsNullOrEmpty(t.Item1) && parameters.Count(p => p.name == t.Item1 && p.type == t.Item2) == 1);
        }
        static JArray Parameters(IEnumerable<AnimatorControllerParameter> p) => new JArray(p.Select(v => new JObject { { "name", v.name }, { "type", v.type.ToString() }, { "hash", v.nameHash } }));
        static JArray Clips(RuntimeAnimatorController c) => new JArray(c.animationClips.Distinct().Select(v => v == null ? new JObject { { "missingClipReference", true } } : new JObject { { "name", v.name }, { "seconds", v.length }, { "frameRate", v.frameRate }, { "legacy", v.legacy }, { "loop", v.isLooping } }));
        static JObject Point(Vector3 v) => new JObject { { "x", v.x }, { "y", v.y }, { "z", v.z } };
        public static JObject UnboundControllerMetadata(S4PopulationReplica r)
        {
            var graph = default(PlayableGraph); var row = new JObject();
            try
            {
                graph = PlayableGraph.Create("Anim73-unbound-controller-metadata");
                var playable = AnimatorControllerPlayable.Create(graph, r.Animation.runtimeAnimatorController);
                if (!playable.IsValid()) throw new InvalidOperationException("ANIM73_PLAYABLE_INVALID");
                int count = playable.GetParameterCount(); var p = new AnimatorControllerParameter[count]; for (int i = 0; i < count; i++) p[i] = playable.GetParameter(i);
                row["count"] = count; row["parameters"] = Parameters(p); row["requiredFivePresent"] = Matches(r, p); row["missingSentinelAbsent"] = p.All(v => v.name != "__anim73_never_authored__"); row["outputCount"] = graph.GetOutputCount(); row["played"] = false;
            }
            catch (Exception e) { row["error"] = Error(e); row["requiredFivePresent"] = false; }
            finally { if (graph.IsValid()) graph.Destroy(); row["graphDestroyed"] = !graph.IsValid(); }
            return row;
        }
        JObject Sample(Entry entry, GameObject root, string stage)
        {
            var row = new JObject { { "stage", stage }, { "frame", Time.frameCount }, { "elapsedSeconds", clock.Elapsed.TotalSeconds } };
            try
            {
                var replica = root.GetComponent<S4PopulationReplica>(); var a = replica.Animation;
                row["rootActiveSelf"] = root.activeSelf; row["rootActiveHierarchy"] = root.activeInHierarchy; row["animatorName"] = a.name; row["enabled"] = a.enabled; row["isInitialized"] = a.isInitialized; row["cullingMode"] = a.cullingMode.ToString(); row["applyRootMotion"] = a.applyRootMotion; row["controllerName"] = a.runtimeAnimatorController != null ? a.runtimeAnimatorController.name : null;
                row["parameterCountProperty"] = a.parameterCount; var p = a.parameters; row["parameterArrayCount"] = p?.Length ?? -1; row["parameters"] = p == null ? new JArray() : Parameters(p); row["requiredFivePresent"] = Matches(replica, p);
                row["runtimeClips"] = a.runtimeAnimatorController == null ? new JArray() : Clips(a.runtimeAnimatorController);
                row["deathClip"] = replica.DeathClip != null ? replica.DeathClip.name : null; row["deathSeconds"] = replica.DeathClip != null ? replica.DeathClip.length : 0;
                row["aimPivotPosition"] = replica.AimPivot != null ? Point(replica.AimPivot.position) : null;
                try { replica.ValidateContent(profiles[entry.Profile]); row["actualProductValidateContent"] = "ACCEPTED"; } catch (Exception e) { row["actualProductValidateContent"] = Error(e); }
            }
            catch (Exception e) { row["sampleError"] = Error(e); if (row["requiredFivePresent"] == null) row["requiredFivePresent"] = false; }
            return row;
        }
        JObject ExerciseInstance(S4PopulationReplica r)
        {
            var proof = new JObject(); var a = r.Animation;
            try
            {
                if (!a.isInitialized || !Matches(r, a.parameters)) { proof["skipped"] = "ACTUAL_INSTANCE_NOT_INITIALIZED_OR_MISSING_PARAMETERS"; return proof; }
                a.SetInteger(r.BehaviourParameter, (int)PopulationBehaviour.Rest); a.SetInteger(r.StageParameter, (int)PopulationAttackStage.None); a.SetInteger(r.AttackKindParameter, 0); a.SetFloat(r.HealthParameter, 100); a.SetBool(r.CarcassParameter, false); a.Update(0);
                proof["ordinarySettersAndUpdate0"] = true;
                a.Play(Animator.StringToHash("Death"), 0, 1); a.Update(0); var state = a.GetCurrentAnimatorStateInfo(0);
                proof["deathPlayAndUpdate0"] = true; proof["deathStateHash"] = state.shortNameHash; proof["deathNormalizedTime"] = state.normalizedTime; proof["deathStateObserved"] = state.shortNameHash == Animator.StringToHash("Death");
            }
            catch (Exception e) { proof["error"] = Error(e); }
            return proof;
        }
        IEnumerator Start()
        {
            clock.Start(); roles = new JArray();
#if UNITY_SERVER
            bool server = true;
#else
            bool server = false;
#endif
            report = new JObject { { "schema", "devgame-animation-native73-api-observation-v1" }, { "unityVersion", Application.unityVersion }, { "platform", Application.platform.ToString() }, { "unityServer", server }, { "inputPinsSha256", InputPinsSha256 }, { "roles", roles }, { "gamePass", false }, { "networkStarted", false }, { "worldOrDBOpened", false } };
            try
            {
                output = Argument("--anim73-proof"); if (!Path.IsPathRooted(output) || !Directory.Exists(Path.GetDirectoryName(output)) || File.Exists(output)) throw new IOException("ANIM73_PROOF_CREATE_ONLY");
                if (Entries == null || Entries.Length != 16 || Entries.Select(e => e.Profile).Distinct().Count() != 16 || Entries.Any(e => e.Prefab == null)) throw new InvalidOperationException("ANIM73_ACTUAL16_REQUIRED");
                profiles = ZonePopulationProfiles.Create();
            }
            catch (Exception e) { report["fatal"] = Error(e); Finish(false); }
            if (finished) yield break;
            foreach (var entry in Entries)
            {
                if (finished) yield break; var row = new JObject { { "profile", entry.Profile }, { "prefabName", entry.Prefab.name }, { "controllerAssetPath", entry.ControllerAssetPath } }; roles.Add(row);
                row["prefabAsset"] = Sample(entry, entry.Prefab, "prefab-asset");
                row["unboundPlayable"] = UnboundControllerMetadata(entry.Prefab.GetComponent<S4PopulationReplica>());
                row["prefabAssetAfterUnboundGraph"] = Sample(entry, entry.Prefab, "prefab-asset-after-unbound-graph-destroyed");
                GameObject instance = null;
                try
                {
                    instance = Instantiate(entry.Prefab, Vector3.zero, Quaternion.identity); owned.Add(instance); instance.name = "Anim73-owned-" + entry.Profile; instance.SetActive(true);
                    foreach (var c in instance.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                    foreach (var b in instance.GetComponentsInChildren<Rigidbody>(true)) { b.isKinematic = true; b.detectCollisions = false; b.useGravity = false; }
                    row["ownInstancePhysicsDisabledOnlyForProbe"] = true; row["instanceImmediate"] = Sample(entry, instance, "active-instance-immediate");
                }
                catch (Exception e) { row["instanceError"] = Error(e); }
                if (instance == null) continue;
                yield return null; if (finished) yield break;
                row["instanceOneFrame"] = Sample(entry, instance, "active-instance-after-one-frame");
                try { var a = instance.GetComponent<S4PopulationReplica>().Animation; a.Rebind(); a.Update(0); row["rebindAndUpdate0"] = true; } catch (Exception e) { row["rebindError"] = Error(e); }
                row["instanceRebound"] = Sample(entry, instance, "active-instance-after-rebind-update0"); row["instanceCosmeticAPI"] = ExerciseInstance(instance.GetComponent<S4PopulationReplica>());
                Destroy(instance); owned.Remove(instance); yield return null;
            }
            Finish(true);
        }
        void Update() { if (!finished && clock.IsRunning && clock.Elapsed.TotalSeconds >= 25) { report["fatal"] = "ANIM73_DEADLINE25_SECONDS"; Finish(false); } }
        void Finish(bool completed)
        {
            if (finished) return; finished = true; Cleanup();
            report["completed"] = completed; report["observedRoles"] = roles.Count; report["allUnboundGraphsHaveRequiredFive"] = roles.Count == 16 && roles.All(r => (bool?)r["unboundPlayable"]?["requiredFivePresent"] == true && (int?)r["unboundPlayable"]?["count"] == 5);
            report["allPrefabAssetsHaveRequiredFive"] = roles.Count == 16 && roles.All(r => (bool?)r["prefabAsset"]?["requiredFivePresent"] == true);
            report["allReboundInstancesHaveRequiredFive"] = roles.Count == 16 && roles.All(r => (bool?)r["instanceRebound"]?["requiredFivePresent"] == true); report["seconds"] = clock.Elapsed.TotalSeconds;
            int exit = completed ? 0 : 2;
            try { string text = report.ToString(Newtonsoft.Json.Formatting.Indented); if (Encoding.UTF8.GetByteCount(text) > 1048576) throw new IOException("ANIM73_PROOF_TOO_LARGE"); using var f = new FileStream(output, FileMode.CreateNew, FileAccess.Write); using var w = new StreamWriter(f, new UTF8Encoding(false)); w.Write(text); }
            catch (Exception e) { Debug.LogError("ANIM73_PROOF_WRITE_FAILED " + e.GetType().Name); exit = 3; }
            Debug.Log("ANIM73_FINISHED completed=" + completed + " roles=" + roles.Count + " graphFive=" + report["allUnboundGraphsHaveRequiredFive"] + " reboundFive=" + report["allReboundInstancesHaveRequiredFive"]); Application.Quit(exit);
        }
        void Cleanup() { foreach (var root in owned) if (root != null) Destroy(root); owned.Clear(); }
        void OnDestroy() { Cleanup(); }
    }
}
