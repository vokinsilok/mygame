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
    // One explicit authoring transaction. Does not initialize bootstrap, network, world, inventory or DB.
    public static class S4ZoneHostBindings71
    {
        const string ScenePath = "Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity";
        const string AuthorScene = "Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
        const string Config = "Assets/DevGame/S4/HostContent/host-071";
        const string Output = "Assets/DevGame/S4/HostBindings/host-072";
        const string ContainerName = "S4ZoneHostBindings71";
        const string PlanSha = "68c20f222d8b9631cc179cd8cfe7f25a4f2c7e14d45e285c10db48c5da5d121a";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        static string Project => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
        static string Full(string path)
        {
            string root = path.StartsWith("repo:", StringComparison.Ordinal) ? Repo : Project;
            string relative = path.StartsWith("repo:", StringComparison.Ordinal) ? path.Substring(5) : path;
            Require(relative.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("repo:", StringComparison.Ordinal), "PATH_SCOPE");
            string full = Path.GetFullPath(Path.Combine(root, relative)); Require(full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal), "PATH_ESCAPE"); return full;
        }
        static void Require(bool value, string reason) { if (!value) throw new InvalidDataException("S4_HOST71_" + reason); }
        static string Hash(string path) { using var h = SHA256.Create(); using var s = File.OpenRead(path); return string.Concat(h.ComputeHash(s).Select(b => b.ToString("x2"))); }
        static void Pin(string asset, string digest) => Require(File.Exists(Full(asset)) && Hash(Full(asset)) == digest, "PIN:" + asset);
        static JObject Read(string asset) => JObject.Parse(File.ReadAllText(Full(asset)));
        static void NewJson(string asset, JToken value) { using var f = new FileStream(Full(asset), FileMode.CreateNew, FileAccess.Write); using var w = new StreamWriter(f, Utf8); w.Write(value.ToString(Newtonsoft.Json.Formatting.Indented)); }
        static Vector3 V(JToken t) => new Vector3((float)t["x"], (float)t["y"], (float)t["z"]);
        static Vector3 Z(S4ZonePoint p) => new Vector3(p.X, p.Y, p.Z);
        static JObject P(Vector3 p) => new JObject { { "x", p.x }, { "y", p.y }, { "z", p.z } };
        static string Hierarchy(Transform t) => t.parent == null ? t.name : Hierarchy(t.parent) + "/" + t.name;
        static string ColliderId(Collider c) => Hierarchy(c.transform) + "/collider-" + Array.IndexOf(c.GetComponents<Collider>(), c);
        static IEnumerable<T> Components<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true));
        static void EditorOnly() { Require(!EditorApplication.isPlayingOrWillChangePlaymode, "EDITOR_ONLY"); for (int i = 0; i < SceneManager.sceneCount; i++) Require(!SceneManager.GetSceneAt(i).isDirty, "UNSAVED_SCENE"); }
        static JObject Plan(bool sceneBefore)
        {
            Pin(Config + "/BindingsPlan.json", PlanSha); var p = Read(Config + "/BindingsPlan.json");
            foreach (var row in (JArray)p["Inputs"]) if (sceneBefore || (string)row["Path"] != ScenePath) Pin((string)row["Path"], (string)row["Sha256"]);
            foreach (var row in (JArray)p["ProposedConfigPins"]) Pin((string)row["Path"], (string)row["Sha256"]);
            Require(LayerMask.NameToLayer("Default") == 0 && LayerMask.NameToLayer("Ignore Raycast") == 2 && (int)p["OpaqueLayers"] == 1 && (int)p["BuildingLayers"] == 1, "REAL_LAYER_BINDING"); return p;
        }
        static S1Game Game(Scene scene)
        {
            var games = Components<S1Game>(scene).ToArray(); Require(games.Length == 1, "ONE_GAME_ROOT"); var g = games[0];
            Require(g.GetComponents<S4WorldBootstrap>().Length == 1 && g.GetComponents<S4PopulationContent>().Length == 1 && g.GetComponents<S4VehicleContent>().Length == 1 && g.GetComponents<S4WorldPropContent>().Length == 1 && g.GetComponents<S4WorldServicesContent>().Length == 1, "EXISTING_SHARED_CONTENT_ROOT"); return g;
        }
        static uint Seed(Guid world, string purpose) { uint s = BitConverter.ToUInt32(S1InventoryCatalog.DeterministicId(world, purpose).ToByteArray(), 0); return s == 0 ? 1 : s; }

        // Callable by Root Readiness or its actual play-mode preflight. No scene open/save or runtime initialization.
        public static JObject ValidateLoadedHost(S1Game game)
        {
            var plan = Plan(false); Require(game != null, "GAME_REQUIRED"); var hosts = game.GetComponents<S4ZoneHostContent>(); Require(hosts.Length == 1, "ONE_HOST_ON_GAME_ROOT"); var host = hosts[0];
            Require(host.ZoneDefinition == AssetDatabase.LoadAssetAtPath<TextAsset>(Config + "/ZoneDefinition.json") && host.ClimateProfile == AssetDatabase.LoadAssetAtPath<TextAsset>(Config + "/ClimateProfile.json") && host.OpaqueLayers.value == (int)plan["OpaqueLayers"] && host.BuildingLayers.value == (int)plan["BuildingLayers"], "HOST_REFS_MASKS");
            var bootstrap = game.GetComponent<S4WorldBootstrap>(); Require(bootstrap != null && bootstrap.OriginalManifest == AssetDatabase.LoadAssetAtPath<TextAsset>((string)plan["RuntimeManifest"]) && bootstrap.ExpectedManifestSha256 == (string)plan["RuntimeSha256"] && bootstrap.ExpectedRevision == "original-002", "BOOTSTRAP_UNCHANGED");
            var definition = host.ReadDefinition(); Require(game.artifact != null && Vector3.Distance(game.artifact.position, Z(definition.LegacyPosition)) < .0001f, "EXACT_EXISTING_LEGACY_TRANSFORM");
            var world = Guid.Parse((string)plan["WorldId"]); var zone = host.CreateZone(world, Seed(world, "s4-zone-seed"), 0); zone.Validate();
            Require(zone.Fields.Count == 4 && zone.Anomalies.Count == 4 && zone.Fields.All(f => f.Items.Count == 0) && zone.Artifacts.Count == 0 && !zone.LegacyFieldImported && zone.Anomalies.Select(a => a.Family).Distinct().Count() == 4 && zone.Fields.Count(f => f.Id == definition.LegacyFieldId) == 1, "EMPTY_STOCK_REAL_ZONE_DEFINITION");
            var visuals = game.GetComponent<S4ZonePresentation>(); Require(visuals != null && visuals.Families.Length == 4 && visuals.Families.Select(f => f.Family).Distinct().Count() == 4 && visuals.Families.All(f => f.Template != null && f.Template.Root != null && f.Template.Rest != null && f.Template.Preparation != null && f.Template.Triggered != null && f.Template.Recovery != null && f.Template.IdleSound != null && f.Template.TriggerSound != null), "ACTUAL_FOUR_AUTHORED_VFX_FAMILIES");
            var climate = host.ReadClimate(); S4ClimateRules.Validate(climate); var state = S4ClimateRules.Create(world, Seed(world, "s4-climate-seed"), climate);
            var manifest = Read((string)plan["RuntimeManifest"]); Require((string)manifest["Surface"]["WorldId"] == (string)plan["WorldId"] && (string)manifest["Revision"] == bootstrap.ExpectedRevision, "MANIFEST_WORLD_REVISION"); foreach (var a in (JArray)manifest["Anchors"]) { var p = V(a["Position"]); S4ClimateRules.Sample(state, climate, p.x, p.y, p.z); }
            Require(climate.Weather.Count == 8 && climate.DayMilliseconds == 10800000 && climate.NightMilliseconds == 3600000 && climate.Regions.Count == 1, "CANONICAL_EXPLICIT_AUTUMN_CLIMATE");
            var container = game.transform.Find(ContainerName); Require(container != null && container.childCount == 4 && container.GetComponents<Component>().Length == 1, "OWN_MARKER_CONTAINER");
            var markerBoxes = new List<BoxCollider>();
            foreach (var entry in (JArray)plan["Markers"])
            {
                var child = container.Find((string)entry["Id"]); var box = child != null ? child.GetComponent<BoxCollider>() : null;
                Require(box != null && child.GetComponents<Component>().Length == 2 && box.enabled && box.isTrigger && child.gameObject.activeInHierarchy && child.gameObject.layer == 2 && child.gameObject.scene == game.gameObject.scene && child.gameObject.scene.GetPhysicsScene() == game.gameObject.scene.GetPhysicsScene() && Vector3.Distance(child.position, V(entry["Center"])) < .002f && child.rotation == Quaternion.identity && child.lossyScale == Vector3.one && box.center == Vector3.zero && Vector3.Distance(box.size, V(entry["Size"])) < .002f, "OWN_TRIGGER_BINDING:" + (string)entry["Id"]); markerBoxes.Add(box);
            }
            var chargerEntries = ((JArray)plan["Markers"]).Where(m => (string)m["Role"] == "PoweredCharger").ToArray(); Require(host.PoweredChargers.Length == chargerEntries.Length && host.PoweredChargers.Length == 2, "CHARGER_COUNT");
            for (int i = 0; i < chargerEntries.Length; i++) Require(host.PoweredChargers[i] == container.Find((string)chargerEntries[i]["Id"]).GetComponent<BoxCollider>(), "EXACT_CHARGER_REF");
            var exposureEntries = ((JArray)plan["Markers"]).Where(m => (string)m["Role"] == "Exposure").ToArray(); Require(host.ExposureVolumes.Length == exposureEntries.Length && host.ExposureVolumes.Length == 2, "EXPOSURE_COUNT");
            for (int i = 0; i < exposureEntries.Length; i++) Require(host.ExposureVolumes[i] != null && host.ExposureVolumes[i].Volume == container.Find((string)exposureEntries[i]["Id"]).GetComponent<BoxCollider>() && host.ExposureVolumes[i].RadiationPerSecond == (float)exposureEntries[i]["RadiationPerSecond"] && host.ExposureVolumes[i].PsiPerSecond == (float)exposureEntries[i]["PsiPerSecond"], "EXACT_EXPOSURE_REF_RATE");
            Require(!game.GetComponentsInChildren<Collider>(true).Any(c => c.enabled && c.gameObject.activeInHierarchy && !c.isTrigger), "NO_ROOT_SOLID_COLLISION_OWNER");
            return new JObject { { "status", "HOST_CONTENT_VALIDATED_NOT_GAME_PASS" }, { "anomalyFamilies", 4 }, { "emptyFields", 4 }, { "authoredItems", 0 }, { "legacyPosition", P(Z(definition.LegacyPosition)) }, { "chargers", 2 }, { "exposureVolumes", 2 }, { "weatherProfiles", 8 }, { "climateAnchorSamples", ((JArray)manifest["Anchors"]).Count }, { "DBOrBootstrapInitialization", false } };
        }
        static JArray ProvePhysicalInputs(JObject plan)
        {
            var records = ((JArray)plan["SupportAnchors"]).Concat((JArray)plan["Markers"]).ToArray(); var proof = new JArray();
            foreach (var group in records.GroupBy(r => (string)r["Source"]["ScenePath"]))
            {
                Require(!SceneManager.GetSceneByPath(group.Key).isLoaded, "FOREIGN_TILE_ALREADY_OPEN"); var scene = EditorSceneManager.OpenScene(group.Key, OpenSceneMode.Additive);
                try
                {
                    Physics.SyncTransforms(); var solids = Components<Collider>(scene).Where(c => c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy).ToArray(); Require(solids.Length > 0 && solids.All(c => c.gameObject.layer == 0), "ACTUAL_OPAQUE_BUILDING_LAYER0");
                    foreach (var row in group)
                    {
                        var source = row["Source"]; var found = solids.Where(c => ColliderId(c) == (string)row["ActualHierarchy"]).ToArray(); Require(found.Length == 1, "EXACT_PHYSICAL_SOURCE:" + (string)source["Id"]); var c = found[0];
                        var b = source["WorldBounds"]; Require(Vector3.Distance(c.bounds.center, V(b["m_Center"])) < .002f && Vector3.Distance(c.bounds.extents, V(b["m_Extent"])) < .002f, "SOURCE_BOUNDS");
                        if (c is MeshCollider mesh) Require(AssetDatabase.GetAssetPath(mesh.sharedMesh) == (string)source["MeshAssetPath"], "SOURCE_MESH");
                        else Require(c is BoxCollider box && (string)source["Shape"] == "Box" && Vector3.Distance(box.size, V(source["Size"])) < .002f, "SOURCE_BOX");
                        var position = V(row["Anchor"]["Position"]); var supportId = (string)row["Anchor"]["ColliderId"]; var support = solids.SingleOrDefault(v => ColliderId(v) == supportId); Require(support != null, "MEASURED_SUPPORT_REF");
                        float top = solids.Max(v => v.bounds.max.y) + 1.8f, bottom = solids.Min(v => v.bounds.min.y) - 1.8f;
                        bool globalHit=support.Raycast(new Ray(new Vector3(position.x,top,position.z),Vector3.down),out var global,top-bottom);
                        // A preserved building mesh can contain both floor and roof. Prove the
                        // recorded support itself, rather than substituting its topmost surface.
                        bool localHit=support.Raycast(new Ray(position+Vector3.up*.1f,Vector3.down),out var hit,.2f);
                        Require(localHit && Vector3.Distance(hit.point,position)<.05f && hit.normal.y>=Mathf.Cos(45*Mathf.Deg2Rad),
                            "ACTUAL_MEASURED_SUPPORT:"+row["Anchor"]["Id"]+":expected="+position+":local="+(localHit?hit.point.ToString():"MISS")+":top="+(globalHit?global.point.ToString():"MISS"));
                        var item = new JObject { { "sourceId", (string)source["Id"] }, { "actualHierarchy", ColliderId(c) }, { "scene", group.Key }, { "sceneSha256", Hash(Full(group.Key)) }, { "anchor", row["Anchor"].DeepClone() }, { "hit", P(hit.point) }, { "slope", Vector3.Angle(hit.normal, Vector3.up) }, { "layer", c.gameObject.layer } };
                        item["pointProbeOrigin"]=P(position+Vector3.up*.1f);item["pointProbeDistance"]=.2f;item["globalTopDownHit"]=globalHit?(JToken)P(global.point):JValue.CreateNull();
                        if ((string)row["Role"] == "PoweredCharger")
                        {
                            // Endpoint above the existing counter, so the counter cannot occlude its own charging point.
                            var closest = new Bounds(V(row["Center"]), V(row["Size"])).ClosestPoint(position); Require(Vector3.Distance(position, closest) <= 2.5f && closest.y > c.bounds.max.y, "CHARGER_COUNTER_TOP_REACH");
                            var from = position + Vector3.up; var to = closest + Vector3.up * .05f; var ray = new Ray(from, (to - from).normalized); float distance = Vector3.Distance(from, to);
                            Require(!solids.Any(v => v.Raycast(ray, out _, distance)), "CHARGER_REAL_LINE_OF_SIGHT"); item["chargerLineOfSight"] = true;
                        }
                        proof.Add(item);
                    }
                    Require(!scene.isDirty, "SOURCE_TILE_DIRTY");
                }
                finally { EditorSceneManager.CloseScene(scene, true); }
            }
            return proof;
        }
        sealed class Block { public string Id, Type, Text; }
        static Dictionary<string, Block> Blocks(string text) => Regex.Matches(text, @"(?ms)^--- !u!(\d+) &([^ \r\n]+)[^\r\n]*\r?\n.*?(?=^--- !u!|\z)").Cast<Match>().Select(m => new Block { Type = m.Groups[1].Value, Id = m.Groups[2].Value, Text = m.Value }).ToDictionary(b => b.Id, StringComparer.Ordinal);
        static string LocalId(Object value) { var parts = GlobalObjectId.GetGlobalObjectIdSlow(value).ToString().Split('-'); Require(parts.Length == 5 && parts[1] == "2" && parts[3] != "0", "EXISTING_LOCAL_ID"); return parts[3]; }
        static string Only(Dictionary<string, Block> blocks, string type, string pattern) { var rows = blocks.Values.Where(b => b.Type == type && Regex.IsMatch(b.Text, pattern, RegexOptions.Multiline)).ToArray(); Require(rows.Length == 1, "ONE_NEW_OBJECT:" + pattern); return rows[0].Id; }
        static string RemoveLine(string text, string line) { Require(text.Split(new[] { line }, StringSplitOptions.None).Length == 2, "ONE_APPENDED_REFERENCE"); return text.Replace(line, ""); }
        static JObject SceneDelta(string before, string after, string gameId, string transformId, JObject plan)
        {
            var old = Blocks(before); var next = Blocks(after); string nl = before.Contains("\r\n") ? "\r\n" : "\n";
            Require(before.Substring(0, before.IndexOf("--- !u!", StringComparison.Ordinal)) == after.Substring(0, after.IndexOf("--- !u!", StringComparison.Ordinal)), "SCENE_HEADER");
            string hostGuid = AssetDatabase.AssetPathToGUID("Assets/DevGame/S1/Runtime/S4ZoneHostContent.cs"); string hostId = Only(next, "114", @"^  m_Script: .*guid: " + hostGuid + @",");
            string containerGo = Only(next, "1", "^  m_Name: " + ContainerName + "\\r?$"); string containerTransform = Only(next, "4", @"^  m_GameObject: \{fileID: " + containerGo + @"\}\r?$");
            var added = new HashSet<string> { hostId, containerGo, containerTransform };
            foreach (var marker in (JArray)plan["Markers"])
            {
                string go = Only(next, "1", "^  m_Name: " + Regex.Escape((string)marker["Id"]) + "\\r?$"); added.Add(go); added.Add(Only(next, "4", @"^  m_GameObject: \{fileID: " + go + @"\}\r?$")); added.Add(Only(next, "65", @"^  m_GameObject: \{fileID: " + go + @"\}\r?$"));
            }
            Require(added.Count == 15 && added.SetEquals(next.Keys.Except(old.Keys)) && old.Keys.All(next.ContainsKey), "ONLY_FIFTEEN_ADDED_SERIALIZED_OBJECTS");
            foreach (var block in old.Values)
            {
                string actual = next[block.Id].Text;
                if (block.Id == gameId) actual = RemoveLine(actual, "  - component: {fileID: " + hostId + "}" + nl);
                if (block.Id == transformId) { actual = RemoveLine(actual, "  - {fileID: " + containerTransform + "}" + nl); if (block.Text.Contains("  m_Children: []" + nl)) actual = actual.Replace("  m_Children:" + nl, "  m_Children: []" + nl); }
                Require(actual == block.Text, "EXISTING_SCENE_BLOCK_CHANGED:" + block.Id);
            }
            return new JObject { { "existingBlocksUnchanged", old.Count }, { "allowedExistingChanges", new JArray("GameRoot.m_Component append S4ZoneHostContent", "GameRoot.Transform.m_Children append S4ZoneHostBindings71") }, { "newSerializedObjects", new JArray(added.OrderBy(s => s, StringComparer.Ordinal)) }, { "allOtherExistingBlockBytesExact", true } };
        }
        [MenuItem("DevGame/S4/Host71/Create missing host binding")]
        public static void CreateMissingBindings()
        {
            EditorOnly(); var plan = Plan(true); Require(!Directory.Exists(Full(Output)), "OUTPUT_EXISTS"); var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); var game = Game(scene);
            Require(game.GetComponents<S4ZoneHostContent>().Length == 0 && game.transform.Find(ContainerName) == null && Components<S4ZoneHostContent>(scene).Count() == 0, "ONLY_MISSING_HOST_ALLOWED");
            Require(AssetDatabase.AssetPathToGUID(ScenePath) == (string)plan["SceneGuid"], "SCENE_GUID"); string before = File.ReadAllText(Full(ScenePath)); Require(File.ReadAllBytes(Full(ScenePath)).SequenceEqual(Utf8.GetBytes(before)), "SCENE_UTF8");
            string gameId = LocalId(game.gameObject), transformId = LocalId(game.transform), metaSha = Hash(Full(ScenePath + ".meta")); Directory.CreateDirectory(Full(Output));
            File.Copy(Full(ScenePath), Full(Output + "/scene-before.yaml.txt"), false); File.Copy(Full(ScenePath + ".meta"), Full(Output + "/scene-before.meta.txt"), false);
            var receipt = new JObject { { "schema", "devgame-s4-zone-host-binding71-v1" }, { "sceneBeforeSha256", (string)plan["SceneBeforeSha256"] }, { "world", (string)plan["WorldId"] }, { "planSha256", PlanSha } };
            try
            {
                receipt["physicalInputs"] = ProvePhysicalInputs(plan); Require(!scene.isDirty, "SOURCE_MEASUREMENTS_CHANGED_ROOT"); SceneManager.SetActiveScene(scene); Require(SceneManager.GetActiveScene().handle == scene.handle, "OWN_SCENE_ACTIVE");
                var host = game.gameObject.AddComponent<S4ZoneHostContent>(); host.ZoneDefinition = AssetDatabase.LoadAssetAtPath<TextAsset>(Config + "/ZoneDefinition.json"); host.ClimateProfile = AssetDatabase.LoadAssetAtPath<TextAsset>(Config + "/ClimateProfile.json"); host.OpaqueLayers = (int)plan["OpaqueLayers"]; host.BuildingLayers = (int)plan["BuildingLayers"];
                var parent = new GameObject(ContainerName); parent.transform.SetParent(game.transform, false); var chargers = new List<Collider>(); var exposure = new List<S4LocalExposureVolume>();
                foreach (var marker in (JArray)plan["Markers"])
                {
                    var go = new GameObject((string)marker["Id"]); go.layer = 2; go.transform.SetParent(parent.transform, false); go.transform.position = V(marker["Center"]); go.transform.rotation = Quaternion.identity;
                    var box = go.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = V(marker["Size"]);
                    if ((string)marker["Role"] == "PoweredCharger") chargers.Add(box); else exposure.Add(new S4LocalExposureVolume { Volume = box, RadiationPerSecond = (float)marker["RadiationPerSecond"], PsiPerSecond = (float)marker["PsiPerSecond"] });
                }
                host.PoweredChargers = chargers.ToArray(); host.ExposureVolumes = exposure.ToArray(); receipt["hostValidation"] = ValidateLoadedHost(game); Plan(true);
                string candidate = Output + "/scene-candidate.unity"; Require(EditorSceneManager.SaveScene(scene, candidate, true) && scene.path == ScenePath, "SAVE_OWNED_CANDIDATE_COPY");
                string proposed = File.ReadAllText(Full(candidate)); receipt["sceneDelta"] = SceneDelta(before, proposed, gameId, transformId, plan); Pin(ScenePath, (string)plan["SceneBeforeSha256"]); Require(Hash(Full(ScenePath + ".meta")) == metaSha, "SOURCE_META");
                // Do not leave an unused scene in the build source. Preserve its exact candidate and meta as text evidence.
                File.Move(Full(candidate), Full(Output + "/scene-candidate.yaml.txt")); if (File.Exists(Full(candidate + ".meta"))) File.Move(Full(candidate + ".meta"), Full(Output + "/scene-candidate.meta.txt"));
                var author = EditorSceneManager.OpenScene(AuthorScene, OpenSceneMode.Additive); Require(author.isLoaded && !author.isDirty, "READONLY_AUTHOR_ENTRY"); SceneManager.SetActiveScene(author);
                Require(EditorSceneManager.CloseScene(scene, true), "CLOSE_DIRTY_OWN_SCENE_WITHOUT_SAVE"); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); Plan(true);
                string replacement = Full(Output + "/scene-replacement.tmp"); File.WriteAllText(replacement, proposed, Utf8); File.Replace(replacement, Full(ScenePath), null); AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceSynchronousImport);
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); game = Game(scene); receipt["reimportValidation"] = ValidateLoadedHost(game);
                Require(!scene.isDirty && File.ReadAllText(Full(ScenePath)) == proposed && AssetDatabase.AssetPathToGUID(ScenePath) == (string)plan["SceneGuid"] && Hash(Full(ScenePath + ".meta")) == metaSha, "REIMPORT_BYTES_GUID"); Plan(false);
                receipt["scene"] = ScenePath; receipt["sceneAfterSha256"] = Hash(Full(ScenePath)); receipt["sceneGuid"] = AssetDatabase.AssetPathToGUID(ScenePath); receipt["sceneMetaSha256"] = metaSha; receipt["sourceSceneSaved"] = false; receipt["runtimeInitialized"] = false; receipt["DBAccessed"] = false; receipt["status"] = "BOUND_NOT_GAME_PASS"; NewJson(Output + "/COMPLETE.json", receipt); Debug.Log("S4_HOST71_BOUND " + receipt["sceneAfterSha256"]);
            }
            catch (Exception e) { receipt["error"] = e.ToString(); receipt["actualSceneSha256"] = Hash(Full(ScenePath)); receipt["status"] = "FAIL_RETAINED_NO_AUTOMATIC_ROLLBACK"; NewJson(Output + "/FAIL.json", receipt); throw; }
        }
        [MenuItem("DevGame/S4/Host71/Validate current own scene read only")]
        public static void ValidateCurrentSceneReadOnly()
        {
            EditorOnly(); var plan = Plan(false); var complete = Read(Output + "/COMPLETE.json"); Require(!File.Exists(Full(Output + "/FAIL.json")), "NO_FAILED_BINDING"); Pin(ScenePath, (string)complete["sceneAfterSha256"]);
            string before = Hash(Full(ScenePath)); var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); var result = ValidateLoadedHost(Game(scene)); result["physicalSources"] = ProvePhysicalInputs(plan).Count;
            Require(!scene.isDirty && Hash(Full(ScenePath)) == before, "READONLY_SCENE_CHANGED"); Plan(false); Debug.Log("S4_HOST71_READONLY_VALID " + result.ToString(Newtonsoft.Json.Formatting.None));
        }
    }
}
