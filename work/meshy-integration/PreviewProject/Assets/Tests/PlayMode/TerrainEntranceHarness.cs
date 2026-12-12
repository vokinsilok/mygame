#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DevGame.Prototype;
using UnityEngine;

namespace DevGame.QA
{
    // Проверка входов использует тот же контроллер и коллизии, что диагностический пешеход.
    public sealed class TerrainEntranceHarness : MonoBehaviour
    {
        [Serializable] private sealed class RampInput { public string name = ""; public Vector3 minimum = Vector3.zero, maximum = Vector3.zero; }
        [Serializable] private sealed class InputManifest { public string status = ""; public List<RampInput> ramps = new List<RampInput>(); }
        [Serializable] public sealed class EntranceResult
        {
            public string name, status = "running", failure, floorSupport, exitSupport;
            public int stepsIn, stepsOut, collisionHits, groundedSteps, sideCollisions, maximumUngroundedSteps;
            public float walkedMetres, maximumVerticalStep;
            public Vector3 initialPosition, floorPosition, exitPosition;
        }
        [Serializable] public sealed class Report
        {
            public string utc, unityVersion, status = "running", setupFailure;
            public List<EntranceResult> entrances = new List<EntranceResult>();
            public int finalLoaded, finalPending, finalFailed;
        }
        private const float Step = .05f, Speed = 2;
        private readonly Report report = new Report();
        private DiagnosticWalker walker;
        private ChunkSceneStreamer streamer;
        private string output;
        private bool priorInput;

        public static void StartDiagnostics()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("MAP005_QA_PLAY_REQUIRED");
            if (FindFirstObjectByType<TerrainEntranceHarness>() != null || FindFirstObjectByType<BlockoutDiagnosticHarness>() != null)
                throw new InvalidOperationException("MAP005_QA_DIAGNOSTICS_ALREADY_RUNNING");
            new GameObject("MAP005 Independent entrance QA").AddComponent<TerrainEntranceHarness>();
        }

        private IEnumerator Start()
        {
            output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../../work/qa-map005"));
            Directory.CreateDirectory(output);
            report.utc = DateTime.UtcNow.ToString("O"); report.unityVersion = Application.unityVersion;
            walker = FindFirstObjectByType<DiagnosticWalker>(); streamer = FindFirstObjectByType<ChunkSceneStreamer>();
            if (walker == null || streamer == null) { FinishFailure("MAP005_QA_PLAYER_MISSING"); yield break; }
            string manifestPath = Path.Combine(output, "unity-terrain-manifest.json");
            if (!File.Exists(manifestPath)) { FinishFailure("MAP005_QA_SNAPSHOT_MISSING"); yield break; }
            var manifest = JsonUtility.FromJson<InputManifest>(File.ReadAllText(manifestPath));
            if (manifest == null || manifest.status != "passed" || manifest.ramps == null || manifest.ramps.Count != 5)
            { FinishFailure("MAP005_QA_SNAPSHOT_INVALID"); yield break; }
            priorInput = walker.acceptPlayerInput; walker.acceptPlayerInput = false;
            foreach (RampInput ramp in manifest.ramps) { yield return WalkEntrance(ramp); Write(); }
            report.status = "passed";
            foreach (EntranceResult result in report.entrances) if (result.status != "passed") report.status = "failed";
            report.finalLoaded = streamer.LoadedCount; report.finalPending = streamer.PendingCount; report.finalFailed = streamer.FailedCount;
            if (report.finalFailed != 0) report.status = "failed";
            walker.acceptPlayerInput = priorInput;
            Write(); File.WriteAllText(Path.Combine(output, "entrances-complete.txt"), "MAP005_QA_ENTRANCES_COMPLETE");
            Debug.Log("MAP005_QA_ENTRANCES " + report.status);
        }

        private IEnumerator WalkEntrance(RampInput ramp)
        {
            var result = new EntranceResult { name = ramp.name }; report.entrances.Add(result);
            var controller = walker.GetComponent<CharacterController>();
            float x = (ramp.minimum.x + ramp.maximum.x) / 2, outsideZ = ramp.minimum.z - 1, insideZ = ramp.maximum.z + 1;
            controller.enabled = false;
            // Единственный перенос — подготовка начала перед наружным краем конкретного входа.
            walker.transform.position = new Vector3(x, ramp.maximum.y + 3, outsideZ);
            result.initialPosition = walker.transform.position;
            Physics.SyncTransforms(); yield return null;
            float deadline = Time.realtimeSinceStartup + 90;
            while ((!streamer.IsTargetChunkLoaded || streamer.PendingCount != 0) && Time.realtimeSinceStartup < deadline) yield return null;
            Physics.SyncTransforms();
            controller.enabled = true;
            if (!streamer.IsTargetChunkLoaded || streamer.FailedCount != 0) result.failure = "target_chunk_unavailable";
            int settling = 0;
            while (result.failure == null && (settling == 0 || !walker.IsGrounded) && settling < 400)
            {
                for (int i = 0; i < 16 && (settling == 0 || !walker.IsGrounded) && settling < 400; i++)
                { walker.MoveForDiagnostics(Vector3.zero, Step); settling++; }
                yield return null;
            }
            if (!walker.IsGrounded && result.failure == null) result.failure = "initial_support_missing";
            yield return WalkLeg(result, x, insideZ, true);
            result.floorPosition = walker.transform.position;
            if (result.failure == null)
            {
                if (Support(out RaycastHit floor)) result.floorSupport = floor.collider.name;
                string prefix = ramp.name.Substring(0, ramp.name.LastIndexOf(" / ", StringComparison.Ordinal));
                if (result.floorSupport != prefix + " / пол") result.failure = "floor_not_reached";
            }
            yield return WalkLeg(result, x, outsideZ, false);
            result.exitPosition = walker.transform.position;
            if (result.failure == null)
            {
                if (Support(out RaycastHit outside)) result.exitSupport = outside.collider.name;
                else result.failure = "exit_support_missing";
            }
            if (result.failure == null && (result.stepsIn == 0 || result.stepsOut == 0 || result.groundedSteps == 0 || result.collisionHits == 0))
                result.failure = "collision_evidence_missing";
            result.status = result.failure == null ? "passed" : "failed";
            Debug.Log("MAP005_QA_ENTRANCE " + JsonUtility.ToJson(result));
        }

        private IEnumerator WalkLeg(EntranceResult result, float x, float targetZ, bool entering)
        {
            int stalled = 0, ungrounded = 0, steps = 0;
            float deadline = Time.realtimeSinceStartup + 120;
            while (result.failure == null && Mathf.Abs(targetZ - walker.transform.position.z) > .08f)
            {
                if (steps >= 4000 || Time.realtimeSinceStartup > deadline) { result.failure = "entrance_deadline"; break; }
                for (int substep = 0; substep < 16 && Mathf.Abs(targetZ - walker.transform.position.z) > .08f; substep++)
                {
                    Vector3 before = walker.transform.position;
                    float dz = targetZ - before.z;
                    CollisionFlags flags = walker.MoveForDiagnostics(new Vector3(0, 0, Mathf.Sign(dz) * Mathf.Min(Speed, Mathf.Abs(dz) / Step)), Step);
                    Vector3 after = walker.transform.position;
                    float moved = new Vector2(after.x - before.x, after.z - before.z).magnitude;
                    steps++; if (entering) result.stepsIn++; else result.stepsOut++;
                    result.walkedMetres += moved;
                    result.maximumVerticalStep = Mathf.Max(result.maximumVerticalStep, Mathf.Abs(after.y - before.y));
                    result.collisionHits += walker.LastHitCount;
                    if ((flags & CollisionFlags.Sides) != 0) result.sideCollisions++;
                    if (walker.IsGrounded) { result.groundedSteps++; ungrounded = 0; } else ungrounded++;
                    result.maximumUngroundedSteps = Mathf.Max(result.maximumUngroundedSteps, ungrounded);
                    stalled = moved < .005f ? stalled + 1 : 0;
                    if (stalled > 40) result.failure = "controller_stuck";
                    else if (ungrounded > 20) result.failure = "support_lost";
                    else if (Mathf.Abs(after.x - x) > .5f) result.failure = "entrance_deviation";
                    else if (streamer.FailedCount != 0 || !streamer.IsTargetChunkLoaded) result.failure = "stream_failed";
                    if (result.failure != null) break;
                }
                yield return null;
            }
        }

        private bool Support(out RaycastHit hit) => Physics.Raycast(walker.transform.position + Vector3.up * .6f, Vector3.down, out hit, 1.5f);
        private void FinishFailure(string code)
        {
            report.status = "failed"; report.setupFailure = code; Write();
            File.WriteAllText(Path.Combine(output, "entrances-complete.txt"), code); Debug.LogError(code);
        }
        private void Write() => File.WriteAllText(Path.Combine(output, "entrances-report.json"), JsonUtility.ToJson(report, true));
    }
}
#endif
