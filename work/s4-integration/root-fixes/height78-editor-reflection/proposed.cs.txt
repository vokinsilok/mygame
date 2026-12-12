using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Security.Cryptography;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S4.Editor
{
    // Только явное Editor measurement: без gameplay intents, сети, БД, scene/asset Save и фиктивной Ready.
    public static class S4VehicleIssueHeightComparison78
    {
        const string ScenePath = "Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity";
        const string SceneSha = "85ea558b915b3d781bb4cd5878f8b5d78c8ea32758cc492a48344d3254b2855f";
        const string Runtime = "Assets/DevGame/S4/OriginalWorld/original-002/Repairs/world-polish-077-r3/manifest-runtime.json";
        const string Full = "Assets/DevGame/S4/OriginalWorld/original-002/Repairs/world-polish-077-r3/manifest-navigable.json";
        const string GeometryHelper = "Assets/DevGame/S4/Editor/S4WorldPolishRepair77.cs";
        const string GeometryHelperSha = "24dca79763c4417378cdbbffa36c8fcafe87e76b7341f1ace8a6ac1641de744c";
        const string RuntimeSource = "Assets/DevGame/S1/Server/S4VehicleIntentsServer.cs";
        const string RuntimeSourceSha = "848fca8bd5e52df94d573866b23edf9f2555a432eb34a1956f07dd62f93776c2";
        const string Capability = "work/s4-integration/editor-physics-probe77/PROOF.json";
        const string CapabilitySha = "e08372763e492c855895bbf821262706f8de1009ed1ae3c86b9abc9f69c9a3ad";
        const string Output = "work/s4-integration/vehicle-issue-height78-editor-r1";
        static readonly string[] Ground = { "bicycle", "bus", "car", "motorcycle", "offroad", "quad", "truck" };
        static readonly string[] Stations = { "s4/zastava/garage", "s4/depot/garage", "s4/station/garage", "s4-flight-service" };
        static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
        static string Disk(string path) => path.StartsWith("Assets/", StringComparison.Ordinal) ? Path.Combine(Application.dataPath, path.Substring(7)) : Path.Combine(Repo, path);
        static void Need(bool value, string code) { if (!value) throw new InvalidDataException("S4_ISSUE_HEIGHT78_" + code); }
        static string Hash(string path) { using var sha = SHA256.Create(); using var file = File.OpenRead(Disk(path)); return string.Concat(sha.ComputeHash(file).Select(b => b.ToString("x2"))); }
        static JObject Vec(Vector3 value) => new JObject { ["x"] = value.x, ["y"] = value.y, ["z"] = value.z };
        static void Json(string file, JObject data)
        {
            using var stream = new FileStream(Path.Combine(Disk(Output), file), FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(stream); writer.WriteLine(data.ToString());
        }
        static void NetworkOff(Scene scene)
        {
            Need(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<NetworkManager>(true)).All(n => !n.IsListening && !n.IsServer && !n.IsClient), "NETWORK_MUST_REMAIN_OFF");
        }
        static MethodInfo ProposedMethod()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("DevGame.S1.Server.S1Dedicated", false)).SingleOrDefault(t => t != null);
            Need(type != null, "EXACT_SERVER_TYPE_MISSING");
            var method = type.GetMethod("TryS4LandIssueOrigin", BindingFlags.Static | BindingFlags.NonPublic);
            Need(method != null && method.ReturnType == typeof(bool) && method.GetParameters().Length == 6, "ACTUAL_PROPOSED_METHOD_MISSING"); return method;
        }
        static JObject Overlap(PhysicsScene physics, Vector3 center, Vector3 half, Quaternion rotation, Collider support)
        {
            var buffer = new Collider[128]; int count = physics.OverlapBox(center, half, buffer, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            return new JObject { ["countLowerBound"] = count, ["bufferCapacity"] = buffer.Length, ["countSaturated"] = count == buffer.Length, ["clear"] = count == 0,
                ["centerSupportColliderOverlapped"] = support != null && buffer.Take(count).Contains(support), ["colliderTypes"] = new JArray(buffer.Take(count).Select(c => c.GetType().Name).Distinct().OrderBy(n => n)) };
        }
        static JObject Compare(PhysicsScene physics, S4VehicleStation station, S4VehiclePrefab content, MethodInfo method)
        {
            var rotation = Quaternion.Euler(0, station.Position.Yaw, 0); var rows = new JArray();
            int oldSupported = 0, newSupported = 0, oldClear = 0, newClear = 0, oldSupportOverlaps = 0, newSupportOverlaps = 0;
            for (int ring = 0; ring < 4; ring++) for (int sector = 0; sector < 8; sector++)
            {
                float radians = sector * 45 * Mathf.Deg2Rad;
                var near = new Vector3(station.Position.X + Mathf.Sin(radians) * ring * 4, station.Position.Y, station.Position.Z + Mathf.Cos(radians) * ring * 4);
                var row = new JObject { ["ring"] = ring, ["sector"] = sector, ["near"] = Vec(near), ["yaw"] = station.Position.Yaw };
                bool centerSupported = physics.Raycast(near + Vector3.up * 5, Vector3.down, out var hit, 12, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.normal.y >= .9f;
                row["centerSupported"] = centerSupported;
                if (centerSupported)
                {
                    oldSupported++; row["centerSupport"] = Vec(hit.point); row["centerSupportNormal"] = Vec(hit.normal);
                    var origin = new Vector3(near.x, hit.point.y + .1f, near.z); var overlap = Overlap(physics, origin + Vector3.up * content.IssueCenterY, content.IssueHalfExtents, rotation, hit.collider);
                    row["old"] = new JObject { ["origin"] = Vec(origin), ["bottomRelativeToCenterSupport"] = origin.y + content.IssueCenterY - content.IssueHalfExtents.y - hit.point.y, ["overlap"] = overlap };
                    if ((bool)overlap["clear"]) oldClear++; if ((bool)overlap["centerSupportColliderOverlapped"]) oldSupportOverlaps++;
                }
                var corners = new JArray(); var heights = new List<float>(); if (centerSupported) heights.Add(hit.point.y);
                foreach (float x in new[] { -content.IssueHalfExtents.x, content.IssueHalfExtents.x }) foreach (float z in new[] { -content.IssueHalfExtents.z, content.IssueHalfExtents.z })
                {
                    Vector3 point = near + rotation * new Vector3(x, 0, z);
                    bool found = physics.Raycast(point + Vector3.up * 5, Vector3.down, out var corner, 12, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && corner.normal.y >= .9f;
                    var c = new JObject { ["supported"] = found }; if (found) { heights.Add(corner.point.y); c["point"] = Vec(corner.point); c["normal"] = Vec(corner.normal); } corners.Add(c);
                }
                row["corners"] = corners; if (heights.Count == 5) row["supportSpread"] = heights.Max() - heights.Min();
                object[] args = { physics, near, rotation, content.IssueHalfExtents, content.IssueCenterY, Vector3.zero };
                bool supported = (bool)method.Invoke(null, args); row["newSupported"] = supported;
                if (supported)
                {
                    newSupported++; Need(heights.Count == 5, "PROPOSED_SUPPORT_TRACE_MISMATCH"); var origin = (Vector3)args[5];
                    float clearance = origin.y + content.IssueCenterY - content.IssueHalfExtents.y - heights.Max(); Need(clearance >= .099f && clearance <= .101f, "PROPOSED_CLEARANCE");
                    var overlap = Overlap(physics, origin + Vector3.up * content.IssueCenterY, content.IssueHalfExtents, rotation, centerSupported ? hit.collider : null);
                    row["new"] = new JObject { ["origin"] = Vec(origin), ["bottomAboveHighestSupport"] = clearance, ["overlap"] = overlap };
                    if ((bool)overlap["clear"]) newClear++; if ((bool)overlap["centerSupportColliderOverlapped"]) newSupportOverlaps++;
                }
                rows.Add(row);
            }
            return new JObject { ["station"] = station.Id, ["model"] = content.ModelId, ["candidateCount"] = rows.Count, ["oldSupported"] = oldSupported, ["newSupported"] = newSupported,
                ["oldClear"] = oldClear, ["newClear"] = newClear, ["oldCenterSupportOverlapCandidates"] = oldSupportOverlaps, ["newCenterSupportOverlapCandidates"] = newSupportOverlaps,
                ["requiresReview"] = newClear == 0 || newClear < oldClear, ["candidates"] = rows };
        }
        public static void Run()
        {
            Need(Application.unityVersion == "6000.3.27f1" && !EditorApplication.isPlayingOrWillChangePlaymode && !Directory.Exists(Disk(Output)), "VERSION_PLAY_OR_CREATE_ONLY");
            var flags = Environment.GetCommandLineArgs(); Need(!flags.Contains("--s1-server") && !flags.Contains("--s1-client") && !flags.Contains("--s3-synthetic-driver"), "NO_GAMEPLAY_ENTRY");
            for (int i = 0; i < SceneManager.sceneCount; i++) { var s = SceneManager.GetSceneAt(i); Need(!s.isDirty && ((string.IsNullOrEmpty(s.path) && s.rootCount == 0) || s.path == ScenePath), "FOREIGN_OR_DIRTY_SCENE"); }
            Need(Hash(ScenePath) == SceneSha && Hash(GeometryHelper) == GeometryHelperSha && Hash(RuntimeSource) == RuntimeSourceSha && Hash(Capability) == CapabilitySha, "SOURCE_PINS");
            var capability = JObject.Parse(File.ReadAllText(Disk(Capability))); Need((bool)capability["isolatedQueriesConfirmed"] && (bool)capability["previewClosed"], "ACTUAL_PREVIEW_CAPABILITY");
            var runtime = JObject.Parse(File.ReadAllText(Disk(Runtime))); var full = JObject.Parse(File.ReadAllText(Disk(Full)));
            Need((string)runtime["EvidenceManifest"] == Full && Hash(Full) == (string)runtime["EvidenceManifestSha256"], "MANIFEST_FULL_LINK");
            var snapshot = new Dictionary<string, string>(); foreach (string path in new[] { ScenePath, ScenePath + ".meta", Runtime, Runtime + ".meta", Full, Full + ".meta", GeometryHelper, RuntimeSource }) snapshot.Add(path, Hash(path));
            var type = typeof(S4WorldPolishRepair77).GetNestedType("MeasurementWorld", BindingFlags.NonPublic);
            Need(type != null, "PINNED_PREVIEW_WORLD_MISSING"); var physicsProperty = type.GetProperty("Physics", BindingFlags.Public | BindingFlags.Instance); var sourcesField = type.GetField("Sources", BindingFlags.Public | BindingFlags.Instance);
            Need(physicsProperty != null && sourcesField != null, "PINNED_PREVIEW_WORLD_CONTRACT"); var method = ProposedMethod();
            Directory.CreateDirectory(Disk(Output)); var cases = new JArray(); var sources = new JArray();
            Scene main = default;
            try
            {
                main = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); NetworkOff(main);
                var content = main.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<S4VehicleContent>(true)).Single();
                var settings = content.CreateSettings(Guid.Parse("627b1fae-7420-4177-9128-3ad5e7bab657"));
                foreach (string id in Stations)
                {
                    var station = settings.Stations.Single(s => s.Id == id); var anchor = new Vector3(station.Position.X, station.Position.Y, station.Position.Z);
                    using var world = (IDisposable)Activator.CreateInstance(type, new object[] { runtime, full, anchor });
                    var physics = (PhysicsScene)physicsProperty.GetValue(world); Need(physics.IsValid() && physics != Physics.defaultPhysicsScene, "REAL_ISOLATED_QUERY_WORLD");
                    sources.Add(new JObject { ["station"] = id, ["tiles"] = ((JArray)sourcesField.GetValue(world)).DeepClone() });
                    foreach (string model in id == "s4-flight-service" ? new[] { "helicopter" } : Ground)
                    {
                        var definition = settings.Models.Single(m => m.Id == model); Need(station.Categories.Contains(definition.Category), "AUTHORED_CATEGORY_NOT_SUPPORTED");
                        var prefab = content.Resolve(model); prefab.Validate(definition); cases.Add(Compare(physics, station, prefab, method));
                    }
                    NetworkOff(main);
                }
                Need(cases.Count == 22 && cases.Sum(c => (int)c["candidateCount"]) == 704, "CASE_CENSUS");
                foreach (var pin in snapshot) Need(Hash(pin.Key) == pin.Value, "INPUT_CHANGED:" + pin.Key);
                Json("MEASUREMENTS.json", new JObject { ["status"] = "MEASURED_EDITOR_ONLY_NOT_GAME_PASS", ["sceneSha256"] = SceneSha, ["runtimeMethodSourceSha256"] = RuntimeSourceSha,
                    ["scope"] = "pinned static geometry only; no actors/population/saved fleet/NLR/stream readiness/quote/payment", ["caseCount"] = cases.Count, ["candidateCount"] = 704,
                    ["casesRequiringReview"] = cases.Count(c => (bool)c["requiresReview"]), ["inputs"] = JObject.FromObject(snapshot), ["collisionSources"] = sources, ["cases"] = cases });
            }
            catch (Exception error) { Json("FAIL.json", new JObject { ["status"] = "INCOMPLETE_NOT_GAME_PASS", ["errorType"] = error.GetType().Name, ["completedCases"] = cases.Count, ["partialCases"] = cases, ["collisionSources"] = sources }); throw; }
            // Сохранение/закрытие authored scene не выполняется; исходная clean own scene остаётся открытой.
        }
    }
}
