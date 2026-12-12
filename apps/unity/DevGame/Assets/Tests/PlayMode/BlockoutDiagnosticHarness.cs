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
    public sealed class BlockoutDiagnosticHarness : MonoBehaviour
    {
        [Serializable] public sealed class RouteResult
        {
            public string id, status = "running", failure;
            public int steps, hits, sideCollisions, seamCrossings, maxLoaded, maxPending, maxFailed, frames, sceneLoads, sceneUnloads, groundedSteps;
            public Vector3 finalPosition, failedTarget, lastHitNormal;
            public float walkedMetres, maxDeviation, maxVerticalStep, simulatedSeconds, wallSeconds;
            public long peakAllocatedBytes;
        }
        [Serializable] public sealed class Report
        {
            public string utc, unityVersion, setupFailure, status = "running", mode = "16 bounded substeps/frame, dt=0.05; not realtime FPS";
            public List<RouteResult> routes = new List<RouteResult>();
            public bool shutdownComplete;
            public int shutdownLoaded, shutdownPending, shutdownFailed;
        }
        private const float Step = .05f, Speed = 5f;
        private DiagnosticWalker walker;
        private ChunkSceneStreamer streamer;
        private ChunkCatalog catalog;
        private readonly Report report = new Report();
        private string output;
        private RouteResult active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-map004QA") < 0) return;
            StartDiagnostics();
        }
        public static void StartDiagnostics()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("MAP_QA_PLAYMODE_REQUIRED");
            if (FindFirstObjectByType<BlockoutDiagnosticHarness>() != null) throw new InvalidOperationException("MAP_QA_ALREADY_RUNNING");
            new GameObject("MAP004 Independent QA").AddComponent<BlockoutDiagnosticHarness>();
        }
        private IEnumerator Start()
        {
            output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../../work/qa-map004"));
            Directory.CreateDirectory(output);
            report.utc = DateTime.UtcNow.ToString("O"); report.unityVersion = Application.unityVersion;
            float deadline = Time.realtimeSinceStartup + 60;
            while ((walker = FindFirstObjectByType<DiagnosticWalker>()) == null && Time.realtimeSinceStartup < deadline) yield return null;
            if (walker == null) { FailSetup("MAP_QA_NO_WALKER"); yield break; }
            walker.acceptPlayerInput = false;
            streamer = FindFirstObjectByType<ChunkSceneStreamer>();
            if (streamer == null || streamer.catalogAsset == null) { FailSetup("MAP_QA_NO_STREAMER"); yield break; }
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            catalog = JsonUtility.FromJson<ChunkCatalog>(streamer.catalogAsset.text);
            foreach (ChunkRoute route in catalog.routes)
            {
                if (route.id != "R1" && route.id != "R2" && route.id != "R3") continue;
                yield return Walk(route);
                Write();
            }
            active = null;
            streamer.BeginShutdown(); deadline = Time.realtimeSinceStartup + 60;
            while (!streamer.IsShutdownComplete && Time.realtimeSinceStartup < deadline) yield return null;
            report.shutdownComplete = streamer.IsShutdownComplete;
            report.shutdownLoaded = streamer.LoadedCount; report.shutdownPending = streamer.PendingCount; report.shutdownFailed = streamer.FailedCount;
            int loads = 0, unloads = 0; bool routesPassed = report.routes.Count == 3;
            foreach (var route in report.routes) { loads += route.sceneLoads; unloads += route.sceneUnloads; routesPassed &= route.status == "passed"; }
            report.status = routesPassed && loads > 0 && unloads > 0 && report.shutdownComplete && report.shutdownFailed == 0 ? "passed" : "failed";
            Write(); File.WriteAllText(Path.Combine(output, "complete.txt"), "MAP_QA_COMPLETE");
            Debug.Log("MAP_QA_COMPLETE " + JsonUtility.ToJson(report));
        }
        private IEnumerator Walk(ChunkRoute route)
        {
            var result = new RouteResult { id = route.id }; report.routes.Add(result); active = result;
            float started = Time.realtimeSinceStartup;
            var controller = walker.GetComponent<CharacterController>();
            controller.enabled = false;
            // Перенос разрешён только как подготовка начала отдельного маршрута.
            walker.transform.position = catalog.ToLocal(route.points[0]) + Vector3.up * 3;
            Physics.SyncTransforms(); yield return null;
            float deadline = Time.realtimeSinceStartup + 90;
            while ((!streamer.IsTargetChunkLoaded || streamer.PendingCount > 0) && Time.realtimeSinceStartup < deadline) yield return null;
            Physics.SyncTransforms();
            if (!Physics.Raycast(walker.transform.position + Vector3.up * 10, Vector3.down, out RaycastHit support, 30)) result.failure = "start_collision_missing";
            controller.enabled = true;
            if (!streamer.IsTargetChunkLoaded) { result.failure = "start_chunk_timeout"; }
            int settleSteps = 0;
            while (result.failure == null && (settleSteps == 0 || !walker.IsGrounded) && settleSteps < 200)
            {
                for (int i = 0; i < 16 && (settleSteps == 0 || !walker.IsGrounded) && settleSteps < 200; i++)
                { walker.MoveForDiagnostics(Vector3.zero, Step); settleSteps++; }
                yield return null;
            }
            if (!walker.IsGrounded && result.failure == null) result.failure = "start_not_grounded";
            int waypoint = 1, stalled = 0; Vector2Int priorChunk = streamer.CurrentSourceChunk;
            while (result.failure == null && waypoint < route.points.Length && result.steps < 120000)
            {
                result.frames++;
                if (Time.realtimeSinceStartup - started > 900) { result.failure = "route_wall_deadline"; break; }
                // Стример обновляет target один раз за кадр: ждём следующий кадр при смене чанка.
                for (int substep = 0; substep < 16 && waypoint < route.points.Length; substep++)
                {
                    Vector3 expected = catalog.ToLocal(route.points[waypoint]);
                    Vector3 delta = expected - walker.transform.position; delta.y = 0;
                    if (delta.magnitude < .3f) { waypoint++; continue; }
                    Vector3 before = walker.transform.position;
                    Vector2Int chunkBefore = catalog.SourceChunk(before);
                    if (!streamer.IsTargetChunkLoaded) break;
                    var flags = walker.MoveForDiagnostics(delta.normalized * Mathf.Min(Speed, delta.magnitude / Step), Step);
                    Vector3 after = walker.transform.position;
                    if (walker.IsGrounded) result.groundedSteps++;
                    result.finalPosition = after; result.failedTarget = expected; result.lastHitNormal = walker.LastHitNormal;
                    result.steps++; result.simulatedSeconds += Step; result.hits += walker.LastHitCount;
                    if ((flags & CollisionFlags.Sides) != 0) result.sideCollisions++;
                    float moved = new Vector2(after.x-before.x, after.z-before.z).magnitude;
                    result.walkedMetres += moved; result.maxVerticalStep = Mathf.Max(result.maxVerticalStep, Mathf.Abs(after.y-before.y));
                    stalled = moved < .01f ? stalled + 1 : 0;
                    Vector3 a = catalog.ToLocal(route.points[Mathf.Max(0, waypoint-1)]); Vector3 b = expected;
                    a.y = after.y; b.y = after.y;
                    Vector3 ab = b-a; float t = ab.sqrMagnitude > 0 ? Mathf.Clamp01(Vector3.Dot(after-a, ab)/ab.sqrMagnitude) : 0;
                    float deviation = Vector3.Distance(after, a+ab*t); result.maxDeviation = Mathf.Max(result.maxDeviation, deviation);
                    if (stalled > 100) result.failure = "controller_stuck";
                    if (after.y < expected.y - 8) result.failure = "fell_below_route";
                    if (deviation > Mathf.Max(route.width, 8)) result.failure = "route_deviation";
                    if (streamer.FailedCount > 0) result.failure = "stream_failed";
                    if (streamer.LoadedCount > 26 || streamer.PendingCount > 1) result.failure = "stream_bound_exceeded";
                    result.maxLoaded = Mathf.Max(result.maxLoaded, streamer.LoadedCount); result.maxPending = Mathf.Max(result.maxPending, streamer.PendingCount); result.maxFailed = Mathf.Max(result.maxFailed, streamer.FailedCount);
                    result.peakAllocatedBytes = Math.Max(result.peakAllocatedBytes, Profiler.GetTotalAllocatedMemoryLong());
                    Vector2Int chunkAfter = catalog.SourceChunk(after);
                    if (chunkAfter != priorChunk) { result.seamCrossings++; priorChunk = chunkAfter; }
                    if (result.failure != null || chunkAfter != chunkBefore) break;
                }
                yield return null;
            }
            if (waypoint < route.points.Length && result.failure == null) result.failure = "step_limit";
            if (result.failure == null && (result.steps == 0 || result.groundedSteps == 0 || result.hits == 0)) result.failure = "no_collision_evidence";
            result.status = result.failure == null ? "passed" : "failed"; result.wallSeconds = Time.realtimeSinceStartup-started;
            Debug.Log("MAP_QA_ROUTE " + JsonUtility.ToJson(result));
        }
        private void FailSetup(string code)
        {
            report.status = "failed"; report.setupFailure = code; Debug.LogError(code); Write();
            File.WriteAllText(Path.Combine(output, "complete.txt"), code);
        }
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) { if (active != null && scene.name.StartsWith("Chunk_")) active.sceneLoads++; }
        private void OnSceneUnloaded(Scene scene) { if (active != null && scene.name.StartsWith("Chunk_")) active.sceneUnloads++; }
        private void OnDestroy() { SceneManager.sceneLoaded -= OnSceneLoaded; SceneManager.sceneUnloaded -= OnSceneUnloaded; }
        private void Write() => File.WriteAllText(Path.Combine(output, "report.json"), JsonUtility.ToJson(report, true));
    }
}
#endif
