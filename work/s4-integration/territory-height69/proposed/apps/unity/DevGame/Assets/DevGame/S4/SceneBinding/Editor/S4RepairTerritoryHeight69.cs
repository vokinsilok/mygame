using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DevGame.S4.SceneAuthoring
{
    // Explicit one-shot content repair; no runtime initialization, factories, NavMesh or geometry writes.
    public static class S4RepairTerritoryHeight69
    {
        const string WorldIdText = "627b1fae-7420-4177-9128-3ad5e7bab657";
        const string Root = "Assets/DevGame/S4/OriginalWorld/original-002";
        const string Previous = Root + "/Repairs/special-nav-046";
        const string Output = Root + "/Repairs/territory-height-069";
        const string ScenePath = "Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity";
        const string AuthorScene = "Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
        const string LayoutPath = "Assets/DevGame/S4/AuthoringInputs/world-v4/zone-layout.json";
        const string PlayerPath = "Assets/DevGame/S1/Prefabs/S1Player.prefab";
        const string PinsPath = "Assets/DevGame/S4/SceneBinding/Editor/S4TerritoryHeight69Pins.json";
        const string PinsSha = "35a2fa7357560fb7b45e06a88b32535fe1bc3eff0af6575019fcb1b33e8e5bc3";
        const string FullSha = "2a65155425e20c24ece9981a54c6e61243cdb3f8cae45b722c8a866f9f3bff9d";
        const string RuntimeSha = "55345bcd4c89642324ba07ee8bb334cd04d8122d2092f5cee7145f8acc200ddb";
        const string SceneSha = "8fbf7da176f7c67664c93de30b954169a855f27edb5e5e6de9ad67b9b998394f";
        const string SceneGuid = "a316b3cf990b444a197a481a855c195d";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        static string Project => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
        static string Full(string path)
        {
            if (path.StartsWith("repo:", StringComparison.Ordinal)) return Within(Repo, path.Substring(5));
            if (path.StartsWith("Assets/", StringComparison.Ordinal)) return Within(Project, path);
            if (path.StartsWith("Packages/", StringComparison.Ordinal))
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
                Require(package != null && path.StartsWith("Packages/" + package.name + "/", StringComparison.Ordinal), "PACKAGE_PATH:" + path);
                return Within(package.resolvedPath, path.Substring(("Packages/" + package.name + "/").Length));
            }
            throw new InvalidDataException("S4_HEIGHT69_PATH:" + path);
        }
        static string Within(string root, string relative)
        {
            string result = Path.GetFullPath(Path.Combine(root, relative));
            Require(result.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal), "PATH_ESCAPE"); return result;
        }
        static void Require(bool value, string code) { if (!value) throw new InvalidDataException("S4_HEIGHT69_" + code); }
        static string Hash(string path) { using var h = SHA256.Create(); using var s = File.OpenRead(path); return string.Concat(h.ComputeHash(s).Select(b => b.ToString("x2"))); }
        static void Pin(string path, string sha) => Require(File.Exists(Full(path)) && Hash(Full(path)) == sha, "PIN:" + path);
        static JObject Read(string path) => JObject.Parse(File.ReadAllText(Full(path)));
        static void NewJson(string path, JToken value)
        { using var file = new FileStream(Full(path), FileMode.CreateNew, FileAccess.Write); using var writer = new StreamWriter(file, Utf8); writer.Write(value.ToString(Newtonsoft.Json.Formatting.Indented)); }
        static Vector3 V(JToken value) => new Vector3((float)value["x"], (float)value["y"], (float)value["z"]);
        static JObject P(Vector3 p) => new JObject { { "x", p.x }, { "y", p.y }, { "z", p.z } };
        static Bounds B(JToken t) => new Bounds(V(t["m_Center"]), V(t["m_Extent"]) * 2);
        static string Hierarchy(Transform t) => t.parent == null ? t.name : Hierarchy(t.parent) + "/" + t.name;
        static string Id(Collider c) => Hierarchy(c.transform) + "/collider-" + Array.IndexOf(c.GetComponents<Collider>(), c);
        static void EditorOnly()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "EDITOR_ONLY");
            for (int i = 0; i < SceneManager.sceneCount; i++) Require(!SceneManager.GetSceneAt(i).isDirty, "DIRTY_SCENE");
        }
        static JObject InputPins()
        {
            Pin(PinsPath, PinsSha); var p = Read(PinsPath);
            foreach (var row in (JArray)p["Inputs"]) Pin((string)row["Path"], (string)row["Sha256"]);
            return p;
        }
        static Dictionary<string, JObject> Evidence(JObject document)
        {
            var rows = ((JArray)document["SourcePins"]).Cast<JObject>().ToDictionary(p => (string)p["Path"], StringComparer.Ordinal);
            Require(rows.Count == 19695, "SOURCE_PIN_CENSUS");
            foreach (var row in rows.Values) Pin((string)row["Path"], (string)row["Sha256"]);
            return rows;
        }
        static void PinEvidence(Dictionary<string, JObject> pins, string path)
        { Require(pins.TryGetValue(path, out var pin), "SOURCE_PIN_MISSING:" + path); Pin(path, (string)pin["Sha256"]); }
        static bool InRadius(Vector3 p, Vector3 center, float radius) => (double)(p.x - center.x) * (p.x - center.x) + (double)(p.z - center.z) * (p.z - center.z) <= (double)radius * radius;
        sealed class Support
        { public Collider Collider; public JObject Source, ScenePin, MeshPin; public string Kind, Tile, SourcePath, SourceSha; }
        sealed class Scope : IDisposable
        {
            public readonly List<Scene> Scenes = new List<Scene>();
            public readonly List<Support> Solids = new List<Support>();
            public readonly List<Support> Walkables = new List<Support>();
            public float Top, Bottom;
            public void Dispose() { foreach (var scene in Scenes.AsEnumerable().Reverse()) if (scene.IsValid() && scene.isLoaded) { Require(!scene.isDirty, "COLLISION_SCENE_DIRTY:" + scene.path); EditorSceneManager.CloseScene(scene, true); } }
        }
        static Scope LoadScope(JObject document, JObject catalog, JObject input, Dictionary<string, JObject> pins, Vector3 center, float radius, float bodyHeight)
        {
            var scope = new Scope(); var surface = document["Surface"]; float size = (float)surface["TileMeters"]; var origin = surface["Origin"];
            var authored = ((JArray)input["WalkableSources"]).Cast<JObject>().ToDictionary(s => (string)s["Id"], StringComparer.Ordinal);
            try
            {
                foreach (JObject tile in (JArray)surface["Tiles"])
                {
                    float x = (float)origin["x"] + (int)tile["X"] * size, z = (float)origin["y"] + (int)tile["Z"] * size;
                    if (x > center.x + radius || x + size < center.x - radius || z > center.z + radius || z + size < center.z - radius) continue;
                    string tileId = (string)tile["Id"], scenePath = (string)tile["CollisionScene"];
                    Require(((JArray)input["RelevantTiles"]).Values<string>().Contains(tileId), "UNREVIEWED_TILE:" + tileId);
                    var row = ((JArray)catalog["Tiles"]).Single(q => (string)q["Id"] == tileId);
                    Require((string)row["CollisionScene"] == scenePath, "CATALOG_SCENE");
                    Pin((string)row["SourcePath"], (string)row["Sha256"]); PinEvidence(pins, scenePath); PinEvidence(pins, scenePath + ".meta");
                    Require(!SceneManager.GetSceneByPath(scenePath).isLoaded, "PRELOADED_TILE:" + tileId);
                    var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive); scope.Scenes.Add(scene); Physics.SyncTransforms();
                    var live = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Collider>(true)).Where(c => c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy).ToDictionary(Id, StringComparer.Ordinal);
                    var sources = (JArray)Read((string)row["SourcePath"])["Sources"];
                    Require(sources.Count == (int)row["Count"] && live.Count == sources.Count, "LIVE_CATALOG_CENSUS:" + tileId);
                    foreach (JObject source in sources)
                    {
                        string id = (string)source["Id"]; Require(live.TryGetValue(id, out var collider) && (string)source["ScenePath"] == scenePath, "EXACT_COLLIDER:" + id);
                        Require(Vector3.Distance(collider.transform.position, V(source["Position"])) < .002f && Vector3.Distance(collider.transform.lossyScale, V(source["Scale"])) < .002f, "SOURCE_TRANSFORM:" + id);
                        var q = source["Rotation"]; var rotation = new Quaternion((float)q["x"], (float)q["y"], (float)q["z"], (float)q["w"]);
                        Require(Quaternion.Angle(collider.transform.rotation, rotation) < .002f && Vector3.Distance(collider.bounds.center, B(source["WorldBounds"]).center) < .002f && Vector3.Distance(collider.bounds.size, B(source["WorldBounds"]).size) < .002f, "SOURCE_BOUNDS:" + id);
                        JObject meshPin = null;
                        if (collider is MeshCollider mesh) { string asset = AssetDatabase.GetAssetPath(mesh.sharedMesh); Require(asset == (string)source["MeshAssetPath"] && (string)source["Shape"] == "Mesh", "SOURCE_MESH:" + id); PinEvidence(pins, asset); meshPin = pins[asset]; }
                        else if (collider is BoxCollider box) Require((string)source["Shape"] == "Box" && Vector3.Distance(box.center, V(source["Center"])) < .002f && Vector3.Distance(box.size, V(source["Size"])) < .002f, "SOURCE_BOX:" + id);
                        else throw new InvalidDataException("S4_HEIGHT69_UNSUPPORTED_SOLID:" + id);
                        var support = new Support { Collider = collider, Source = source, ScenePin = pins[scenePath], MeshPin = meshPin, Tile = tileId, SourcePath = (string)row["SourcePath"], SourceSha = (string)row["Sha256"] };
                        scope.Solids.Add(support);
                        if (authored.TryGetValue(id, out var classification))
                        {
                            Require((string)classification["Tile"] == tileId && (string)classification["CatalogSourcePath"] == support.SourcePath && (string)classification["CatalogSourceSha256"] == support.SourceSha, "WALKABLE_REFERENCE:" + id);
                            support.Kind = (string)classification["Kind"]; scope.Walkables.Add(support);
                        }
                    }
                }
                Require(scope.Solids.Count > 0 && scope.Walkables.Any(s => s.Kind == "Terrain"), "EMPTY_GEOMETRY_SCOPE");
                scope.Top = scope.Solids.Max(s => s.Collider.bounds.max.y) + bodyHeight;
                scope.Bottom = scope.Solids.Min(s => s.Collider.bounds.min.y) - bodyHeight; return scope;
            }
            catch { scope.Dispose(); throw; }
        }
        static JObject Hit(Support s, RaycastHit hit) => new JObject {
            { "colliderId", (string)s.Source["Id"] }, { "tile", s.Tile }, { "kind", s.Kind ?? "Solid" }, { "point", P(hit.point) }, { "normal", P(hit.normal) },
            { "hitY", hit.point.y }, { "slopeDegrees", Vector3.Angle(hit.normal, Vector3.up) }, { "distanceFromRayOrigin", hit.distance }, { "triangleIndex", hit.triangleIndex },
            { "collisionScenePin", s.ScenePin.DeepClone() }, { "meshPin", s.MeshPin?.DeepClone() },
            { "catalogSourcePath", s.SourcePath }, { "catalogSourceSha256", s.SourceSha } };
        static bool Ray(Scope scope, Support support, Vector3 point, out RaycastHit hit)
            => support.Collider.Raycast(new Ray(new Vector3(point.x, scope.Top, point.z), Vector3.down), out hit, scope.Top - scope.Bottom);
        static bool Footprint(Scope scope, Vector3 point, float radius, float skin, JArray evidence)
        {
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4; var p = point + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
                var rows = new List<Tuple<Support, RaycastHit>>();
                foreach (var s in scope.Walkables) if (Ray(scope, s, p, out var h) && h.normal.y >= Mathf.Cos(45 * Mathf.Deg2Rad) && Mathf.Abs(h.point.y - point.y) <= radius + skin) rows.Add(Tuple.Create(s, h));
                var best = rows.OrderBy(r => Mathf.Abs(r.Item2.point.y - point.y)).FirstOrDefault();
                if (best == null) { evidence.Add(new JObject { { "offsetPoint", P(p) }, { "status", "NO_SAME_HEIGHT_WALKABLE_FOOTPRINT" } }); return false; }
                evidence.Add(Hit(best.Item1, best.Item2));
            }
            return true;
        }
        static bool CapsuleClear(Scope scope, CapsuleCollider capsule, Vector3 foot, float skin, out JObject blocker)
        {
            foreach (var s in scope.Solids)
                if (Physics.ComputePenetration(capsule, foot, Quaternion.identity, s.Collider, s.Collider.transform.position, s.Collider.transform.rotation, out var direction, out float depth) && depth > skin)
                { blocker = new JObject { { "colliderId", (string)s.Source["Id"] }, { "depth", depth }, { "direction", P(direction) }, { "collisionScenePin", s.ScenePin.DeepClone() } }; return false; }
            blocker = null; return true;
        }
        static Tuple<Support, RaycastHit> Walkable(Scope scope, Vector3 point, CapsuleCollider capsule, float skin, JObject proof)
        {
            proof["rayOrigin"] = P(new Vector3(point.x, scope.Top, point.z)); proof["rayDirection"] = P(Vector3.down); proof["rayDistance"] = scope.Top - scope.Bottom;
            var candidates = new List<Tuple<Support, RaycastHit>>(); var traces = new JArray(); proof["candidates"] = traces;
            foreach (var s in scope.Walkables) if (Ray(scope, s, point, out var hit)) candidates.Add(Tuple.Create(s, hit));
            foreach (var candidate in candidates.OrderByDescending(c => c.Item2.point.y).ThenBy(c => c.Item1.Kind == "Road" ? 0 : c.Item1.Kind == "Deck" ? 1 : c.Item1.Kind == "Floor" ? 2 : 3))
            {
                var s = candidate.Item1; var hit = candidate.Item2; var trace = Hit(s, hit); traces.Add(trace);
                if (hit.normal.y < Mathf.Cos(45 * Mathf.Deg2Rad)) { trace["rejected"] = "SLOPE_OVER_45"; continue; }
                var footprint = new JArray(); trace["footprint"] = footprint;
                if (!Footprint(scope, hit.point, capsule.radius, skin, footprint)) { trace["rejected"] = "INSUFFICIENT_FOOTPRINT"; continue; }
                if (!CapsuleClear(scope, capsule, hit.point, skin, out var blocker)) { trace["rejected"] = "CAPSULE_BLOCKED"; trace["blocker"] = blocker; continue; }
                proof["selected"] = trace.DeepClone(); return candidate;
            }
            proof["status"] = "NO_WALKABLE_SUPPORT_AT_GRID_POINT"; return null;
        }
        static Bounds UnionY(Bounds old, float lower, float upper)
        {
            lower = Mathf.Min(old.min.y, lower); upper = Mathf.Max(old.max.y, upper);
            if (lower == old.min.y && upper == old.max.y) return old;
            float center = (lower + upper) * .5f, extent = Mathf.Max(center - lower, upper - center);
            var result = old; result.center = new Vector3(old.center.x, center, old.center.z); result.extents = new Vector3(old.extents.x, extent, old.extents.z);
            // Outward float rounding only; no physical height margin beyond canonical layout offsets.
            for (int i = 0; (result.min.y > lower || result.max.y < upper) && i < 8; i++)
            { extent = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(extent) + 1); result.extents = new Vector3(old.extents.x, extent, old.extents.z); }
            Require(result.min.y <= lower && result.max.y >= upper, "OUTWARD_ROUNDING"); return result;
        }
        static S4TerritoryDefinition Definition(JObject territory, Bounds bounds)
        {
            var p = V(territory["GroundAnchor"]);
            // Exact float subtraction used by actual S4WorldServicesContent, then stored as doubles.
            return new S4TerritoryDefinition { Id = S1InventoryCatalog.DeterministicId(Guid.Parse(WorldIdText), "s4-territory:" + (string)territory["Id"]), Name = (string)territory["Name"], Shape = S4TerritoryShape.Cylinder,
                X = p.x, Y = p.y, Z = p.z, Radius = (float)territory["RadiusMeters"], LowerOffset = bounds.min.y - p.y, UpperOffset = bounds.max.y - p.y, UseGlobalBenefits = true, UseGlobalWindows = true, UseGlobalGeometry = false };
        }
        static JObject DomainProof(S4TerritoryDefinition definition, Vector3 point, bool expected)
        {
            bool contains = S4TerritoryRules.Contains(definition, point.x, point.y, point.z);
            // Minimal synthetic public-projection DTOs only. This is a predicate proof, not an admitted battle or durable state.
            var world = Guid.Parse(WorldIdText); var actor = S1InventoryCatalog.DeterministicId(world, "height69-probe-actor"); var group = S1InventoryCatalog.DeterministicId(world, "height69-probe-group"); var battle = S1InventoryCatalog.DeterministicId(world, "height69-probe-battle");
            var society = new S3SocietyState { ServerId = world, Groups = new List<S3SocietyGroup> { new S3SocietyGroup { Id = group, Members = new List<S3SocietyMember> { new S3SocietyMember { CharacterId = actor } } } } };
            var state = new S4TerritoryState { ServerId = world, Territories = new List<S4Territory> { new S4Territory { Definition = definition } }, Battles = new List<S4TerritoryBattle> { new S4TerritoryBattle { Id = battle, TerritoryId = definition.Id, AttackerGroupId = group, Status = S4TerritoryBattleStatus.Running, Progress = 12.5m } } };
            var context = new S4TerritoryContext { ServerId = world, CurrentActors = new List<S4TerritoryActor> { new S4TerritoryActor { CharacterId = actor, Connected = true, Alive = true, Conscious = true, X = point.x, Y = point.y, Z = point.z } } };
            var visible = S4TerritoryRules.VisibleProgress(state, society, actor, battle, context);
            Require(contains == expected && visible.HasValue == expected && (!expected || visible == 12.5m), "PRODUCT_CONTAINS_OR_VISIBLE_PROGRESS:" + definition.Name + ":" + point);
            return new JObject { { "point", P(point) }, { "expected", expected }, { "actualProductContains", contains }, { "actualProductVisibleProgress", visible.HasValue ? new JValue(visible.Value) : JValue.CreateNull() }, { "scope", "synthetic predicate DTO; no game/durable/admission claim" } };
        }
        static void Invariants(JObject before, JObject after, bool compact)
        {
            var a = (JObject)before.DeepClone(); var b = (JObject)after.DeepClone();
            foreach (JObject territory in (JArray)b["Territories"])
            {
                var old = ((JArray)a["Territories"]).Single(t => (string)t["Id"] == (string)territory["Id"]);
                var keep = territory["MeasuredBounds"]; territory["MeasuredBounds"] = old["MeasuredBounds"].DeepClone();
                // Only Y center/extent may differ: authored XZ/radius/IDs/anchors/count remain exact.
                var allowed = (JObject)keep.DeepClone(); allowed["m_Center"]["y"] = old["MeasuredBounds"]["m_Center"]["y"].DeepClone(); allowed["m_Extent"]["y"] = old["MeasuredBounds"]["m_Extent"]["y"].DeepClone();
                Require(JToken.DeepEquals(allowed, old["MeasuredBounds"]), "BOUNDS_XZ_CHANGED");
            }
            if (compact) { b["EvidenceManifest"] = a["EvidenceManifest"].DeepClone(); b["EvidenceManifestSha256"] = a["EvidenceManifestSha256"].DeepClone(); }
            Require(JToken.DeepEquals(a, b), "UNRELATED_MANIFEST_MUTATION");
        }
        [MenuItem("DevGame/S4/Repair69/1 Measure six territory heights create new")]
        public static void MeasureCreateNew()
        {
            EditorOnly(); var input = InputPins(); Pin(Previous + "/manifest-navigable.json", FullSha); Pin(Previous + "/manifest-runtime.json", RuntimeSha); Pin(ScenePath, SceneSha);
            Require(!Directory.Exists(Full(Output)), "OUTPUT_EXISTS");
            var before = Read(Previous + "/manifest-navigable.json"); var runtimeBefore = Read(Previous + "/manifest-runtime.json");
            var pins = Evidence(before); var layout = Read(LayoutPath); Require((string)before["LayoutSha256"] == Hash(Full(LayoutPath)), "CANONICAL_LAYOUT");
            Require((string)before["Surface"]["WorldId"] == WorldIdText && (string)before["Revision"] == "original-002" && ((JArray)before["Territories"]).Count == 6, "WORLD_SCOPE");
            Require(JToken.DeepEquals(before["Territories"], runtimeBefore["Territories"]), "FULL_COMPACT_TERRITORIES");
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath); var controller = player != null ? player.GetComponentInChildren<CharacterController>(true) : null;
            Require(controller != null && controller.height == 1.8f && controller.radius == .35f && controller.slopeLimit == 45 && controller.skinWidth == .03f && player.transform.lossyScale == Vector3.one, "ACTUAL_PLAYER_CAPSULE");
            var catalog = Read((string)before["NavigationSourceCatalog"]); Pin((string)before["NavigationSourceCatalog"], (string)before["NavigationSourceCatalogSha256"]);
            Directory.CreateDirectory(Full(Output));
            var report = new JObject { { "schema", "devgame-territory-height69-measurements-v1" }, { "previousFullSha256", FullSha }, { "previousRuntimeSha256", RuntimeSha }, { "layoutSha256", Hash(Full(LayoutPath)) }, { "playerPrefabSha256", Hash(Full(PlayerPath)) }, { "capsuleRadius", controller.radius }, { "capsuleHeight", controller.height }, { "skinWidth", controller.skinWidth }, { "slopeLimit", 45 }, { "oldIndividualRayEvidenceAvailable", false }, { "territories", new JArray() } };
            Scene scratch = default; GameObject query = null;
            try
            {
                // Saved owned entry first. No author/root/tile scene is saved by measurement.
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                scratch = SceneManager.CreateScene("S4Height69OwnedClearance", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                SceneManager.SetActiveScene(scratch); Require(SceneManager.GetActiveScene().handle == scratch.handle, "OWNED_CLEARANCE_SCENE_ACTIVE");
                query = new GameObject("Height69 actual-character capsule"); SceneManager.MoveGameObjectToScene(query, scratch);
                var capsule = query.AddComponent<CapsuleCollider>(); capsule.radius = controller.radius; capsule.height = controller.height; capsule.center = controller.center + Vector3.up * controller.skinWidth;
                var after = (JObject)before.DeepClone();
                foreach (JObject territory in (JArray)after["Territories"])
                {
                    string id = (string)territory["Id"], place = (string)territory["PlaceId"]; var center = V(territory["GroundAnchor"]); float radius = (float)territory["RadiusMeters"];
                    var canonical = ((JArray)layout["territories"]).Single(t => (string)t["id"] == id && (string)t["poi"] == place);
                    Require((float)canonical["radiusMeters"] == radius && (int)territory["MeasuredGroundSamples"] == 441, "CANONICAL_TERRITORY");
                    float lowerOffset = (float)canonical["minimumHeightOffset"], upperOffset = (float)canonical["maximumHeightOffset"];
                    Require(float.IsFinite(lowerOffset) && float.IsFinite(upperOffset) && upperOffset > lowerOffset, "CANONICAL_OFFSETS");
                    var old = B(territory["MeasuredBounds"]); var rows = new JArray(); var anchors = new JArray(); var deck = new JArray();
                    var item = new JObject { { "id", id }, { "place", place }, { "groundAnchor", P(center) }, { "oldBounds", territory["MeasuredBounds"].DeepClone() }, { "oldMeasuredGroundSamples", 441 }, { "minimumHeightOffset", lowerOffset }, { "maximumHeightOffset", upperOffset }, { "grid", rows }, { "measuredAnchors", anchors }, { "physicalDeckProbes", deck } }; ((JArray)report["territories"]).Add(item);
                    using var scope = LoadScope(before, catalog, input, pins, center, radius + capsule.radius, capsule.height);
                    item["rayTopAboveActualGeometry"] = scope.Top; item["rayBottomBelowActualGeometry"] = scope.Bottom;
                    item["collisionScenes"] = new JArray(scope.Scenes.Select(s => s.path));
                    var points = new List<Vector3>(); var terrainPoints = new List<Vector3>();
                    for (int z = Mathf.CeilToInt(-radius / 5); z <= radius / 5; z++) for (int x = Mathf.CeilToInt(-radius / 5); x <= radius / 5; x++)
                    {
                        if (x * x * 25 + z * z * 25 > radius * radius) continue;
                        var sample = new Vector3(center.x + x * 5, 0, center.z + z * 5); var row = new JObject { { "gridX", x }, { "gridZ", z } }; rows.Add(row);
                        var terrain = scope.Walkables.Where(s => s.Kind == "Terrain").Select(s => Ray(scope, s, sample, out var h) ? Tuple.Create(s, h) : null).Where(t => t != null).OrderByDescending(t => t.Item2.point.y).FirstOrDefault();
                        Require(terrain != null, "TERRAIN_REINSPECTION_MISSING:" + id + ":" + x + ":" + z);
                        row["terrainReinspection"] = Hit(terrain.Item1, terrain.Item2); terrainPoints.Add(terrain.Item2.point);
                        var selected = Walkable(scope, sample, capsule, controller.skinWidth, row); if (selected != null) points.Add(selected.Item2.point);
                    }
                    Require(rows.Count == 441 && terrainPoints.Count == 441 && points.Count > 0, "GRID441");
                    foreach (JObject anchor in ((JArray)before["Anchors"]).Where(a => (string)a["PlaceId"] == place && ((string)a["Kind"] == "place-ground" || (string)a["Kind"] == "search-source-candidate") && InRadius(V(a["Position"]), center, radius)))
                    {
                        Require((bool)anchor["GeometricallyMeasured"], "UNMEASURED_ANCHOR"); var point = V(anchor["Position"]); var source = scope.Walkables.SingleOrDefault(s => (string)s.Source["Id"] == (string)anchor["ColliderId"] && (string)s.Source["ScenePath"] == (string)anchor["CollisionScene"]);
                        Require(source != null && Ray(scope, source, point, out _), "ANCHOR_SOURCE"); Ray(scope, source, point, out var hit);
                        Require(Vector3.Distance(hit.point, point) < .05f && hit.normal.y >= Mathf.Cos(45 * Mathf.Deg2Rad), "ANCHOR_SUPPORT");
                        var anchorProof = new JObject { { "anchor", anchor.DeepClone() }, { "actualSupport", Hit(source, hit) } }; anchors.Add(anchorProof);
                        var footprint = new JArray(); anchorProof["footprint"] = footprint;
                        Require(Footprint(scope, hit.point, capsule.radius, controller.skinWidth, footprint) && CapsuleClear(scope, capsule, hit.point, controller.skinWidth, out _), "ANCHOR_CLEARANCE:" + (string)anchor["Id"]);
                        points.Add(point);
                    }
                    Require(anchors.Count >= 1 && anchors.Any(a => (string)a["anchor"]["Kind"] == "place-ground"), "GROUND_ANCHOR_REQUIRED");
                    if (place == "river-bridge") foreach (float dx in new[] { -40f, 0f, 40f })
                    {
                        var point = center + Vector3.right * dx;
                        var hits = scope.Walkables.Where(s => s.Kind == "Deck").Select(s => Ray(scope, s, point, out var h) ? Tuple.Create(s, h) : null).Where(t => t != null).OrderByDescending(t => t.Item2.point.y).ToArray();
                        Require(hits.Length > 0, "EXPLICIT_PHYSICAL_BRIDGE_DECK"); var hit = hits[0]; var proof = Hit(hit.Item1, hit.Item2); deck.Add(proof);
                        var footprint = new JArray(); proof["footprint"] = footprint;
                        Require(hit.Item2.normal.y >= Mathf.Cos(45 * Mathf.Deg2Rad) && Footprint(scope, hit.Item2.point, capsule.radius, controller.skinWidth, footprint) && CapsuleClear(scope, capsule, hit.Item2.point, controller.skinWidth, out _), "DECK_WALKABLE"); points.Add(hit.Item2.point);
                    }
                    var corrected = UnionY(old, points.Min(p => p.y) + lowerOffset, points.Max(p => p.y) + upperOffset);
                    territory["MeasuredBounds"]["m_Center"]["y"] = corrected.center.y; territory["MeasuredBounds"]["m_Extent"]["y"] = corrected.extents.y;
                    var definition = Definition(territory, corrected); var oldDefinition = Definition(territory, old); var domain = new JArray(); item["productProofs"] = domain;
                    foreach (var point in points.Concat(terrainPoints)) Require(S4TerritoryRules.Contains(definition, point.x, point.y, point.z), "SELECTED_OR_OLD_GROUND_OUTSIDE");
                    foreach (var point in anchors.Select(a => V(a["anchor"]["Position"])).Concat(deck.Select(a => V(a["point"]))))
                    { var proof = DomainProof(definition, point, true); proof["oldProductContains"] = S4TerritoryRules.Contains(oldDefinition, point.x, point.y, point.z); domain.Add(proof); }
                    domain.Add(DomainProof(definition, new Vector3(center.x, (float)(definition.Y + definition.UpperOffset) + controller.skinWidth, center.z), false));
                    domain.Add(DomainProof(definition, new Vector3(center.x, (float)(definition.Y + definition.LowerOffset) - controller.skinWidth, center.z), false));
                    domain.Add(DomainProof(definition, center + Vector3.right * (radius + controller.skinWidth), false));
                    item["newBounds"] = territory["MeasuredBounds"].DeepClone(); item["newMinimumY"] = corrected.min.y; item["newMaximumY"] = corrected.max.y; item["supportPointsUsedForEnvelope"] = points.Count; item["walkableGridSamples"] = rows.Count(r => r["selected"] != null); item["explicitAnchorSamples"] = anchors.Count; item["deckSamples"] = deck.Count; item["unwalkableGridPoints"] = rows.Count(r => r["selected"] == null); item["terrainReinspectionCount"] = terrainPoints.Count;
                }
                Invariants(before, after, false); var compact = (JObject)runtimeBefore.DeepClone(); compact["Territories"] = after["Territories"].DeepClone();
                // Finish every measurement/domain/invariant check before publishing manifests.
                Require(!EditorApplication.isPlayingOrWillChangePlaymode, "EDITOR_ONLY");
                for (int i = 0; i < SceneManager.sceneCount; i++) if (SceneManager.GetSceneAt(i).handle != scratch.handle) Require(!SceneManager.GetSceneAt(i).isDirty, "FOREIGN_SCENE_DIRTY");
                InputPins(); Evidence(before);
                string fullText = after.ToString(Newtonsoft.Json.Formatting.Indented); string fullDigest;
                using (var digest = SHA256.Create()) fullDigest = string.Concat(digest.ComputeHash(Utf8.GetBytes(fullText)).Select(b => b.ToString("x2")));
                compact["EvidenceManifest"] = Output + "/manifest-navigable.json"; compact["EvidenceManifestSha256"] = fullDigest; Invariants(runtimeBefore, compact, true);
                NewJson(Output + "/MEASUREMENTS.json", report); NewJson(Output + "/manifest-navigable.json", after);
                Require(Hash(Full(Output + "/manifest-navigable.json")) == fullDigest, "WRITTEN_FULL_HASH"); NewJson(Output + "/manifest-runtime.json", compact);
                NewJson(Output + "/RECEIPT.json", new JObject { { "schema", "devgame-territory-height69-receipt-v1" }, { "status", "MEASURED_NOT_GAME_PASS" }, { "generatedUtc", DateTime.UtcNow.ToString("O") }, { "world", WorldIdText }, { "oldFullSha256", FullSha }, { "oldRuntimeSha256", RuntimeSha }, { "manifest", Output + "/manifest-runtime.json" }, { "manifestSha256", Hash(Full(Output + "/manifest-runtime.json")) }, { "fullSha256", Hash(Full(Output + "/manifest-navigable.json")) }, { "measurementsSha256", Hash(Full(Output + "/MEASUREMENTS.json")) }, { "pinsSha256", PinsSha }, { "territories", new JArray(((JArray)report["territories"]).Select(t => new JObject { { "id", t["id"].DeepClone() }, { "minY", t["newMinimumY"].DeepClone() }, { "maxY", t["newMaximumY"].DeepClone() }, { "grid", 441 } })) }, { "sourcePinsUnchanged", true }, { "geometryAndNavigationUnchanged", true }, { "sceneNotYetRebound", true }, { "sourceSceneSaved", false } });
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); Debug.Log("S4_HEIGHT69_MEASURED " + Output);
            }
            catch (Exception error) { NewJson(Output + "/MEASUREMENTS-PARTIAL.json", report); NewJson(Output + "/FAIL.json", new JObject { { "error", error.ToString() }, { "sceneSaved", false }, { "outputRetained", true } }); throw; }
            finally { if (query != null) Object.DestroyImmediate(query); if (scratch.IsValid() && scratch.isLoaded) EditorSceneManager.CloseScene(scratch, true); }
        }
        [MenuItem("DevGame/S4/Repair69/2 Bind measured manifest to exact own scene")]
        public static void BindMeasuredManifest()
        {
            EditorOnly(); InputPins(); Require(File.Exists(Full(Output + "/RECEIPT.json")) && !File.Exists(Full(Output + "/FAIL.json")) && !File.Exists(Full(Output + "/SCENE_BIND_RECEIPT.json")) && !File.Exists(Full(Output + "/SCENE_BIND_FAIL.json")) && !Directory.Exists(Full(Output + "/SceneBefore")), "BIND_PRECONDITION");
            Pin(ScenePath, SceneSha); Require(AssetDatabase.AssetPathToGUID(ScenePath) == SceneGuid, "SCENE_GUID");
            var receipt = Read(Output + "/RECEIPT.json"); string expected = (string)receipt["manifestSha256"];
            Pin(Output + "/manifest-runtime.json", expected); Pin(Output + "/manifest-navigable.json", (string)receipt["fullSha256"]); Pin(Output + "/MEASUREMENTS.json", (string)receipt["measurementsSha256"]);
            var compact = Read(Output + "/manifest-runtime.json"); var full = Read(Output + "/manifest-navigable.json");
            Invariants(Read(Previous + "/manifest-runtime.json"), compact, true); Invariants(Read(Previous + "/manifest-navigable.json"), full, false); Evidence(full);
            Require((string)compact["EvidenceManifest"] == Output + "/manifest-navigable.json" && (string)compact["EvidenceManifestSha256"] == (string)receipt["fullSha256"] && JToken.DeepEquals(compact["Territories"], full["Territories"]), "NEW_MANIFEST_PAIR");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            string oldGuid = AssetDatabase.AssetPathToGUID(Previous + "/manifest-runtime.json"), newGuid = AssetDatabase.AssetPathToGUID(Output + "/manifest-runtime.json");
            Require(!string.IsNullOrEmpty(oldGuid) && !string.IsNullOrEmpty(newGuid) && oldGuid != newGuid, "MANIFEST_GUIDS");
            var manifest = AssetDatabase.LoadAssetAtPath<TextAsset>(Output + "/manifest-runtime.json"); Require(manifest != null, "NEW_MANIFEST_IMPORTED");
            string before = File.ReadAllText(Full(ScenePath)), bootstrapGuid = AssetDatabase.AssetPathToGUID("Assets/DevGame/S1/Runtime/S4WorldBootstrap.cs");
            Require(File.ReadAllBytes(Full(ScenePath)).SequenceEqual(Utf8.GetBytes(before)), "SCENE_ENCODING");
            var blocks = Regex.Matches(before, @"(?ms)^--- !u!114 &[^\r\n]+\r?\n.*?(?=^--- !u!|\z)").Cast<Match>().Where(m => m.Value.Contains("guid: " + bootstrapGuid + ",")).ToArray();
            Require(blocks.Length == 1, "BOOTSTRAP_BLOCK"); var block = blocks[0];
            string oldReference = "  OriginalManifest: {fileID: 4900000, guid: " + oldGuid + ", type: 3}", newReference = "  OriginalManifest: {fileID: 4900000, guid: " + newGuid + ", type: 3}";
            string oldHashLine = "  ExpectedManifestSha256: " + RuntimeSha, newHashLine = "  ExpectedManifestSha256: " + expected;
            Require(block.Value.Split(new[] { oldReference }, StringSplitOptions.None).Length == 2 && block.Value.Split(new[] { oldHashLine }, StringSplitOptions.None).Length == 2, "EXACT_OLD_BOOTSTRAP_FIELDS");
            string changed = block.Value.Replace(oldReference, newReference).Replace(oldHashLine, newHashLine);
            string after = before.Substring(0, block.Index) + changed + before.Substring(block.Index + block.Length);
            Require(after.Replace(newReference, oldReference).Replace(newHashLine, oldHashLine) == before, "ONLY_TWO_FIELDS");
            Directory.CreateDirectory(Full(Output + "/SceneBefore")); File.Copy(Full(ScenePath), Full(Output + "/SceneBefore/scene-before.yaml.txt"), false); File.Copy(Full(ScenePath + ".meta"), Full(Output + "/SceneBefore/scene-before.meta.txt"), false);
            string metaBefore = Hash(Full(ScenePath + ".meta"));
            try
            {
                // Close owned target without saving; never SaveScene the authoring S3 scene.
                EditorSceneManager.OpenScene(AuthorScene, OpenSceneMode.Single); Pin(ScenePath, SceneSha);
                string temporary = Full(Output + "/SceneReplacement.tmp"); File.WriteAllText(temporary, after, Utf8); File.Replace(temporary, Full(ScenePath), null);
                AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceSynchronousImport); var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var bootstraps = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<S4WorldBootstrap>(true)).ToArray();
                Require(bootstraps.Length == 1 && bootstraps[0].OriginalManifest == manifest && bootstraps[0].ExpectedManifestSha256 == expected && bootstraps[0].ExpectedRevision == "original-002" && !scene.isDirty, "IMPORTED_BOOTSTRAP");
                Require(Hash(Full(ScenePath + ".meta")) == metaBefore && AssetDatabase.AssetPathToGUID(ScenePath) == SceneGuid && File.ReadAllText(Full(ScenePath)) == after, "SCENE_OTHER_DATA_OR_GUID_CHANGED");
                // Every original product/author dependency remains pinned; only the explicitly owned root scene changes.
                var checks = Read(PinsPath); foreach (var row in (JArray)checks["Inputs"]) if ((string)row["Path"] != ScenePath) Pin((string)row["Path"], (string)row["Sha256"]); Evidence(full);
                NewJson(Output + "/SCENE_BIND_RECEIPT.json", new JObject { { "schema", "devgame-territory-height69-scene-bind-v1" }, { "scene", ScenePath }, { "beforeSha256", SceneSha }, { "afterSha256", Hash(Full(ScenePath)) }, { "sceneGuid", SceneGuid }, { "sceneMetaSha256", metaBefore }, { "oldManifestSha256", RuntimeSha }, { "newManifestSha256", expected }, { "changedSerializedFields", new JArray("S4WorldBootstrap.OriginalManifest", "S4WorldBootstrap.ExpectedManifestSha256") }, { "allOtherSceneBytesPreserved", true }, { "authorSceneSaved", false }, { "runtimeInitialized", false }, { "gamePass", false } });
            }
            catch (Exception error) { NewJson(Output + "/SCENE_BIND_FAIL.json", new JObject { { "error", error.ToString() }, { "actualSceneSha256", Hash(Full(ScenePath)) }, { "originalScenePreimage", Output + "/SceneBefore/scene-before.yaml.txt" }, { "automaticRollback", false } }); throw; }
        }
    }
}
