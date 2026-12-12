using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Collections.Generic;
using System.Security.Cryptography;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DevGame.S4.Editor
{
    // Явный одноразовый repair: без InitializeOnLoad, generation, БД, входа в игру и SaveScene авторских сцен.
    public static class S4WorldPolishRepair77
    {
        public const string Repair = "Assets/DevGame/S4/OriginalWorld/original-002/Repairs/world-polish-077-r3";
        public const string Runtime = Repair + "/manifest-runtime.json", Full = Repair + "/manifest-navigable.json";
        public const string Receipt = Repair + "/RECEIPT.json", Measurements = Repair + "/MEASUREMENTS.json";
        const string ScenePath = "Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity";
        const string SceneSha = "0cc571b75250d6521c80c53744671168ea56c185638dc462e1d03832e1e7fd0e";
        const string SceneMetaSha = "6c82a5b2d6f7798f58d2b6e82f9ebe58ae28ceede05309fec73970c8f7a3f8bd";
        public const string BaseRuntime = "Assets/DevGame/S4/OriginalWorld/original-002/Repairs/territory-height-070/manifest-runtime.json";
        public const string BaseFull = "Assets/DevGame/S4/OriginalWorld/original-002/Repairs/territory-height-070/manifest-navigable.json";
        const string RuntimeSha = "c81e949b990822a98f232df67305647d3ac93f44737579e8626e6c4fae73bc6a";
        const string FullSha = "1b1dd089520016b8250c410ff5852ba9bc27b133a1235bd472085afca35eda35";
        const string Author = "Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
        const string AuthorSha = "f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4";
        const string TruckId = "2bdcf0f3-f5fa-4bf7-ec11-abd0e666e81f";
        const string Helper = "Assets/DevGame/S4/Editor/S4WorldPolishRepair77.cs";
        const string Preimage = "work/s4-integration/world-polish77-execution-r3/ZoneWorld_S4.before.txt";
        static readonly long[] MainLabelIds = { 1354709262, 1810075397 }; // Основной guide, две стороны; backup z380 исключён.
        static readonly string[] OldVisual = {
            "Assets/DevGame/S4/OriginalWorld/original-002/Scenes/surface-19-21-visual.unity",
            "Assets/DevGame/S4/OriginalWorld/original-002/Scenes/surface-11-25-visual.unity" };
        static readonly string[] OldVisualSha = {
            "7568b105a7abcc352ecdbd4d617a65a3743110b417e95f226bff8fd999aa1f56",
            "4d9387124c953f7793dfb5229883c4091d39de6d1a8f49409ad5079025c525d7" };
        static readonly string[] OldVisualMeta = {
            "5dc83e9c11593ff112ce21e5a19c36b65d5f3e5cd81bfcefa9d2518268620884",
            "96a5c6b99f1ae8d1c4abbfd19b9b9aa261db26d44f3803b582953047bee308fa" };
        static string NewVisual(int i) => Repair + "/Visual/" + Path.GetFileName(OldVisual[i]);
        static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
        static string Disk(string path) => path.StartsWith("Assets/", StringComparison.Ordinal) ? Path.GetFullPath(Path.Combine(Application.dataPath, path.Substring(7))) : Path.Combine(Repo, path);
        static void Need(bool value, string code) { if (!value) throw new InvalidDataException("S4_POLISH77_" + code); }
        static string Digest(byte[] bytes) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2"))); }
        static string Hash(string path) => Digest(File.ReadAllBytes(Disk(path)));
        static string Read(string path) => File.ReadAllText(Disk(path), Encoding.UTF8);
        static string Number(float value) { Need(float.IsFinite(value), "NONFINITE_FIELD"); return value.ToString("R", CultureInfo.InvariantCulture); }
        static JObject Vec(Vector3 value) { Need(float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z), "NONFINITE_VECTOR"); return new JObject { ["x"] = value.x, ["y"] = value.y, ["z"] = value.z }; }
        static void Create(string path, string text)
        {
            string disk = Disk(path); Directory.CreateDirectory(Path.GetDirectoryName(disk));
            using var file = new FileStream(disk, FileMode.CreateNew, FileAccess.Write);
            byte[] bytes = new UTF8Encoding(false).GetBytes(text); file.Write(bytes, 0, bytes.Length);
        }
        static void Json(string path, JObject value) => Create(path, value.ToString() + "\n");
        static string EditBlock(string text, long id, Func<string, string> edit)
        {
            var regex = new Regex(@"(?ms)^--- !u!\d+ &" + id + @"\r?\n.*?(?=^--- !u!|\z)");
            var matches = regex.Matches(text); Need(matches.Count == 1, "SERIALIZED_BLOCK:" + id);
            var m = matches[0]; return text.Substring(0, m.Index) + edit(m.Value) + text.Substring(m.Index + m.Length);
        }
        static string Line(string text, string name, string value)
        {
            var regex = new Regex(@"(?m)^  " + Regex.Escape(name) + @": [^\r\n]+");
            Need(regex.Matches(text).Count == 1, "SERIALIZED_FIELD:" + name);
            return regex.Replace(text, "  " + name + ": " + value, 1);
        }
        static long BlockId(string text, string marker)
        {
            var rows = Regex.Matches(text, @"(?ms)^--- !u!\d+ &(\d+)\r?\n.*?(?=^--- !u!|\z)").Cast<Match>().Where(m => m.Value.Contains(marker)).ToArray();
            Need(rows.Length == 1, "SERIALIZED_OWNER:" + marker); return long.Parse(rows[0].Groups[1].Value, CultureInfo.InvariantCulture);
        }
        static string Label(string text, long id, float size) => EditBlock(text, id, block => Line(block, "m_CharacterSize", Number(size)));
        static string Truck(string text, S4VehiclePose pose)
        {
            long id = BlockId(text, "m_EditorClassIdentifier: DevGame.S1::DevGame.S1.S4VehicleContent");
            return EditBlock(text, id, block => {
                var regex = new Regex(@"(?m)(^  - AuthoredId: " + TruckId + @"\r?\n    ModelId: truck\r?\n    Pose:\r?\n)(?:      (?:X|Y|Z|Yaw|Pitch|Roll): [^\r\n]+\r?\n){6}");
                Need(regex.Matches(block).Count == 1, "TRUCK_POSE_OWNER");
                return regex.Replace(block, m => m.Groups[1].Value + "      X: " + Number(pose.X) + "\n      Y: " + Number(pose.Y) + "\n      Z: " + Number(pose.Z) + "\n      Yaw: " + Number(pose.Yaw) + "\n      Pitch: " + Number(pose.Pitch) + "\n      Roll: " + Number(pose.Roll) + "\n", 1);
            });
        }
        static string MainText(string before, JObject measured, string runtimeGuid, string runtimeHash)
        {
            string text = Truck(before, measured["truck"]["pose"].ToObject<S4VehiclePose>());
            foreach (var row in (JArray)measured["mainLabels"]) text = Label(text, (long)row["fileId"], (float)row["afterCharacterSize"]);
            long id = BlockId(text, "m_EditorClassIdentifier: DevGame.S1::DevGame.S1.S4WorldBootstrap");
            return EditBlock(text, id, block => Line(Line(block, "OriginalManifest", "{fileID: 4900000, guid: " + runtimeGuid + ", type: 3}"), "ExpectedManifestSha256", runtimeHash));
        }
        static TextMesh Text(Scene scene, long id)
        {
            var rows = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<TextMesh>(true)).Where(t => GlobalObjectId.GetGlobalObjectIdSlow(t).targetObjectId == (ulong)id).ToArray();
            Need(rows.Length == 1 && !PrefabUtility.IsPartOfPrefabAsset(rows[0]) && !PrefabUtility.IsPartOfPrefabInstance(rows[0]), "TEXT_DIRECT_OWNER:" + id); return rows[0];
        }
        static JObject MeasureText(TextMesh text, long id, bool main)
        {
            Need(main ? text.text.StartsWith("ПРОВОДНИК\nЗастава", StringComparison.Ordinal) : text.gameObject.name == "ServiceLabel" && text.text == "ПРОВОДНИК", "GUIDE_TEXT_SCOPE");
            var renderer = text.GetComponent<Renderer>(); Need(renderer != null && text.font != null && text.characterSize > 0, "TEXT_RENDERER");
            text.font.RequestCharactersInTexture(text.text, text.fontSize, text.fontStyle);
            Bounds before = renderer.bounds; float width = Mathf.Max(before.size.x, before.size.z), height = before.size.y;
            Need(float.IsFinite(width) && float.IsFinite(height) && width > .001f && height > .001f, "TEXT_MEASUREMENT");
            float old = text.characterSize, ratio = Mathf.Min(1, 1.45f / width, .32f / height), next = old * ratio; string original = text.text;
            try
            {
                text.characterSize = next; text.text = ""; text.text = original; // Перестроить настоящий TextMesh; размер не выводится из fontSize.
                var after = renderer.bounds;
                Need(Mathf.Max(after.size.x, after.size.z) <= 1.465f && after.size.y <= .324f && after.size.y > .001f, "TEXT_REBUILD_NOT_READY");
                return new JObject { ["fileId"] = id, ["beforeCharacterSize"] = old, ["afterCharacterSize"] = next, ["beforeWorldSize"] = Vec(before.size), ["afterWorldSize"] = Vec(after.size), ["fontSizePreserved"] = text.fontSize, ["textPreserved"] = original };
            }
            finally { text.characterSize = old; text.text = original; }
        }
        sealed class MeasurementWorld : IDisposable
        {
            public readonly Scene Scene;
            public PhysicsScene Physics => Scene.GetPhysicsScene();
            public readonly JArray Sources = new JArray();
            public MeasurementWorld(JObject manifest, JObject full, Vector3 anchor)
            {
                var opened = new List<Scene>(); var colliders = new List<Collider>();
                var failures = new List<Exception>();
                try
                {
                    try
                    {
                        var surface = manifest["Surface"]; float size = (float)surface["TileMeters"];
                        int x = Mathf.FloorToInt((anchor.x - (float)surface["Origin"]["x"]) / size), z = Mathf.FloorToInt((anchor.z - (float)surface["Origin"]["y"]) / size);
                        // Сначала открываем сохранённые sources. Временная PhysicsScene не требует Editor additive open.
                        foreach (JObject tile in (JArray)surface["Tiles"])
                        {
                            if (Math.Abs((int)tile["X"] - x) > 1 || Math.Abs((int)tile["Z"] - z) > 1) continue;
                            string path = (string)tile["CollisionScene"], digest = Hash(path), meta = Hash(path + ".meta");
                            Need(path.StartsWith("Assets/DevGame/S4/OriginalWorld/original-002/Scenes/", StringComparison.Ordinal) && path.EndsWith("-collision.unity", StringComparison.Ordinal), "COLLISION_SOURCE_SCOPE");
                            Need(((JArray)full["SourcePins"]).Any(p => (string)p["Path"] == path && (string)p["Sha256"] == digest), "COLLISION_SOURCE_PIN");
                            Need(!SceneManager.GetSceneByPath(path).isLoaded, "COLLISION_SOURCE_ALREADY_OPEN");
                            var source = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive); opened.Add(source);
                            var solids = source.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Collider>(true)).Where(c => c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy).ToArray();
                            colliders.AddRange(solids);
                            Sources.Add(new JObject { ["path"] = path, ["sha256"] = digest, ["metaSha256"] = meta, ["colliders"] = solids.Length });
                        }
                        Need(Sources.Count == 9, "MEASUREMENT_TILE_NEIGHBOURHOOD");
                        Scene = EditorSceneManager.NewPreviewScene();
                        Need(Scene.IsValid() && EditorSceneManager.IsPreviewScene(Scene), "MEASUREMENT_PREVIEW_SCENE_SCOPE");
                        Need(Physics.IsValid() && Physics != UnityEngine.Physics.defaultPhysicsScene, "MEASUREMENT_PHYSICS_SCOPE");
                        foreach (var collider in colliders) Clone(collider);
                        UnityEngine.Physics.SyncTransforms();
                    }
                    catch (Exception error) { failures.Add(error); }
                    // Ошибка одного Close/hash не отменяет cleanup остальных source scenes.
                    foreach (var source in opened)
                        try { Need(EditorSceneManager.CloseScene(source, true), "COLLISION_SOURCE_CLOSE_FAILED"); }
                        catch (Exception error) { failures.Add(error); }
                    foreach (var row in Sources)
                        try { Need(Hash((string)row["path"]) == (string)row["sha256"] && Hash((string)row["path"] + ".meta") == (string)row["metaSha256"], "COLLISION_SOURCE_MUTATED"); }
                        catch (Exception error) { failures.Add(error); }
                    if (failures.Count > 0) throw new AggregateException("S4_POLISH77_MEASUREMENT_CONSTRUCTION_OR_SOURCE_CLEANUP", failures);
                }
                catch (Exception error)
                {
                    try { Dispose(); }
                    catch (Exception cleanup) { throw new AggregateException("S4_POLISH77_MEASUREMENT_DISPOSE_FAILED", error, cleanup); }
                    throw;
                }
            }
            void Clone(Collider source)
            {
                var tr = source.transform; var matrix = tr.localToWorldMatrix;
                for (int axis = 0; axis < 3; axis++) Need((matrix.GetColumn(axis) - (Vector4)(tr.rotation * (axis == 0 ? Vector3.right * tr.lossyScale.x : axis == 1 ? Vector3.up * tr.lossyScale.y : Vector3.forward * tr.lossyScale.z))).sqrMagnitude < .000001f, "SHEARED_COLLIDER_NOT_SUPPORTED");
                var root = new GameObject("Measured collision source"); SceneManager.MoveGameObjectToScene(root, Scene); root.layer = source.gameObject.layer;
                root.transform.SetPositionAndRotation(tr.position, tr.rotation); root.transform.localScale = tr.lossyScale;
                if (source is MeshCollider m) { var c = root.AddComponent<MeshCollider>(); c.cookingOptions = m.cookingOptions; c.convex = m.convex; c.sharedMesh = m.sharedMesh; }
                else if (source is BoxCollider b) { var c = root.AddComponent<BoxCollider>(); c.center = b.center; c.size = b.size; }
                else if (source is SphereCollider s) { var c = root.AddComponent<SphereCollider>(); c.center = s.center; c.radius = s.radius; }
                else if (source is CapsuleCollider p) { var c = root.AddComponent<CapsuleCollider>(); c.center = p.center; c.radius = p.radius; c.height = p.height; c.direction = p.direction; }
                else if (source is TerrainCollider t) root.AddComponent<TerrainCollider>().terrainData = t.terrainData;
                else throw new InvalidDataException("S4_POLISH77_UNSUPPORTED_COLLIDER:" + source.GetType().Name);
            }
            public void Reserve(S4FoundVehicleDefinition found, S4VehiclePrefab content)
            {
                var p = found.Pose; var rotation = Quaternion.Euler(p.Pitch, p.Yaw, p.Roll); var root = new GameObject("Other unchanged authored found envelope");
                SceneManager.MoveGameObjectToScene(root, Scene); root.transform.SetPositionAndRotation(new Vector3(p.X, p.Y, p.Z) + rotation * (Vector3.up * content.IssueCenterY), rotation);
                root.AddComponent<BoxCollider>().size = content.IssueHalfExtents * 2;
            }
            public void Dispose() { if (Scene.IsValid() && Scene.isLoaded) Need(EditorSceneManager.ClosePreviewScene(Scene), "MEASUREMENT_PREVIEW_SCENE_CLOSE_FAILED"); }
        }
        static JObject MeasureTruck(S4VehicleContent content, JObject manifest, JObject full)
        {
            Need(content.FoundVehicles.Length == 9 && content.FoundVehicles.Select(v => v.AuthoredId).Distinct().Count() == 9, "FOUND_IDENTITY_SET");
            var truck = content.FoundVehicles.Single(v => v.AuthoredId == TruckId && v.ModelId == "truck"); var model = content.Resolve("truck");
            Need(truck.Pose.X == 650 && truck.Pose.Z == 850 && Math.Abs(truck.Pose.Y - 57.15445f) < .00001f, "TRUCK_BASE_POSE");
            var a = ((JArray)manifest["Anchors"]).Single(v => (string)v["Id"] == "farm/barn/loading");
            Need((bool)a["GeometricallyMeasured"] && (string)a["Kind"] == "vehicle-loading", "MEASURED_LOADING_ANCHOR");
            Vector3 anchor = a["Position"].ToObject<Vector3>(); using var world = new MeasurementWorld(manifest, full, anchor);
            foreach (var other in content.FoundVehicles.Where(v => v.AuthoredId != TruckId)) world.Reserve(other, content.Resolve(other.ModelId));
            UnityEngine.Physics.SyncTransforms(); var physics = world.Physics; var half = model.IssueHalfExtents; var overlaps = new Collider[32];
            for (int attempt = 0; attempt < 80; attempt++)
            {
                float angle = attempt * 137.50776f * Mathf.Deg2Rad, radius = attempt == 0 ? 0 : Mathf.Sqrt(attempt / 79f) * 16;
                Vector3 point = anchor + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
                if (!physics.Raycast(point + Vector3.up * 4, Vector3.down, out var centerHit, 10, UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || centerHit.normal.y < .97f || Mathf.Abs(centerHit.point.y - anchor.y) > 2) continue;
                float yaw = attempt % 4 * 90, min = float.MaxValue, max = float.MinValue; var rotation = Quaternion.Euler(0, yaw, 0); var rays = new JArray(); bool supported = true;
                foreach (float x in new[] { -half.x, half.x }) foreach (float z in new[] { -half.z, half.z })
                {
                    var near = centerHit.point + rotation * new Vector3(x, 0, z);
                    if (!physics.Raycast(near + Vector3.up * 2, Vector3.down, out var hit, 4, UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < .97f) { supported = false; continue; }
                    min = Mathf.Min(min, hit.point.y); max = Mathf.Max(max, hit.point.y); rays.Add(new JObject { ["point"] = Vec(hit.point), ["normal"] = Vec(hit.normal) });
                }
                if (!supported || max - min > .18f) continue;
                var root = new Vector3(centerHit.point.x, max + half.y - model.IssueCenterY + .025f, centerHit.point.z);
                if (Vector2.Distance(new Vector2(root.x, root.z), new Vector2(650, 850)) > 40 || !physics.Raycast(root + Vector3.up * .5f, Vector3.down, out var support, 1, UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || support.normal.y < .9f || Mathf.Abs(support.point.y - root.y) > .5f) continue;
                var center = root + rotation * (Vector3.up * model.IssueCenterY);
                if (physics.OverlapBox(center, half + new Vector3(.12f, .01f, .12f), overlaps, rotation, UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) != 0) continue;
                Vector3 exit = root + rotation * new Vector3(half.x + .85f, 0, 0);
                if (!physics.Raycast(exit + Vector3.up * 2, Vector3.down, out var exitHit, 4, UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || exitHit.normal.y < .7f) continue;
                var foot = exitHit.point + Vector3.up * .09f;
                if (physics.OverlapCapsule(foot + Vector3.up * .34f, foot + Vector3.up * 1.5f, .32f, overlaps, UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) != 0) continue;
                return new JObject { ["authoredId"] = TruckId, ["pose"] = JObject.FromObject(new S4VehiclePose { X = root.x, Y = root.y, Z = root.z, Yaw = yaw, Pitch = 0, Roll = 0 }), ["anchor"] = "farm/barn/loading", ["attempt"] = attempt, ["corners"] = rays, ["support"] = Vec(support.point), ["supportNormal"] = Vec(support.normal), ["safeExitFoot"] = Vec(foot), ["boxOverlapCount"] = 0, ["capsuleOverlapCount"] = 0, ["collisionSources"] = world.Sources, ["otherFoundEnvelopes"] = 8, ["isolatedPhysicsScene"] = true };
            }
            throw new InvalidDataException("S4_POLISH77_NO_MEASURED_TRUCK_POSE");
        }
        static JObject Derive(JObject before, JArray visualRows, bool full)
        {
            var doc = (JObject)before.DeepClone(); int tiles = 0, scenes = 0;
            foreach (JObject tile in (JArray)doc["Surface"]["Tiles"]) for (int i = 0; i < 2; i++) if ((string)tile["VisualScene"] == OldVisual[i]) { tile["VisualScene"] = NewVisual(i); tiles++; }
            var build = (JArray)doc["BuildScenes"]; for (int n = 0; n < build.Count; n++) for (int i = 0; i < 2; i++) if ((string)build[n] == OldVisual[i]) { build[n] = NewVisual(i); scenes++; }
            Need(tiles == 2 && scenes == 2 && build.Count == 2049, "MANIFEST_EXACT_VISUAL_REMAP");
            if (full)
            {
                var pins = (JArray)doc["SourcePins"];
                foreach (JObject row in visualRows) foreach (bool meta in new[] { false, true }) pins.Add(new JObject { ["Path"] = (string)row["newPath"] + (meta ? ".meta" : ""), ["Sha256"] = (string)row[meta ? "newMetaSha256" : "newSha256"], ["Guid"] = meta ? "" : (string)row["newGuid"], ["Role"] = meta ? "world-polish77-derived-visual-meta" : "world-polish77-derived-visual" });
            }
            doc["WorldPolishRepair"] = new JObject { ["schema"] = "devgame-s4-world-polish-077-v1", ["baseRuntime"] = BaseRuntime, ["baseRuntimeSha256"] = RuntimeSha, ["baseFull"] = BaseFull, ["baseFullSha256"] = FullSha, ["receipt"] = Receipt };
            return doc;
        }
        public static void Apply()
        {
            Need(!EditorApplication.isPlayingOrWillChangePlaymode && !Directory.Exists(Disk(Repair)) && !File.Exists(Disk(Repair + ".meta")) && !Directory.Exists(Path.GetDirectoryName(Disk(Preimage))), "CREATE_ONLY_OR_PLAY");
            for (int i = 0; i < SceneManager.sceneCount; i++) { var s = SceneManager.GetSceneAt(i); Need(!s.isDirty && ((string.IsNullOrEmpty(s.path) && s.rootCount == 0) || s.path == ScenePath), "FOREIGN_OR_DIRTY_SCENE"); }
            Need(Hash(ScenePath) == SceneSha && Hash(ScenePath + ".meta") == SceneMetaSha && Hash(Author) == AuthorSha && Hash(BaseRuntime) == RuntimeSha && Hash(BaseFull) == FullSha, "BASE_PINS");
            string sceneGuid = AssetDatabase.AssetPathToGUID(ScenePath), before = Read(ScenePath); var baseline = JObject.Parse(Read(BaseRuntime)); var full = JObject.Parse(Read(BaseFull));
            for (int i = 0; i < 2; i++) Need(Hash(OldVisual[i]) == OldVisualSha[i] && Hash(OldVisual[i] + ".meta") == OldVisualMeta[i], "VISUAL_BASE_PIN");
            Create(Preimage, before); Need(Hash(Preimage) == SceneSha, "PREIMAGE_BYTES"); Directory.CreateDirectory(Disk(Repair)); var measured = new JObject(); var visualRows = new JArray(); Scene holding = default;
            try
            {
                // Saved entry first: закрывается только проверенная clean own/empty startup scene.
                var main = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                holding = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                Need(EditorSceneManager.SaveScene(holding, Repair + "/MeasurementScratch.unity"), "SAVE_EMPTY_MEASUREMENT_SCRATCH");
                SceneManager.SetActiveScene(holding);
                try
                {
                    var content = main.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<S4VehicleContent>(true)).Single();
                    measured["truck"] = MeasureTruck(content, baseline, full); var labels = new JArray();
                    foreach (long id in MainLabelIds) labels.Add(MeasureText(Text(main, id), id, true)); measured["mainLabels"] = labels;
                }
                finally { SceneManager.SetActiveScene(holding); Need(EditorSceneManager.CloseScene(main, true), "MAIN_CLOSE_WITHOUT_SAVE"); }
                for (int i = 0; i < 2; i++)
                {
                    Need(!SceneManager.GetSceneByPath(OldVisual[i]).isLoaded, "VISUAL_ALREADY_OPEN"); var scene = EditorSceneManager.OpenScene(OldVisual[i], OpenSceneMode.Additive); JObject label;
                    try { label = MeasureText(Text(scene, 1415030925), 1415030925, false); }
                    finally { EditorSceneManager.CloseScene(scene, true); }
                    string after = Label(Read(OldVisual[i]), 1415030925, (float)label["afterCharacterSize"]); Create(NewVisual(i), after); AssetDatabase.ImportAsset(NewVisual(i), ImportAssetOptions.ForceSynchronousImport);
                    visualRows.Add(new JObject { ["oldPath"] = OldVisual[i], ["oldSha256"] = OldVisualSha[i], ["oldMetaSha256"] = OldVisualMeta[i], ["newPath"] = NewVisual(i), ["newSha256"] = Hash(NewVisual(i)), ["newMetaSha256"] = Hash(NewVisual(i) + ".meta"), ["newGuid"] = AssetDatabase.AssetPathToGUID(NewVisual(i)), ["label"] = label });
                }
                measured["visuals"] = visualRows; Json(Measurements, measured);
                var derivedFull = Derive(full, visualRows, true); Json(Full, derivedFull); var derivedRuntime = Derive(baseline, visualRows, false); derivedRuntime["EvidenceManifest"] = Full; derivedRuntime["EvidenceManifestSha256"] = Hash(Full); Json(Runtime, derivedRuntime);
                AssetDatabase.ImportAsset(Runtime, ImportAssetOptions.ForceSynchronousImport); AssetDatabase.ImportAsset(Full, ImportAssetOptions.ForceSynchronousImport);
                string guid = AssetDatabase.AssetPathToGUID(Runtime); Need(Regex.IsMatch(guid, "^[0-9a-f]{32}$"), "RUNTIME_GUID"); string afterMain = MainText(before, measured, guid, Hash(Runtime));
                Need(Hash(ScenePath) == SceneSha && Hash(ScenePath + ".meta") == SceneMetaSha && Hash(Author) == AuthorSha, "BASE_CHANGED_DURING_MEASUREMENT");
                string temporary = ScenePath + ".polish77.tmp"; Create(temporary, afterMain); File.Replace(Disk(temporary), Disk(ScenePath), null); AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceSynchronousImport);
                var receipt = new JObject { ["schema"] = "devgame-s4-world-polish-077-v1", ["status"] = "REPAIRED_NOT_GAME_PASS", ["scene"] = ScenePath, ["sceneBeforeSha256"] = SceneSha, ["sceneAfterSha256"] = Hash(ScenePath), ["sceneGuid"] = sceneGuid, ["sceneMetaSha256"] = SceneMetaSha, ["preimage"] = Preimage, ["authorS3Sha256"] = Hash(Author), ["authorS3Saved"] = false, ["DBAccessed"] = false, ["helper"] = Helper, ["helperSha256"] = Hash(Helper), ["measurementsSha256"] = Hash(Measurements), ["scratchSha256"] = Hash(Repair + "/MeasurementScratch.unity"), ["runtimeSha256"] = Hash(Runtime), ["fullSha256"] = Hash(Full), ["runtimeGuid"] = guid, ["runtimeMetaSha256"] = Hash(Runtime + ".meta"), ["fullMetaSha256"] = Hash(Full + ".meta"), ["allowedMainFields"] = new JArray("foundTruck.Pose.X/Y/Z/Yaw/Pitch/Roll", "guide-main.twoTextMesh.m_CharacterSize", "bootstrap.OriginalManifest", "bootstrap.ExpectedManifestSha256"), ["visuals"] = visualRows.DeepClone() };
                Json(Receipt, receipt); ValidateForBuild(Runtime); Debug.Log("S4_POLISH77_REPAIRED_NOT_GAME_PASS");
            }
            catch (Exception error) { if (!File.Exists(Disk(Repair + "/FAILED.json"))) Json(Repair + "/FAILED.json", new JObject { ["status"] = "FAILED_OR_PARTIAL_NOT_GAME_PASS", ["errorType"] = error.GetType().Name, ["sceneCurrentSha256"] = Hash(ScenePath), ["preimageSha256"] = Hash(Preimage), ["rerun"] = "refused; preserve partial outputs and inspect exact receipt/preimage" }); throw; }
            finally { if (holding.IsValid() && holding.isLoaded) EditorSceneManager.CloseScene(holding, true); }
        }
        // Независимая readonly реконструкция. Readiness продолжает проверять все прежние pins.
        public static JObject ValidateForBuild(string manifest)
        {
            Need(manifest == Runtime && Hash(BaseRuntime) == RuntimeSha && Hash(BaseFull) == FullSha && Hash(Author) == AuthorSha, "BUILD_BASE_CHAIN");
            var receipt = JObject.Parse(Read(Receipt)); var measured = JObject.Parse(Read(Measurements)); var visualRows = (JArray)measured["visuals"];
            Need((string)receipt["schema"] == "devgame-s4-world-polish-077-v1" && (string)receipt["status"] == "REPAIRED_NOT_GAME_PASS" && !(bool)receipt["authorS3Saved"] && !(bool)receipt["DBAccessed"] && !File.Exists(Disk(Repair + "/FAILED.json")), "BUILD_RECEIPT_STATUS");
            Need((string)receipt["preimage"] == Preimage && Hash(Preimage) == SceneSha && Hash(ScenePath + ".meta") == SceneMetaSha && (string)receipt["sceneBeforeSha256"] == SceneSha && (string)receipt["sceneMetaSha256"] == SceneMetaSha && (string)receipt["sceneGuid"] == AssetDatabase.AssetPathToGUID(ScenePath), "BUILD_SCENE_IDENTITY");
            Need(Hash(Helper) == (string)receipt["helperSha256"] && Hash(Measurements) == (string)receipt["measurementsSha256"] && Hash(Runtime) == (string)receipt["runtimeSha256"] && Hash(Full) == (string)receipt["fullSha256"] && Hash(Runtime + ".meta") == (string)receipt["runtimeMetaSha256"] && Hash(Full + ".meta") == (string)receipt["fullMetaSha256"], "BUILD_NEW_ARTIFACT_PINS");
            Need(Hash(Repair + "/MeasurementScratch.unity") == (string)receipt["scratchSha256"], "BUILD_MEASUREMENT_SCRATCH_PIN");
            Need(((JArray)measured["mainLabels"]).Select(r => (long)r["fileId"]).SequenceEqual(MainLabelIds) && visualRows.Count == 2 && JToken.DeepEquals(visualRows, receipt["visuals"]), "BUILD_EXACT_LABEL_SET");
            foreach (var label in ((JArray)measured["mainLabels"]).Concat(visualRows.Select(r => r["label"]))) Need((float)label["afterCharacterSize"] > .0001f && (float)label["afterCharacterSize"] <= (float)label["beforeCharacterSize"] && (float)label["afterWorldSize"]["y"] <= .324f, "BUILD_LABEL_MEASUREMENTS");
            var pose = measured["truck"]["pose"].ToObject<S4VehiclePose>(); Need(pose.Pitch == 0 && pose.Roll == 0 && float.IsFinite(pose.Y) && Vector2.Distance(new Vector2(pose.X, pose.Z), new Vector2(650, 850)) <= 40 && (int)measured["truck"]["otherFoundEnvelopes"] == 8 && (int)measured["truck"]["boxOverlapCount"] == 0 && (int)measured["truck"]["capsuleOverlapCount"] == 0 && (bool)measured["truck"]["isolatedPhysicsScene"], "BUILD_TRUCK_MEASUREMENTS");
            foreach (var source in (JArray)measured["truck"]["collisionSources"]) Need(Hash((string)source["path"]) == (string)source["sha256"] && Hash((string)source["path"] + ".meta") == (string)source["metaSha256"], "BUILD_COLLISION_UNCHANGED");
            for (int i = 0; i < 2; i++)
            {
                var row = visualRows[i]; Need((string)row["oldPath"] == OldVisual[i] && (string)row["newPath"] == NewVisual(i) && Hash(OldVisual[i]) == OldVisualSha[i] && Hash(OldVisual[i] + ".meta") == OldVisualMeta[i], "BUILD_ORIGINAL_VISUAL_UNCHANGED");
                Need(Regex.IsMatch((string)row["newGuid"] ?? "", "^[0-9a-f]{32}$") && Hash(NewVisual(i)) == (string)row["newSha256"] && Hash(NewVisual(i) + ".meta") == (string)row["newMetaSha256"] && AssetDatabase.AssetPathToGUID(NewVisual(i)) == (string)row["newGuid"] && AssetDatabase.AssetPathToGUID(NewVisual(i)) != AssetDatabase.AssetPathToGUID(OldVisual[i]), "BUILD_DERIVED_VISUAL_IDENTITY");
                Need(Read(NewVisual(i)) == Label(Read(OldVisual[i]), 1415030925, (float)row["label"]["afterCharacterSize"]), "BUILD_ONLY_GUIDE_CHARACTER_SIZE_CHANGED");
            }
            var full = Derive(JObject.Parse(Read(BaseFull)), visualRows, true); Need(JToken.DeepEquals(full, JObject.Parse(Read(Full))), "BUILD_FULL_JSON_WHITELIST");
            var runtime = Derive(JObject.Parse(Read(BaseRuntime)), visualRows, false); runtime["EvidenceManifest"] = Full; runtime["EvidenceManifestSha256"] = Hash(Full); Need(JToken.DeepEquals(runtime, JObject.Parse(Read(Runtime))), "BUILD_RUNTIME_JSON_WHITELIST");
            Need(Regex.IsMatch((string)receipt["runtimeGuid"] ?? "", "^[0-9a-f]{32}$") && AssetDatabase.AssetPathToGUID(Runtime) == (string)receipt["runtimeGuid"] && Read(ScenePath) == MainText(Read(Preimage), measured, (string)receipt["runtimeGuid"], Hash(Runtime)) && Hash(ScenePath) == (string)receipt["sceneAfterSha256"], "BUILD_ONLY_MAIN_ALLOWED_FIELDS_CHANGED");
            return receipt;
        }
        public static string[] BuildEvidencePaths() => new[] { Receipt, Measurements, Repair + "/MeasurementScratch.unity", Repair + "/MeasurementScratch.unity.meta", Runtime, Runtime + ".meta", Full, Full + ".meta", Helper, NewVisual(0), NewVisual(0) + ".meta", NewVisual(1), NewVisual(1) + ".meta", "repo:" + Preimage };
    }
}
