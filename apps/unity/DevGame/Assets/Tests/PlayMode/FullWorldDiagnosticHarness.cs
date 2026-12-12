#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DevGame.Prototype;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace DevGame.QA
{
    // Переносы готовят отдельные пробы; каждый проверяемый проход выполняет настоящий CC.
    public sealed class FullWorldDiagnosticHarness : MonoBehaviour
    {
        [Serializable] public sealed class ProbeResult
        {
            public string id, status = "running", failure, startSupport, endSupport;
            public Vector3 sourceStart, sourceEnd, initialPosition, finalPosition;
            public int steps, groundedSteps, hits, sideCollisions, seamCrossings, maximumUngroundedSteps;
            public int maxLoaded, maxPending, maxFailed, sceneLoads, sceneUnloads;
            public float walkedMetres, maximumVerticalStep, maximumDeviation, wallSeconds;
            public long peakAllocatedBytes;
            public bool requiresSeam;
        }

        [Serializable] public sealed class Report
        {
            public string utc, unityVersion, status = "running", setupFailure;
            public string mode = "13 отдельных двусторонних проб; 16 CC substeps/frame, dt=0.05; не FPS/loadtest";
            public int catalogTileCount, loadRadius, unloadRadius, maxConcurrent;
            public List<ProbeResult> probes = new List<ProbeResult>();
            public bool shutdownComplete;
            public int shutdownLoaded, shutdownPending, shutdownFailed;
        }

        private sealed class Probe
        {
            public string id;
            public Vector2 from, to;
            public bool seam;
            public Probe(string id, float x1, float z1, float x2, float z2, bool seam)
            { this.id = id; from = new Vector2(x1, z1); to = new Vector2(x2, z2); this.seam = seam; }
        }

        private const float Step = .05f, Speed = 3;
        private readonly Report report = new Report();
        private DiagnosticWalker walker;
        private ChunkSceneStreamer streamer;
        private ChunkCatalog catalog;
        private ProbeResult active;
        private string output;
        private bool priorInput;

        public static void StartDiagnostics()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("MAP006_QA_PLAYMODE_REQUIRED");
            if (FindFirstObjectByType<FullWorldDiagnosticHarness>() != null ||
                FindFirstObjectByType<BlockoutDiagnosticHarness>() != null || FindFirstObjectByType<TerrainEntranceHarness>() != null)
                throw new InvalidOperationException("MAP006_QA_DIAGNOSTICS_ALREADY_RUNNING");
            new GameObject("MAP006 Independent full-world QA").AddComponent<FullWorldDiagnosticHarness>();
        }

        private IEnumerator Start()
        {
            output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../../work/qa-map006"));
            Directory.CreateDirectory(output);
            report.utc = DateTime.UtcNow.ToString("O"); report.unityVersion = Application.unityVersion;
            walker = FindFirstObjectByType<DiagnosticWalker>(); streamer = FindFirstObjectByType<ChunkSceneStreamer>();
            if (walker == null || streamer == null || streamer.catalogAsset == null) { FailSetup("MAP006_QA_RUNTIME_MISSING"); yield break; }
            catalog = JsonUtility.FromJson<ChunkCatalog>(streamer.catalogAsset.text);
            if (catalog == null || catalog.tiles == null || catalog.tiles.Length != 1681)
            { FailSetup("MAP006_QA_FULL_CATALOG_REQUIRED"); yield break; }
            report.catalogTileCount = catalog.tiles.Length; report.loadRadius = streamer.loadRadius;
            report.unloadRadius = streamer.unloadRadius; report.maxConcurrent = streamer.maxConcurrent;
            if (report.loadRadius != 1 || report.unloadRadius != 2 || report.maxConcurrent != 1)
            { FailSetup("MAP006_QA_STREAM_CONFIGURATION"); yield break; }
            priorInput = walker.acceptPlayerInput; walker.acceptPlayerInput = false;
            SceneManager.sceneLoaded += OnSceneLoaded; SceneManager.sceneUnloaded += OnSceneUnloaded;
            var probes = new[] {
                new Probe("centre", 9990, 10240, 10010, 10240, true),
                new Probe("west", 30, 9990, 30, 10010, true),
                new Probe("east", 20440, 9990, 20440, 10010, true),
                new Probe("south", 9990, 30, 10010, 30, true),
                new Probe("north", 9990, 20440, 10010, 20440, true),
                new Probe("southwest-corner", 20, 30, 40, 30, false),
                new Probe("southeast-corner", 20430, 30, 20450, 30, false),
                new Probe("northwest-corner", 20, 20440, 40, 20440, false),
                new Probe("northeast-corner", 20430, 20440, 20450, 20440, false),
                new Probe("partial-east", 19990, 10240, 20010, 10240, true),
                new Probe("partial-north", 10240, 19990, 10240, 20010, true),
                new Probe("partial-northeast-x", 19990, 20440, 20010, 20440, true),
                new Probe("partial-northeast-z", 20440, 19990, 20440, 20010, true)
            };
            foreach (Probe probe in probes) { yield return WalkProbe(probe); Write(); }
            active = null;
            streamer.BeginShutdown();
            float deadline = Time.realtimeSinceStartup + 90;
            while (!streamer.IsShutdownComplete && Time.realtimeSinceStartup < deadline) yield return null;
            report.shutdownComplete = streamer.IsShutdownComplete;
            report.shutdownLoaded = streamer.LoadedCount; report.shutdownPending = streamer.PendingCount; report.shutdownFailed = streamer.FailedCount;
            report.status = report.probes.Count == probes.Length && report.shutdownComplete && report.shutdownLoaded == 0 &&
                report.shutdownPending == 0 && report.shutdownFailed == 0 ? "passed" : "failed";
            foreach (ProbeResult probe in report.probes) if (probe.status != "passed") report.status = "failed";
            walker.acceptPlayerInput = priorInput;
            Write(); File.WriteAllText(Path.Combine(output, "full-world-complete.txt"), "MAP006_QA_COMPLETE " + report.status);
            Debug.Log("MAP006_QA_COMPLETE " + report.status);
        }

        private IEnumerator WalkProbe(Probe probe)
        {
            float started = Time.realtimeSinceStartup;
            var result = new ProbeResult { id = probe.id, requiresSeam = probe.seam,
                sourceStart = new Vector3(probe.from.x, 0, probe.from.y), sourceEnd = new Vector3(probe.to.x, 0, probe.to.y) };
            report.probes.Add(result); active = result;
            var controller = walker.GetComponent<CharacterController>();
            controller.enabled = false;
            Vector3 start = catalog.ToLocal(result.sourceStart);
            walker.transform.position = start + Vector3.up * 1000;
            Physics.SyncTransforms(); yield return null;
            Vector2Int expectedChunk = catalog.SourceChunk(start);
            float deadline = Time.realtimeSinceStartup + 90;
            while ((streamer.CurrentSourceChunk != expectedChunk || !streamer.IsTargetChunkLoaded || streamer.PendingCount != 0) &&
                Time.realtimeSinceStartup < deadline)
            { Observe(result); yield return null; }
            Observe(result); Physics.SyncTransforms();
            if (streamer.CurrentSourceChunk != expectedChunk || !streamer.IsTargetChunkLoaded || streamer.PendingCount != 0)
                result.failure = "start_chunk_timeout";
            if (result.failure == null)
            {
                if (!TerrainSupport(walker.transform.position, 2000, out RaycastHit support)) result.failure = "start_terrain_missing";
                else { result.startSupport = support.collider.name; walker.transform.position = support.point + Vector3.up * 3; }
            }
            result.initialPosition = walker.transform.position;
            Physics.SyncTransforms(); controller.enabled = true;
            int settle = 0;
            while (result.failure == null && (settle == 0 || !walker.IsGrounded) && settle < 400)
            {
                for (int i = 0; i < 16 && (settle == 0 || !walker.IsGrounded) && settle < 400; i++)
                { walker.MoveForDiagnostics(Vector3.zero, Step); settle++; }
                Observe(result); yield return null;
            }
            if (result.failure == null && !walker.IsGrounded) result.failure = "start_not_grounded";
            yield return WalkLeg(result, catalog.ToLocal(result.sourceEnd));
            yield return WalkLeg(result, start);
            result.finalPosition = walker.transform.position;
            if (result.failure == null)
            {
                if (!TerrainSupport(result.finalPosition + Vector3.up * .6f, 1.5f, out RaycastHit support)) result.failure = "final_terrain_support_missing";
                else result.endSupport = support.collider.name;
                if (result.steps == 0 || result.groundedSteps == 0 || result.hits == 0 || result.walkedMetres < 39)
                    result.failure = "cc_evidence_missing";
                if (probe.seam && result.seamCrossings < 2) result.failure = "bidirectional_seam_not_crossed";
            }
            result.status = result.failure == null ? "passed" : "failed";
            result.wallSeconds = Time.realtimeSinceStartup - started;
            Debug.Log("MAP006_QA_PROBE " + JsonUtility.ToJson(result));
        }

        private IEnumerator WalkLeg(ProbeResult result, Vector3 target)
        {
            Vector3 origin = walker.transform.position;
            int stalled = 0, ungrounded = 0, steps = 0;
            float deadline = Time.realtimeSinceStartup + 120;
            while (result.failure == null)
            {
                Vector3 remaining = target - walker.transform.position; remaining.y = 0;
                if (remaining.magnitude <= .08f) break;
                if (steps >= 4000 || Time.realtimeSinceStartup >= deadline) { result.failure = "leg_deadline"; break; }
                for (int i = 0; i < 16; i++)
                {
                    Vector3 delta = target - walker.transform.position; delta.y = 0;
                    if (delta.magnitude <= .08f) break;
                    if (!streamer.IsTargetChunkLoaded) break;
                    Vector3 before = walker.transform.position;
                    Vector2Int previousChunk = catalog.SourceChunk(before);
                    CollisionFlags flags = walker.MoveForDiagnostics(delta.normalized * Mathf.Min(Speed, delta.magnitude / Step), Step);
                    Vector3 after = walker.transform.position;
                    result.steps++; steps++; result.hits += walker.LastHitCount;
                    if ((flags & CollisionFlags.Sides) != 0) result.sideCollisions++;
                    float moved = new Vector2(after.x - before.x, after.z - before.z).magnitude;
                    result.walkedMetres += moved;
                    result.maximumVerticalStep = Mathf.Max(result.maximumVerticalStep, Mathf.Abs(after.y - before.y));
                    if (walker.IsGrounded) { result.groundedSteps++; ungrounded = 0; } else ungrounded++;
                    result.maximumUngroundedSteps = Mathf.Max(result.maximumUngroundedSteps, ungrounded);
                    stalled = moved < .005f ? stalled + 1 : 0;
                    Vector3 a = origin, b = target; a.y = after.y; b.y = after.y;
                    Vector3 span = b - a;
                    float fraction = span.sqrMagnitude > 0 ? Mathf.Clamp01(Vector3.Dot(after - a, span) / span.sqrMagnitude) : 0;
                    float deviation = Vector3.Distance(after, a + span * fraction);
                    result.maximumDeviation = Mathf.Max(result.maximumDeviation, deviation);
                    if (stalled > 40) result.failure = "controller_stuck";
                    else if (ungrounded > 20) result.failure = "support_lost";
                    else if (deviation > 2) result.failure = "route_deviation";
                    else if (!float.IsFinite(after.x) || !float.IsFinite(after.y) || !float.IsFinite(after.z)) result.failure = "position_nonfinite";
                    Vector2Int nextChunk = catalog.SourceChunk(after);
                    if (nextChunk != previousChunk) result.seamCrossings++;
                    Observe(result);
                    if (result.failure != null || nextChunk != previousChunk) break;
                }
                Observe(result); yield return null;
            }
        }

        private void Observe(ProbeResult result)
        {
            result.maxLoaded = Mathf.Max(result.maxLoaded, streamer.LoadedCount);
            result.maxPending = Mathf.Max(result.maxPending, streamer.PendingCount);
            result.maxFailed = Mathf.Max(result.maxFailed, streamer.FailedCount);
            result.peakAllocatedBytes = Math.Max(result.peakAllocatedBytes, Profiler.GetTotalAllocatedMemoryLong());
            if (streamer.LoadedCount > 26 || streamer.PendingCount > 1) result.failure = "stream_bound_exceeded";
            else if (streamer.FailedCount != 0) result.failure = "stream_failed";
        }

        private static bool TerrainSupport(Vector3 position, float distance, out RaycastHit hit)
        {
            if (!Physics.Raycast(position, Vector3.down, out hit, distance)) return false;
            return hit.collider is MeshCollider mesh && mesh.sharedMesh != null && mesh.sharedMesh.name.StartsWith("Terrain_", StringComparison.Ordinal);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) { if (active != null && scene.name.StartsWith("Chunk_", StringComparison.Ordinal)) active.sceneLoads++; }
        private void OnSceneUnloaded(Scene scene) { if (active != null && scene.name.StartsWith("Chunk_", StringComparison.Ordinal)) active.sceneUnloads++; }
        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded; SceneManager.sceneUnloaded -= OnSceneUnloaded;
            if (walker != null) walker.acceptPlayerInput = priorInput;
        }
        private void FailSetup(string code)
        {
            report.status = "failed"; report.setupFailure = code; Write();
            File.WriteAllText(Path.Combine(output, "full-world-complete.txt"), code); Debug.LogError(code);
        }
        private void Write() => File.WriteAllText(Path.Combine(output, "full-world-report.json"), JsonUtility.ToJson(report, true));
    }
}
#endif
