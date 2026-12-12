using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using DevGame.S1;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DevGame.S4.WorldContent.Editor
{
    public static class S4OriginalWorldAuthoring
    {
        public const string OutputParent = "Assets/DevGame/S4/OriginalWorld/";
        internal static readonly string[] MaterialRoles = { "terrain", "rock", "forest", "road", "water", "concrete", "plaster", "roof", "steel", "timber" };

        [MenuItem("DevGame/S4/Original world/Generate selected inputs into NEW revision")]
        public static void GenerateSelected()
        {
            var settings = Selection.activeObject as S4WorldAuthoringSettings;
            if (settings == null) throw new InvalidOperationException("S4_SELECT_WORLD_INPUTS_ASSET");
            Generate(settings);
        }
        // Ничего не вызывается при import/build/boot; только явная команда authoring после ресурсного HOLD.
        public static void Generate(S4WorldAuthoringSettings settings)
        {
            RequireCleanEditor();
            var run = new Run(settings);
            run.Validate(); // До первой записи: схема, реальные authored inputs, права/происхождение.
            run.Execute();
        }
        [MenuItem("DevGame/S4/Original world/Install selected INSPECTED manifest scene list")]
        public static void InstallInspectedSceneList()
        {
            RequireCleanEditor();
            var asset = Selection.activeObject as TextAsset;
            if (asset == null) throw new InvalidOperationException("S4_SELECT_GENERATED_MANIFEST_JSON");
            var manifest = JsonUtility.FromJson<S4OriginalWorldManifest>(asset.text);
            string manifestPath = AssetDatabase.GetAssetPath(asset);
            if (manifest == null || manifest.Schema != "devgame-original-world-v1" || manifest.Surface == null ||
                manifest.Surface.Tiles == null || manifest.Surface.Tiles.Length != 1024 || manifest.BuildScenes == null ||
                !manifestPath.StartsWith(OutputParent, StringComparison.Ordinal) || !manifestPath.EndsWith("/manifest.json", StringComparison.Ordinal))
                throw new InvalidOperationException("S4_GENERATED_MANIFEST_REQUIRED");
            var scenePins = manifest.SourcePins.Where(p => p.Role == "generated-collision-scene" || p.Role == "generated-visual-scene")
                .ToDictionary(p => p.Path, p => p.Sha256, StringComparer.Ordinal);
            foreach (var tile in manifest.Surface.Tiles)
            {
                foreach (string path in new[] { tile.CollisionScene, tile.VisualScene })
                    if (!scenePins.TryGetValue(path, out var expected) || HashFile(ResolveAsset(path)) != expected)
                        throw new InvalidOperationException("S4_SCENE_CHANGED_AFTER_AUTHORING " + path);
            }
            foreach (string scene in manifest.BuildScenes)
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scene) == null) throw new InvalidOperationException("S4_BUILD_SCENE_MISSING " + scene);
            var installed = new HashSet<string>(manifest.BuildScenes, StringComparer.Ordinal);
            var merged = EditorBuildSettings.scenes.Select(s => new EditorBuildSettingsScene(s.path, installed.Contains(s.path) || s.enabled)).ToList();
            var paths = new HashSet<string>(merged.Select(s => s.path), StringComparer.Ordinal);
            foreach (string path in manifest.BuildScenes) if (paths.Add(path)) merged.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = merged.ToArray();
            Debug.Log("S4_SCENE_LIST_EXPLICITLY_INSTALLED " + manifest.Revision + "; gameplay activation remains a separate authorized operation");
        }
        static void RequireCleanEditor()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("S4_EDITOR_MUST_BE_IDLE");
            for (int i = 0; i < SceneManager.sceneCount; i++) if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("S4_UNSAVED_AUTHOR_SCENE " + SceneManager.GetSceneAt(i).path);
        }
        internal static string HashFile(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("S4_PIN_FILE_MISSING", path);
            using var sha = SHA256.Create(); using var stream = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
        internal static string ResolveAsset(string assetPath)
        {
            if (assetPath.StartsWith("Packages/", StringComparison.Ordinal))
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(assetPath);
                if (package == null) throw new InvalidOperationException("S4_PACKAGE_SOURCE_MISSING " + assetPath);
                return Path.Combine(package.resolvedPath, assetPath.Substring(("Packages/" + package.name + "/").Length));
            }
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
        }
        internal static string RepositoryFile(string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Split('/', '\\').Contains(".."))
                throw new InvalidOperationException("S4_RELATIVE_PROVENANCE_PATH_REQUIRED");
            var directory = new DirectoryInfo(Application.dataPath);
            for (int i = 0; i < 7 && directory != null; i++, directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "CURRENT.md")) && Directory.Exists(Path.Combine(directory.FullName, "docs/spec")))
                    return Path.Combine(directory.FullName, relative);
            throw new InvalidOperationException("S4_REPOSITORY_ROOT_NOT_FOUND");
        }

        sealed class Run
        {
            readonly S4WorldAuthoringSettings settings;
            readonly Scene previousActive;
            readonly string root;
            readonly Dictionary<string, S4MaterialInput> inputs = new Dictionary<string, S4MaterialInput>(StringComparer.Ordinal);
            readonly Dictionary<string, Material> palette = new Dictionary<string, Material>(StringComparer.Ordinal);
            readonly Dictionary<string, Material> sourceMaterials = new Dictionary<string, Material>(StringComparer.Ordinal);
            readonly Dictionary<string, Mesh> shapeMeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            readonly Dictionary<string, S4WorldSourcePin> pins = new Dictionary<string, S4WorldSourcePin>(StringComparer.Ordinal);
            readonly List<S4SurfaceTile> tiles = new List<S4SurfaceTile>();
            readonly List<S4WorldNavSource> navigation = new List<S4WorldNavSource>();
            readonly List<NavigationTileReceipt> navigationTiles = new List<NavigationTileReceipt>();
            readonly List<S4WorldWater> water = new List<S4WorldWater>();
            readonly List<AnchorRequest> requests = new List<AnchorRequest>();
            readonly List<string> scenes = new List<string>();
            HorizontalLayout layout;
            S4WorldLandform field;
            S4WorldPlaces places;
            Scene legacyScene;
            GameObject legacyInstance;
            GameObject legacyStructureInstance;
            Collider[] legacyColliders;
            public Run(S4WorldAuthoringSettings source)
            {
                settings = source ?? throw new ArgumentNullException(nameof(source)); previousActive = SceneManager.GetActiveScene();
                root = OutputParent + settings.Revision;
            }
            public void Validate()
            {
                if (!Guid.TryParse(settings.WorldId, out var id) || id == Guid.Empty ||
                    !Regex.IsMatch(settings.Revision ?? "", "^[a-z0-9][a-z0-9-]{0,63}$") || settings.GroundSampleMeters != 5 ||
                    settings.NavigationArea < 0 || settings.NavigationArea > 31 ||
                    settings.HorizontalLayout == null || settings.LegacyGroundPatch == null || settings.LegacyStaticStructures == null ||
                    settings.Materials == null || settings.ProvenanceFiles == null || settings.ExistingEntrypointScenes == null || !EditorUtility.IsPersistent(settings))
                    throw new InvalidOperationException("S4_AUTHORING_SETTINGS_INVALID");
                if (Directory.Exists(ResolveAsset(root)) || AssetDatabase.IsValidFolder(root)) throw new InvalidOperationException("S4_REVISION_EXISTS_PRESERVE_AUTHOR_WORK " + root);
                layout = JsonUtility.FromJson<HorizontalLayout>(settings.HorizontalLayout.text);
                if (layout == null || layout.version != 1 || layout.worldMeters == null || layout.pois == null || layout.pois.Length != 24 ||
                    layout.pois.Count(p => p.kind == "hub") != 3 || layout.safeZones == null || layout.safeZones.Length != 3 ||
                    layout.territories == null || layout.territories.Length != 6 || layout.worldMeters.width != 20480 ||
                    layout.worldMeters.depth != 20480 || layout.worldMeters.originX != -10240 || layout.worldMeters.originZ != -10240)
                    throw new InvalidOperationException("S4_HORIZONTAL_LAYOUT_SCHEMA");
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var p in layout.pois)
                    if (p == null || !Regex.IsMatch(p.id ?? "", "^[a-z0-9-]{1,64}$") || !ids.Add(p.id) || !Finite(p.x) || !Finite(p.z) ||
                        Mathf.Abs(p.x) > 10000 || Mathf.Abs(p.z) > 10000 || string.IsNullOrWhiteSpace(p.name)) throw new InvalidOperationException("S4_PLACE_INVALID");
                foreach (var safe in layout.safeZones) if (safe == null || !ids.Contains(safe.poi) || safe.radiusMeters != 60 || safe.policy != "player-caused-damage-only")
                    throw new InvalidOperationException("S4_SAFEZONE_INVALID");
                var territoryIds = new HashSet<string>();
                foreach (var t in layout.territories) if (t == null || !ids.Contains(t.poi) || !territoryIds.Add(t.id) || !Finite(t.radiusMeters) ||
                    t.radiusMeters < 10 || t.radiusMeters > 200 || !Finite(t.minimumHeightOffset) || !Finite(t.maximumHeightOffset) ||
                    t.maximumHeightOffset <= t.minimumHeightOffset) throw new InvalidOperationException("S4_TERRITORY_INVALID");
                Rect r = settings.LegacyGroundRect;
                if (r.width <= 0 || r.height <= 0 || r.width > 300 || r.height > 1000 || r.xMin > -24 || r.xMax < 24 || r.yMin > -24 || r.yMax < 440 ||
                    new[] { r.xMin, r.xMax, r.yMin, r.yMax }.Any(v => !Finite(v) || Mathf.Abs(v / 5 - Mathf.Round(v / 5)) > .00001f))
                    throw new InvalidOperationException("S4_LEGACY_RECT_MUST_COVER_EXISTING_ROUTE_AND_ALIGN_5M");
                for (float z = r.yMin; z <= r.yMax; z += 5)
                {
                    float riverX = S4WorldLandform.RiverCenter(z);
                    if (riverX >= r.xMin - 220 && riverX <= r.xMax + 220) throw new InvalidOperationException("S4_LEGACY_PATCH_INTERSECTS_NEW_RIVER_BANKS");
                }
                ValidateStaticPrefab(settings.LegacyGroundPatch, true, false);
                ValidateStaticPrefab(settings.LegacyStaticStructures, false, false);
                if (settings.LegacyGroundPatch.transform.position != Vector3.zero || settings.LegacyGroundPatch.transform.rotation != Quaternion.identity || settings.LegacyGroundPatch.transform.localScale != Vector3.one)
                    throw new InvalidOperationException("S4_LEGACY_PREFAB_KEEP_ORIGINAL_WORLD_XYZ");
                Evidence(settings.LegacyProvenanceFile);
                foreach (var item in settings.Materials)
                {
                    if (item == null || item.Material == null || !MaterialRoles.Contains(item.Role) || inputs.ContainsKey(item.Role) ||
                        !Finite(item.TextureMeters) || item.TextureMeters <= 0 || item.TextureMeters > 100 || item.Material.shader == null ||
                        item.Material.shader.name == "Hidden/InternalErrorShader") throw new InvalidOperationException("S4_PBR_INPUT_INVALID");
                    foreach (string property in new[] { item.BaseColorProperty, item.NormalProperty, item.SurfaceProperty })
                        if (string.IsNullOrWhiteSpace(property) || !item.Material.HasProperty(property) || item.Material.GetTexture(property) == null)
                            throw new InvalidOperationException("S4_PBR_TEXTURE_MISSING " + item.Role + ":" + property);
                    inputs.Add(item.Role, item); Evidence(item.ProvenanceFile);
                }
                foreach (string role in MaterialRoles) if (!inputs.ContainsKey(role)) throw new InvalidOperationException("S4_REQUIRED_AUTHORED_MATERIAL " + role);
                if (new[] { "rock", "forest" }.Any(role => inputs[role].TextureMeters != inputs["terrain"].TextureMeters))
                    throw new InvalidOperationException("S4_TERRAIN_SUBMESH_TEXTURE_METERS_MUST_MATCH");
                if (settings.Vegetation == null || settings.VisualOverrides == null) throw new InvalidOperationException("S4_INPUT_ARRAY_NULL");
                if (!settings.AllowGeometryOnly && (!settings.Vegetation.Any(v => v.Kind == "tree") || !settings.Vegetation.Any(v => v.Kind == "rock")))
                    throw new InvalidOperationException("S4_TREE_AND_ROCK_INPUTS_REQUIRED_OR_EXPLICIT_GEOMETRY_ONLY");
                var vegetationIds = new HashSet<string>();
                foreach (var v in settings.Vegetation)
                {
                    if (v == null || !Regex.IsMatch(v.Id ?? "", "^[a-z0-9-]{1,64}$") || !vegetationIds.Add(v.Id) ||
                        !Finite(v.SpacingMeters) || v.SpacingMeters < 16 || v.SpacingMeters > 300 || !Finite(v.MinimumScale) || !Finite(v.MaximumScale) ||
                        v.MinimumScale < .1f || v.MaximumScale < v.MinimumScale || v.MaximumScale > 5 || v.Prefab == null || (v.Kind != "tree" && v.Kind != "rock"))
                        throw new InvalidOperationException("S4_VEGETATION_INPUT_INVALID");
                    ValidateStaticPrefab(v.Prefab, true, v.Kind == "tree"); Evidence(v.ProvenanceFile);
                }
                var overrideIds = new HashSet<string>();
                foreach (var v in settings.VisualOverrides)
                {
                    if (v == null || v.Prefab == null || string.IsNullOrWhiteSpace(v.StructureId) || !overrideIds.Add(v.StructureId) || !Finite(v.WorldPosition) || !Finite(v.Yaw))
                        throw new InvalidOperationException("S4_VISUAL_OVERRIDE_INVALID");
                    ValidateStaticPrefab(v.Prefab, false, true); Evidence(v.ProvenanceFile);
                }
                foreach (string evidence in settings.ProvenanceFiles) Evidence(evidence);
                foreach (string entry in settings.ExistingEntrypointScenes)
                    if (AssetDatabase.LoadAssetAtPath<SceneAsset>(entry) == null) throw new InvalidOperationException("S4_ENTRYPOINT_SCENE_REQUIRED " + entry);
                PinAsset(AssetDatabase.GetAssetPath(settings), "authoring-input");
                PinAsset(AssetDatabase.GetAssetPath(settings.HorizontalLayout), "original-horizontal-layout");
                PinAsset(AssetDatabase.GetAssetPath(settings.LegacyGroundPatch), "legacy-preserved-static-source");
                PinAsset(AssetDatabase.GetAssetPath(settings.LegacyStaticStructures), "legacy-preserved-structures-source");
                foreach (var material in inputs.Values) PinAsset(AssetDatabase.GetAssetPath(material.Material), "authored-PBR-input");
                foreach (var v in settings.Vegetation) PinAsset(AssetDatabase.GetAssetPath(v.Prefab), "authored-vegetation-input");
                foreach (var v in settings.VisualOverrides) PinAsset(AssetDatabase.GetAssetPath(v.Prefab), "authored-model-input");
            }
            public void Execute()
            {
                bool started = false;
                try
                {
                    // Survey фактической коллизии — ещё до создания output revision.
                    legacyScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                    SceneManager.SetActiveScene(legacyScene);
                    legacyInstance = (GameObject)PrefabUtility.InstantiatePrefab(settings.LegacyGroundPatch, legacyScene);
                    legacyStructureInstance = (GameObject)PrefabUtility.InstantiatePrefab(settings.LegacyStaticStructures, legacyScene);
                    legacyColliders = legacyInstance.GetComponentsInChildren<Collider>(false).Where(c => c.enabled && !c.isTrigger).ToArray();
                    Physics.SyncTransforms();
                    float[,] surveyed = SurveyLegacy();
                    field = new S4WorldLandform(layout, settings, surveyed); places = new S4WorldPlaces(field);
                    requests.AddRange(places.Anchors); AddTerritoryRequests(); ValidateOverrides();
                    Directory.CreateDirectory(ResolveAsset(root + "/Meshes")); Directory.CreateDirectory(ResolveAsset(root + "/Materials"));
                    Directory.CreateDirectory(ResolveAsset(root + "/Scenes")); AssetDatabase.Refresh(); started = true;
                    Directory.CreateDirectory(ResolveAsset(root + "/NavigationSources")); AssetDatabase.Refresh();
                    WriteRun("in-progress", null);
                    // Unity запрещает создавать следующие additive сцены, пока исходная scratch untitled/dirty.
                    // Это собственный новый authoring input, он не включается в runtime BuildScenes.
                    if (!EditorSceneManager.SaveScene(legacyScene, root + "/AuthoringSupport.unity", false)) throw new IOException("S4_SUPPORT_SCRATCH_SAVE_FAILED");
                    foreach (string role in MaterialRoles)
                    {
                        var clone = new Material(inputs[role].Material) { name = role, enableInstancing = true };
                        SaveAsset(clone, root + "/Materials/" + role + ".mat"); palette.Add(role, clone);
                    }
                    for (int z = 0; z < 32; z++) for (int x = 0; x < 32; x++)
                    {
                        if (EditorUtility.DisplayCancelableProgressBar("DevGame S4: original world", "Geometry " + x + ", " + z, (z * 32 + x) / 1024f))
                            throw new OperationCanceledException("S4_AUTHORING_CANCELLED_PARTIAL_REVISION_PRESERVED");
                        BuildTile(x, z);
                        if ((x + z * 32 + 1) % 16 == 0) { WriteRun("in-progress", null); Debug.Log("S4_GEOMETRY_PROGRESS tiles=" + tiles.Count + "/1024"); EditorUtility.UnloadUnusedAssetsImmediate(); }
                    }
                    if (requests.Any(r => r.Result == null)) throw new InvalidOperationException("S4_UNMEASURED_ANCHOR " + requests.First(r => r.Result == null).Id);
                    AssetDatabase.SaveAssets();
                    WriteNew(root + "/navigation-catalog.json", JsonUtility.ToJson(new NavigationCatalog { Tiles = navigationTiles.ToArray() }, true));
                    var manifest = Manifest();
                    manifest.NavigationSourceCatalog = root + "/navigation-catalog.json";
                    manifest.NavigationSourceCatalogSha256 = HashFile(ResolveAsset(manifest.NavigationSourceCatalog));
                    manifest.NavigationSources = Array.Empty<S4WorldNavSource>();
                    WriteNew(root + "/manifest.json", JsonUtility.ToJson(manifest, true));
                    WriteNew(root + "/build-scenes.json", JsonUtility.ToJson(new SceneList { Scenes = manifest.BuildScenes }, true));
                    WriteRun("complete-generated-pending-T4", null); AssetDatabase.Refresh();
                    Debug.Log("S4_ORIGINAL_GEOMETRY_GENERATED " + root + "; build settings untouched; not compiled/game-verified/accepted");
                }
                catch (Exception error)
                {
                    if (started) WriteRun("failed-partial-preserved", error.GetType().Name + ": " + error.Message);
                    throw;
                }
                finally
                {
                    EditorUtility.ClearProgressBar();
                    if (legacyScene.IsValid() && legacyScene.isLoaded) EditorSceneManager.CloseScene(legacyScene, true);
                    if (previousActive.IsValid() && previousActive.isLoaded) SceneManager.SetActiveScene(previousActive);
                }
            }
            float[,] SurveyLegacy()
            {
                Rect r = settings.LegacyGroundRect; int nx = Mathf.RoundToInt(r.width / 5) + 1, nz = Mathf.RoundToInt(r.height / 5) + 1;
                var samples = new float[nz, nx];
                for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
                {
                    Vector3 position = new Vector3(r.xMin + x * 5, 0, r.yMin + z * 5);
                    if (!TrySupport(legacyColliders, position, 8, -8, out var hit, out _) || hit.normal.y < .7f)
                        throw new InvalidOperationException("S4_LEGACY_GROUND_PATCH_HAS_GAP_OR_STEEP_SUPPORT " + position);
                    samples[z, x] = hit.point.y;
                }
                return samples;
            }
            void ValidateOverrides()
            {
                var structures = new HashSet<string>(places.Parts.Select(p => p.StructureId), StringComparer.Ordinal);
                foreach (var v in settings.VisualOverrides) if (!structures.Contains(v.StructureId)) throw new InvalidOperationException("S4_UNKNOWN_STRUCTURE_OVERRIDE " + v.StructureId);
            }
            void AddTerritoryRequests()
            {
                foreach (var t in layout.territories)
                {
                    var p = field.Place(t.poi);
                    for (int z = Mathf.CeilToInt(-t.radiusMeters / 5); z <= t.radiusMeters / 5; z++)
                        for (int x = Mathf.CeilToInt(-t.radiusMeters / 5); x <= t.radiusMeters / 5; x++)
                        {
                            if (x * x * 25 + z * z * 25 > t.radiusMeters * t.radiusMeters) continue;
                            float wx = p.x + x * 5, wz = p.z + z * 5;
                            requests.Add(new AnchorRequest { Id = t.id + "/ground/" + x + "/" + z, PlaceId = p.id, Kind = "territory-ground-sample", TerritoryId = t.id,
                                Expected = new Vector3(wx, field.Height(wx, wz), wz) });
                        }
                }
            }
            void BuildTile(int x, int z)
            {
                string id = "surface-" + x.ToString("D2") + "-" + z.ToString("D2"), folder = root + "/Meshes/" + id;
                if (AssetDatabase.IsValidFolder(folder) || string.IsNullOrEmpty(AssetDatabase.CreateFolder(root + "/Meshes", id)))
                    throw new InvalidOperationException("S4_NEW_TILE_FOLDER_REQUIRED " + folder);
                Rect rect = new Rect(-10240 + x * 640, -10240 + z * 640, 640, 640); Vector3 origin = new Vector3(rect.xMin, 0, rect.yMin);
                var terrain = new Mesh[3];
                for (int lod = 0; lod < 3; lod++) { terrain[lod] = S4WorldMesh.Land(rect, 1 << lod, field, inputs["terrain"].TextureMeters); SaveAsset(terrain[lod], folder + "/terrain-lod" + lod + ".asset"); }
                var road = S4WorldMesh.Ribbons(field, rect, false, inputs["road"].TextureMeters);
                if (road.vertexCount > 0) SaveAsset(road, folder + "/roads.asset");
                var river = S4WorldMesh.Ribbons(field, rect, true, inputs["water"].TextureMeters);
                if (river.vertexCount > 0) SaveAsset(river, folder + "/water.asset");
                string collisionPath = root + "/Scenes/" + id + "-collision.unity", visualPath = root + "/Scenes/" + id + "-visual.unity";
                Bounds bounds = new Bounds(origin + terrain[0].bounds.center, terrain[0].bounds.size); bool hasBounds = false;
                for (int role = 0; role < 2; role++)
                {
                    Scene scene = default;
                    try
                    {
                        scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive); SceneManager.SetActiveScene(scene);
                        var tileRoot = new GameObject(id); SceneManager.MoveGameObjectToScene(tileRoot, scene);
                        var marker = tileRoot.AddComponent<S4SurfaceTileContent>(); marker.TileId = id; marker.ContentRevision = settings.Revision;
                        marker.Role = role == 0 ? S4SurfaceTileRole.Collision : S4SurfaceTileRole.Visual;
                        if (role == 0)
                        {
                            Surface(MeshCollision("terrain", terrain[0], origin, tileRoot.transform), S2SurfaceKind.Stone, 2);
                            if (road.vertexCount > 0) Surface(MeshCollision("roads", road, origin, tileRoot.transform), S2SurfaceKind.Stone, .35f);
                        }
                        else
                        {
                            var lodRoot = Child("terrain-lods", tileRoot.transform); lodRoot.transform.position = origin;
                            var levels = new LOD[3];
                            for (int lod = 0; lod < 3; lod++)
                            {
                                var renderer = MeshVisual("terrain-lod" + lod, terrain[lod], Vector3.zero, Quaternion.identity, lodRoot.transform,
                                    new[] { palette["terrain"], palette["rock"], palette["forest"] });
                                levels[lod] = new LOD(lod == 0 ? .45f : lod == 1 ? .16f : .015f, new Renderer[] { renderer });
                            }
                            var group = lodRoot.AddComponent<LODGroup>(); group.SetLODs(levels); group.RecalculateBounds();
                            if (road.vertexCount > 0) MeshVisual("roads", road, origin, Quaternion.identity, tileRoot.transform, new[] { palette["road"] });
                            if (river.vertexCount > 0) MeshVisual("water-no-solid-collider", river, origin, Quaternion.identity, tileRoot.transform, new[] { palette["water"] });
                        }
                        AddParts(rect, folder, tileRoot.transform, role == 0);
                        AddLegacy(rect, folder, tileRoot.transform, role == 0);
                        AddVegetation(rect, tileRoot.transform, role == 0);
                        if (role == 1) AddOverrides(rect, folder, tileRoot.transform);
                        Physics.SyncTransforms();
                        ValidateGeneratedScene(tileRoot, role == 0);
                        if (role == 0)
                        {
                            var colliders = tileRoot.GetComponentsInChildren<Collider>(false);
                            foreach (var c in colliders)
                            {
                                if (!hasBounds) { bounds = c.bounds; hasBounds = true; } else bounds.Encapsulate(c.bounds);
                                AddNavigation(c, collisionPath);
                            }
                            foreach (var request in requests.Where(r => TileCoordinate(r.Expected.x) == x && TileCoordinate(r.Expected.z) == z))
                                Measure(request, colliders, collisionPath);
                            string sourcePath = root + "/NavigationSources/" + id + ".json";
                            WriteNew(sourcePath, JsonUtility.ToJson(new NavigationTileSources { Sources = navigation.ToArray() }, true));
                            navigationTiles.Add(new NavigationTileReceipt { Id = id, CollisionScene = collisionPath, SourcePath = sourcePath, Sha256 = HashFile(ResolveAsset(sourcePath)), Count = navigation.Count });
                            navigation.Clear();
                        }
                        string scenePath = role == 0 ? collisionPath : visualPath;
                        if (!EditorSceneManager.SaveScene(scene, scenePath, false)) throw new IOException("S4_TILE_SCENE_SAVE_FAILED " + scenePath);
                        PinSingle(scenePath, role == 0 ? "generated-collision-scene" : "generated-visual-scene");
                        scenes.Add(scenePath);
                    }
                    finally
                    {
                        if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                        if (legacyScene.IsValid() && legacyScene.isLoaded) SceneManager.SetActiveScene(legacyScene);
                    }
                }
                if (river.vertexCount > 0)
                {
                    if (river.bounds.size.y > .001f) throw new InvalidOperationException("S4_MULTIPLE_WATER_LEVELS_NEED_SEPARATE_BODY_EXPORT");
                    water.Add(new S4WorldWater { Id = id + "/water", ScenePath = visualPath, SurfaceMeshPath = AssetDatabase.GetAssetPath(river), SurfaceNodeId = id + "/water-no-solid-collider",
                        Bounds = new Bounds(origin + river.bounds.center - Vector3.up * 1.8f, river.bounds.size + Vector3.up * 3.6f), SurfaceY = river.bounds.center.y, MaximumDepthMeters = 3.6f });
                }
                tiles.Add(new S4SurfaceTile { Id = id, ContentRevision = settings.Revision, X = x, Z = z, CollisionScene = collisionPath, VisualScene = visualPath,
                    MinimumY = Mathf.Min(-64, bounds.min.y - 64), MaximumY = Mathf.Max(512, bounds.max.y + 128) });
                if (road.vertexCount == 0) Object.DestroyImmediate(road); if (river.vertexCount == 0) Object.DestroyImmediate(river);
            }
            void AddParts(Rect rect, string folder, Transform rootTransform, bool collision)
            {
                var groups = new Dictionary<string, GameObject>(); var renderers = new Dictionary<string, List<Renderer>[]>();
                foreach (var part in places.Parts)
                {
                    if (collision && !part.Collision || !collision && settings.VisualOverrides.Any(v => v.StructureId == part.StructureId)) continue;
                    Mesh mesh = ShapeMesh(part); Matrix4x4 matrix = Matrix4x4.TRS(part.Position, part.Rotation, Vector3.one);
                    Bounds b = S4WorldMesh.WorldBounds(mesh, matrix); if (!Overlaps(rect, b)) continue;
                    if (!groups.TryGetValue(part.StructureId, out var structure))
                    {
                        structure = Child(part.StructureId, rootTransform); groups.Add(part.StructureId, structure);
                        if (collision) structure.AddComponent<S4ShelterStructure>().StructureId = part.StructureId;
                        else renderers.Add(part.StructureId, new[] { new List<Renderer>(), new List<Renderer>() });
                    }
                    bool inside = Contains(rect, b);
                    Mesh clipped = null;
                    if (!inside)
                    {
                        string clipPath = folder + "/part-" + Safe(part.Id) + ".asset";
                        clipped = AssetDatabase.LoadAssetAtPath<Mesh>(clipPath);
                        if (clipped == null)
                        {
                            clipped = S4WorldMesh.Clip(mesh, 0, matrix, rect, Vector3.zero, part.Id);
                            if (clipped.vertexCount == 0) { Object.DestroyImmediate(clipped); continue; }
                            SaveAsset(clipped, clipPath);
                        }
                    }
                    if (collision)
                    {
                        if (inside && part.Shape == "box")
                        {
                            var go = Child(part.Id, structure.transform); go.transform.SetPositionAndRotation(part.Position, part.Rotation);
                            var collider = go.AddComponent<BoxCollider>(); collider.size = part.Size; PartSurface(collider, part);
                        }
                        else PartSurface(MeshCollision(part.Id, clipped ?? mesh, inside ? part.Position : Vector3.zero, structure.transform, inside ? part.Rotation : Quaternion.identity), part);
                    }
                    else for (int lod = 0; lod < (part.Detail ? 1 : 2); lod++)
                    {
                        var renderer = MeshVisual(part.Id + "/lod" + lod, clipped ?? mesh, inside ? part.Position : Vector3.zero,
                            inside ? part.Rotation : Quaternion.identity, structure.transform, new[] { palette[part.MaterialRole] });
                        renderers[part.StructureId][lod].Add(renderer);
                    }
                }
                if (!collision) foreach (var entry in renderers)
                {
                    var group = groups[entry.Key].AddComponent<LODGroup>();
                    group.SetLODs(new[] { new LOD(.12f, entry.Value[0].ToArray()), new LOD(.008f, entry.Value[1].ToArray()) }); group.RecalculateBounds();
                }
            }
            Mesh ShapeMesh(WorldPart p)
            {
                string key = p.Shape + "-" + p.Size.x.ToString("R", CultureInfo.InvariantCulture) + "-" + p.Size.y.ToString("R", CultureInfo.InvariantCulture) + "-" + p.Size.z.ToString("R", CultureInfo.InvariantCulture) + "-" + inputs[p.MaterialRole].TextureMeters.ToString("R", CultureInfo.InvariantCulture);
                if (shapeMeshes.TryGetValue(key, out var mesh)) return mesh;
                float meters = inputs[p.MaterialRole].TextureMeters;
                mesh = p.Shape == "box" ? S4WorldMesh.Box(p.Size, meters) : p.Shape == "cylinder" ? S4WorldMesh.Cylinder(p.Size, meters) : S4WorldMesh.Gable(p.Size, meters);
                SaveAsset(mesh, root + "/Meshes/shape-" + Safe(key) + ".asset"); shapeMeshes.Add(key, mesh); return mesh;
            }
            void Measure(AnchorRequest request, Collider[] colliders, string scenePath)
            {
                // Для входа/службы нужна проходимая опора; census высот территории включает реальные крутые стенки карьера.
                float minimumNormal = request.Kind == "territory-ground-sample" ? .001f : .65f;
                if (!TrySupport(colliders, request.Expected, request.Expected.y + 1.6f, request.Expected.y - 5, out var hit, out var support) || hit.normal.y < minimumNormal)
                    throw new InvalidOperationException("S4_ACTUAL_ANCHOR_SUPPORT_MISSING " + request.Id);
                request.Result = new S4WorldAnchor { Id = request.Id, PlaceId = request.PlaceId, Kind = request.Kind,
                    Position = hit.point, Forward = request.Forward, GeometricallyMeasured = true,
                    SupportSlopeDegrees = Vector3.Angle(hit.normal, Vector3.up), ColliderId = ColliderId(support), CollisionScene = scenePath };
            }
            void AddNavigation(Collider c, string scene)
            {
                if (c.isTrigger || !c.enabled) return;
                var source = new S4WorldNavSource { Id = ColliderId(c), ScenePath = scene, Position = c.transform.position,
                    Rotation = c.transform.rotation, Scale = c.transform.lossyScale, WorldBounds = c.bounds, Area = settings.NavigationArea };
                if (c is BoxCollider box) { source.Shape = "Box"; source.Center = box.center; source.Size = box.size; }
                else if (c is MeshCollider mesh) { source.Shape = "Mesh"; source.MeshAssetPath = AssetDatabase.GetAssetPath(mesh.sharedMesh); }
                else throw new InvalidOperationException("S4_UNSUPPORTED_NAV_SOURCE " + c.GetType().Name);
                navigation.Add(source);
            }
            [Serializable] sealed class NavigationTileSources { public S4WorldNavSource[] Sources; }
            [Serializable] sealed class NavigationTileReceipt { public string Id, CollisionScene, SourcePath, Sha256; public int Count; }
            [Serializable] sealed class NavigationCatalog { public string Schema = "devgame-s4-navigation-catalog-v1"; public NavigationTileReceipt[] Tiles; }
            S4OriginalWorldManifest Manifest()
            {
                var publicAnchors = requests.Where(r => r.TerritoryId == null).Select(r => r.Result).ToArray();
                var exportedPlaces = new List<S4WorldPlace>();
                foreach (var p in layout.pois)
                {
                    Bounds physical = new Bounds(publicAnchors.First(a => a.Id == p.id + "/ground").Position, Vector3.zero);
                    foreach (var part in places.Parts.Where(a => a.StructureId.StartsWith(p.id + "/", StringComparison.Ordinal)))
                        physical.Encapsulate(S4WorldMesh.WorldBounds(ShapeMesh(part), Matrix4x4.TRS(part.Position, part.Rotation, Vector3.one)));
                    exportedPlaces.Add(new S4WorldPlace { Id = p.id, Name = p.name, Kind = p.kind, MapVisibility = p.mapVisibility,
                        GroundAnchor = publicAnchors.First(a => a.Id == p.id + "/ground").Position, PhysicalBounds = physical,
                        StructureIds = places.Parts.Where(a => a.StructureId.StartsWith(p.id + "/", StringComparison.Ordinal)).Select(a => a.StructureId).Distinct().OrderBy(a => a, StringComparer.Ordinal).ToArray(),
                        AnchorIds = publicAnchors.Where(a => a.PlaceId == p.id).Select(a => a.Id).ToArray() });
                }
                var territories = new List<S4WorldTerritory>();
                foreach (var t in layout.territories)
                {
                    var measured = requests.Where(r => r.TerritoryId == t.id).Select(r => r.Result.Position).ToArray();
                    float min = measured.Min(p => p.y) + t.minimumHeightOffset, max = measured.Max(p => p.y) + t.maximumHeightOffset;
                    var center = publicAnchors.First(a => a.Id == t.poi + "/ground").Position;
                    territories.Add(new S4WorldTerritory { Id = t.id, PlaceId = t.poi, Name = t.name, GroundAnchor = center, RadiusMeters = t.radiusMeters,
                        MeasuredBounds = new Bounds(new Vector3(center.x, (min + max) * .5f, center.z), new Vector3(t.radiusMeters * 2, max - min, t.radiusMeters * 2)), MeasuredGroundSamples = measured.Length });
                }
                return new S4OriginalWorldManifest { Revision = settings.Revision, GeneratedUtc = DateTime.UtcNow.ToString("O"),
                    LayoutSha256 = HashFile(ResolveAsset(AssetDatabase.GetAssetPath(settings.HorizontalLayout))), ArtState = settings.AllowGeometryOnly ? "geometry-only-no-final-art-claim" : "authored-inputs-bound-pending-visual-T4",
                    Surface = new S4SurfaceManifest { WorldId = settings.WorldId, Tiles = tiles.ToArray() }, Anchors = publicAnchors, Places = exportedPlaces.ToArray(), Territories = territories.ToArray(),
                    SafeZones = layout.safeZones.Select(s => new S4WorldSafeZone { PlaceId = s.poi, RadiusMeters = s.radiusMeters,
                        GroundAnchor = publicAnchors.First(a => a.Id == s.poi + "/ground").Position }).ToArray(),
                    Water = water.ToArray(), NavigationSources = navigation.ToArray(), SourcePins = pins.Values.OrderBy(p => p.Path, StringComparer.Ordinal).ToArray(),
                    BuildScenes = settings.ExistingEntrypointScenes.Concat(scenes).Distinct().ToArray(),
                    RemainingProduction = new[] { "T4 compile/import/collision seams/retained S3 XYZ", "high-detail model fitting and biome texture blending", "vegetation density/LODs/occlusion/instancing profiling",
                        "actual tiled NavMesh bake/agent seams", "lighting/reflection probes/weather/wetness", "server-authorized NPC/service/garage/water/search bindings and territory activation", "real game traversal/video/build version and owner acceptance" } };
            }
            void SaveAsset(Object asset, string path)
            {
                if (File.Exists(ResolveAsset(path)) || AssetDatabase.LoadMainAssetAtPath(path) != null) throw new InvalidOperationException("S4_REFUSE_ASSET_OVERWRITE " + path);
                AssetDatabase.CreateAsset(asset, path); PinSingle(path, "generated-geometry-or-material");
            }
            void Evidence(string relative)
            {
                string path = RepositoryFile(relative); pins["repo:" + relative] = new S4WorldSourcePin { Path = "repo:" + relative, Sha256 = HashFile(path), Role = "provenance-license-or-source-evidence" };
            }
            void PinAsset(string path, string role)
            {
                if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("S4_PERSISTENT_ASSET_REQUIRED");
                PinSingle(path, role);
                foreach (string dependency in AssetDatabase.GetDependencies(path, true))
                {
                    if (dependency == path || AssetDatabase.IsValidFolder(dependency)) continue;
                    if (dependency.StartsWith("Assets/", StringComparison.Ordinal) || dependency.StartsWith("Packages/", StringComparison.Ordinal)) PinSingle(dependency, "authored-dependency");
                    else pins["unity:" + dependency] = new S4WorldSourcePin { Path = "unity:" + dependency, Role = "unity-builtin-resource", EngineVersion = Application.unityVersion };
                }
            }
            void PinSingle(string path, string role)
            {
                pins[path] = new S4WorldSourcePin { Path = path, Guid = AssetDatabase.AssetPathToGUID(path), Sha256 = HashFile(ResolveAsset(path)), Role = role };
                string meta = ResolveAsset(path) + ".meta";
                if (File.Exists(meta)) pins[path + ".meta"] = new S4WorldSourcePin { Path = path + ".meta", Sha256 = HashFile(meta), Role = role + "-meta" };
            }
            void WriteRun(string state, string failure) => File.WriteAllText(ResolveAsset(root + "/RUN.json"), JsonUtility.ToJson(new RunState { Revision = settings.Revision, State = state, CompletedTiles = tiles.Count, Failure = failure, UpdatedUtc = DateTime.UtcNow.ToString("O") }, true));
            static void WriteNew(string path, string text)
            {
                using var stream = new FileStream(ResolveAsset(path), FileMode.CreateNew, FileAccess.Write); using var writer = new StreamWriter(stream); writer.Write(text);
            }

            // Реализация source geometry/vegetation находится во второй части того же run; не runtime генерация.
            void AddLegacy(Rect rect, string folder, Transform parent, bool collision) => ImportLegacy(rect, folder, parent, collision);
            void AddOverrides(Rect rect, string folder, Transform parent)
            {
                foreach (var input in settings.VisualOverrides) ImportVisualOverride(input, rect, folder, parent);
            }
            void AddVegetation(Rect rect, Transform parent, bool collision) => PlaceVegetation(rect, parent, collision);

            void ImportLegacy(Rect rect, string folder, Transform parent, bool collision)
            {
                if (!rect.Overlaps(settings.LegacyGroundRect)) return;
                Rect clipped = Rect.MinMaxRect(Mathf.Max(rect.xMin, settings.LegacyGroundRect.xMin), Mathf.Max(rect.yMin, settings.LegacyGroundRect.yMin),
                    Mathf.Min(rect.xMax, settings.LegacyGroundRect.xMax), Mathf.Min(rect.yMax, settings.LegacyGroundRect.yMax));
                if (collision)
                {
                    int index = 0;
                    foreach (var collider in legacyColliders.Concat(legacyStructureInstance.GetComponentsInChildren<Collider>(false).Where(c => c.enabled && !c.isTrigger)))
                    {
                        Mesh source; Matrix4x4 matrix;
                        if (collider is MeshCollider mc) { source = mc.sharedMesh; matrix = mc.transform.localToWorldMatrix; }
                        else
                        {
                            var box = (BoxCollider)collider; source = S4WorldMesh.Box(box.size, 1);
                            matrix = box.transform.localToWorldMatrix * Matrix4x4.Translate(box.center);
                        }
                        var data = CombineClipped(source, matrix, clipped, "legacy-collision-" + index);
                        if (collider is BoxCollider) Object.DestroyImmediate(source);
                        if (data.vertexCount == 0) { Object.DestroyImmediate(data); index++; continue; }
                        if (legacyColliders.Contains(collider)) ValidateLegacyGroundEdge(data);
                        string path = folder + "/legacy-collision-" + index++ + ".asset"; SaveAsset(data, path);
                        var root = Child("legacy/" + index + "/" + Hierarchy(collider.transform), parent);
                        var shelter = collider.GetComponentInParent<S4ShelterStructure>();
                        if (shelter != null) root.AddComponent<S4ShelterStructure>().StructureId = shelter.StructureId;
                        var target = MeshCollision("preserved-source-collision", data, Vector3.zero, root.transform); target.sharedMaterial = collider.sharedMaterial;
                        var sourceSurface = collider.GetComponentInParent<S2BallisticSurface>();
                        if (sourceSurface != null) Surface(target, sourceSurface.Kind, sourceSurface.ThicknessMetres);
                    }
                }
                else
                {
                    ImportVisualMeshes(legacyInstance, Matrix4x4.identity, clipped, folder, "legacy-ground", parent);
                    ImportVisualMeshes(legacyStructureInstance, Matrix4x4.identity, clipped, folder, "legacy-structures", parent);
                }
            }
            Mesh CombineClipped(Mesh source, Matrix4x4 matrix, Rect rect, string name)
            {
                var combines = new List<CombineInstance>(); var temporary = new List<Mesh>();
                for (int sub = 0; sub < source.subMeshCount; sub++)
                {
                    var clipped = S4WorldMesh.Clip(source, sub, matrix, rect, Vector3.zero, name); temporary.Add(clipped);
                    if (clipped.vertexCount > 0) combines.Add(new CombineInstance { mesh = clipped, transform = Matrix4x4.identity });
                }
                var result = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                if (combines.Count > 0) result.CombineMeshes(combines.ToArray(), true, false);
                foreach (var mesh in temporary) Object.DestroyImmediate(mesh); return result;
            }
            void ValidateLegacyGroundEdge(Mesh mesh)
            {
                var vertices = mesh.vertices; var normals = mesh.normals; Rect r = settings.LegacyGroundRect;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var p = vertices[i]; if (normals[i].y < .7f) continue;
                    bool edge = Mathf.Abs(p.x - r.xMin) < .001f || Mathf.Abs(p.x - r.xMax) < .001f || Mathf.Abs(p.z - r.yMin) < .001f || Mathf.Abs(p.z - r.yMax) < .001f;
                    if (edge && Mathf.Abs(p.y - field.Height(p.x, p.z)) > .002f) throw new InvalidOperationException("S4_LEGACY_APRON_EDGE_NOT_CONTINUOUS " + p);
                }
            }
            void ImportVisualOverride(S4VisualOverride input, Rect rect, string folder, Transform parent)
            {
                Matrix4x4 placement = Matrix4x4.TRS(input.WorldPosition, Quaternion.Euler(0, input.Yaw, 0), Vector3.one);
                ImportVisualMeshes(input.Prefab, placement, rect, folder, "override-" + Safe(input.StructureId), parent);
            }
            void ImportVisualMeshes(GameObject source, Matrix4x4 placement, Rect rect, string folder, string id, Transform parent)
            {
                var generated = new Dictionary<Renderer, List<Renderer>>(); int sequence = 0;
                foreach (var filter in source.GetComponentsInChildren<MeshFilter>(false))
                {
                    var renderer = filter.GetComponent<MeshRenderer>(); if (renderer == null || !renderer.enabled) continue;
                    Matrix4x4 matrix = placement * filter.transform.localToWorldMatrix;
                    if (!Overlaps(rect, S4WorldMesh.WorldBounds(filter.sharedMesh, matrix))) continue;
                    var list = new List<Renderer>(); generated.Add(renderer, list);
                    for (int sub = 0; sub < filter.sharedMesh.subMeshCount; sub++)
                    {
                        var clipped = S4WorldMesh.Clip(filter.sharedMesh, sub, matrix, rect, Vector3.zero, id);
                        if (clipped.vertexCount == 0) { Object.DestroyImmediate(clipped); continue; }
                        string path = folder + "/" + id + "-visual-" + sequence++ + ".asset"; SaveAsset(clipped, path);
                        list.Add(MeshVisual(id + "/" + Hierarchy(filter.transform) + "/" + sub, clipped, Vector3.zero, Quaternion.identity, parent,
                            new[] { CloneSourceMaterial(renderer.sharedMaterials[sub]) }));
                    }
                }
                foreach (var sourceLod in source.GetComponentsInChildren<LODGroup>(false))
                {
                    var levels = sourceLod.GetLODs().Select(lod => new LOD(lod.screenRelativeTransitionHeight,
                        lod.renderers.Where(r => r != null && generated.ContainsKey(r)).SelectMany(r => generated[r]).ToArray())).ToArray();
                    if (!levels.Any(lod => lod.renderers.Length > 0)) continue;
                    // LODGroup управляет ссылками renderer; они должны быть его детьми для корректного bounds.
                    var groupRoot = Child(id + "/lod-group/" + Hierarchy(sourceLod.transform), parent);
                    foreach (var renderer in levels.SelectMany(l => l.renderers).Distinct()) renderer.transform.SetParent(groupRoot.transform, true);
                    var group = groupRoot.AddComponent<LODGroup>(); group.SetLODs(levels); group.RecalculateBounds();
                }
            }
            Material CloneSourceMaterial(Material source)
            {
                string asset = AssetDatabase.GetAssetPath(source); string guid = AssetDatabase.AssetPathToGUID(asset);
                if (string.IsNullOrEmpty(guid) || !(asset.StartsWith("Assets/", StringComparison.Ordinal) || asset.StartsWith("Packages/", StringComparison.Ordinal)))
                    throw new InvalidOperationException("S4_PERSISTENT_SOURCE_MATERIAL_REQUIRED");
                if (!sourceMaterials.TryGetValue(guid, out var clone))
                {
                    clone = new Material(source) { name = source.name + "-S4", enableInstancing = true };
                    SaveAsset(clone, root + "/Materials/source-" + guid + ".mat"); sourceMaterials.Add(guid, clone);
                }
                return clone;
            }
            void PlaceVegetation(Rect rect, Transform parent, bool collision)
            {
                foreach (var input in settings.Vegetation)
                {
                    Bounds sourceBounds = PrefabBounds(input.Prefab); float margin = Mathf.Max(sourceBounds.extents.magnitude * input.MaximumScale, 3);
                    for (int gz = Mathf.CeilToInt(rect.yMin / input.SpacingMeters); gz < rect.yMax / input.SpacingMeters; gz++)
                        for (int gx = Mathf.CeilToInt(rect.xMin / input.SpacingMeters); gx < rect.xMax / input.SpacingMeters; gx++)
                        {
                            float hash = field.Hash(gx + input.Id.Length * 97, gz - input.Id.Length * 71);
                            if (hash < (input.Kind == "tree" ? .38f : .79f)) continue;
                            float x = (gx + field.Hash(gx, gz + 71) * .7f + .15f) * input.SpacingMeters;
                            float z = (gz + field.Hash(gx + 33, gz) * .7f + .15f) * input.SpacingMeters;
                            if (x - margin <= rect.xMin || x + margin >= rect.xMax || z - margin <= rect.yMin || z + margin >= rect.yMax || !field.SuitableVegetation(x, z)) continue;
                            string id = "vegetation/" + input.Id + "/" + gx + "/" + gz;
                            float scale = Mathf.Lerp(input.MinimumScale, input.MaximumScale, field.Hash(gx - 19, gz + 41));
                            var rootObject = Child(id, parent); rootObject.transform.SetPositionAndRotation(new Vector3(x, field.Height(x, z), z), Quaternion.Euler(0, hash * 360, 0));
                            rootObject.transform.localScale = Vector3.one * scale;
                            if (collision)
                            {
                                var nodes = new Dictionary<Transform, Transform> { { input.Prefab.transform, rootObject.transform } };
                                foreach (var original in input.Prefab.GetComponentsInChildren<Collider>(false))
                                {
                                    if (!original.enabled || original.isTrigger) continue;
                                    // Сохраняется полная иерархическая матрица: включая повёрнутые/смещённые коллайдеры дерева.
                                    var node = CopyTransformChain(original.transform, nodes);
                                    Collider target;
                                    if (original is BoxCollider b) { var box = node.gameObject.AddComponent<BoxCollider>(); box.center = b.center; box.size = b.size; target = box; }
                                    else { var mesh = node.gameObject.AddComponent<MeshCollider>(); mesh.sharedMesh = ((MeshCollider)original).sharedMesh; target = mesh; }
                                    target.sharedMaterial = original.sharedMaterial;
                                    var sourceSurface = original.GetComponentInParent<S2BallisticSurface>();
                                    Surface(target, sourceSurface == null ? input.Kind == "tree" ? S2SurfaceKind.Wood : S2SurfaceKind.Stone : sourceSurface.Kind,
                                        sourceSurface == null ? .35f : sourceSurface.ThicknessMetres);
                                }
                            }
                            else
                            {
                                var instance = (GameObject)PrefabUtility.InstantiatePrefab(input.Prefab, rootObject.transform);
                                instance.transform.localPosition = Vector3.zero; instance.transform.localRotation = Quaternion.identity; instance.transform.localScale = Vector3.one;
                                foreach (var c in instance.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                                foreach (var behaviour in instance.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(behaviour);
                                foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true)) renderer.sharedMaterials = renderer.sharedMaterials.Select(CloneSourceMaterial).ToArray();
                                foreach (var transform in instance.GetComponentsInChildren<Transform>(true))
                                    GameObjectUtility.SetStaticEditorFlags(transform.gameObject, StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
                            }
                        }
                }
            }
            static Transform CopyTransformChain(Transform source, Dictionary<Transform, Transform> nodes)
            {
                if (nodes.TryGetValue(source, out var existing)) return existing;
                Transform parent = CopyTransformChain(source.parent, nodes);
                var result = Child(source.name, parent).transform; result.localPosition = source.localPosition; result.localRotation = source.localRotation; result.localScale = source.localScale;
                nodes.Add(source, result); return result;
            }
        }

        static void ValidateStaticPrefab(GameObject prefab, bool needCollision, bool needLod)
        {
            if (PrefabUtility.GetPrefabAssetType(prefab) == PrefabAssetType.NotAPrefab || prefab.GetComponentsInChildren<NetworkObject>(true).Length != 0 ||
                prefab.GetComponentsInChildren<Rigidbody>(true).Length != 0 || prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length != 0 ||
                prefab.GetComponentsInChildren<MonoBehaviour>(true).Any(m => m == null || !(m is S4ShelterStructure) && !(m is S2BallisticSurface)))
                throw new InvalidOperationException("S4_AUTHORED_STATIC_PREFAB_REQUIRED " + prefab.name);
            if (prefab.GetComponentsInChildren<Component>(true).Any(c => c == null || !(c is Transform) && !(c is MeshFilter) && !(c is MeshRenderer) && !(c is BoxCollider) && !(c is MeshCollider) && !(c is LODGroup) && !(c is S4ShelterStructure) && !(c is S2BallisticSurface)))
                throw new InvalidOperationException("S4_STATIC_COMPONENT_ALLOWLIST_REQUIRED " + prefab.name);
            if (prefab.transform.position != Vector3.zero || prefab.transform.rotation != Quaternion.identity || prefab.transform.localScale != Vector3.one)
                throw new InvalidOperationException("S4_METRIC_IDENTITY_PREFAB_ROOT_REQUIRED " + prefab.name);
            var colliders = prefab.GetComponentsInChildren<Collider>(false).Where(c => c.enabled && !c.isTrigger).ToArray();
            if (needCollision && colliders.Length == 0 || colliders.Any(c => !(c is BoxCollider) && !(c is MeshCollider))) throw new InvalidOperationException("S4_AUTHORED_BOX_OR_MESH_COLLISION_REQUIRED " + prefab.name);
            if (needLod && prefab.GetComponentsInChildren<LODGroup>(false).Length == 0) throw new InvalidOperationException("S4_AUTHORED_LOD_INPUT_REQUIRED " + prefab.name);
            if (prefab.GetComponentsInChildren<MeshRenderer>(false).Length == 0) throw new InvalidOperationException("S4_AUTHORED_VISUAL_GEOMETRY_REQUIRED " + prefab.name);
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(false))
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (filter.sharedMesh == null || !filter.sharedMesh.isReadable || renderer == null || renderer.sharedMaterials.Length != filter.sharedMesh.subMeshCount || renderer.sharedMaterials.Any(m => m == null))
                    throw new InvalidOperationException("S4_READABLE_STATIC_MESH_AND_MATERIALS_REQUIRED " + prefab.name);
            }
            foreach (var mesh in colliders.OfType<MeshCollider>()) if (mesh.sharedMesh == null || !mesh.sharedMesh.isReadable || mesh.convex) throw new InvalidOperationException("S4_READABLE_STATIC_NONCONVEX_COLLISION_MESH_REQUIRED " + prefab.name);
        }
        static void ValidateGeneratedScene(GameObject root, bool collision)
        {
            if (root.GetComponentsInChildren<NetworkObject>(true).Length != 0 || root.GetComponentsInChildren<S4SurfaceTileContent>(true).Length != 1 ||
                collision && (root.GetComponentsInChildren<Collider>(false).Length == 0 || root.GetComponentsInChildren<Renderer>(true).Length != 0) ||
                !collision && root.GetComponentsInChildren<Collider>(true).Length != 0) throw new InvalidOperationException("S4_GENERATED_STATIC_ROLE_INVALID");
        }
        static bool TrySupport(IEnumerable<Collider> colliders, Vector3 position, float top, float bottom, out RaycastHit best, out Collider support)
        {
            best = default; support = null; float nearest = float.PositiveInfinity; var ray = new Ray(new Vector3(position.x, top, position.z), Vector3.down);
            foreach (var collider in colliders)
            {
                if (!collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy) continue;
                if (collider.Raycast(ray, out var hit, top - bottom) && hit.distance < nearest)
                { nearest = hit.distance; best = hit; support = collider; }
            }
            return support != null;
        }
        static GameObject Child(string id, Transform parent)
        {
            var go = new GameObject(id); go.transform.SetParent(parent, false); SetStatic(go); return go;
        }
        static void SetStatic(GameObject go) => GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
        static MeshRenderer MeshVisual(string id, Mesh mesh, Vector3 position, Quaternion rotation, Transform parent, Material[] materials)
        {
            var go = Child(id, parent); go.transform.localPosition = position; go.transform.localRotation = rotation;
            go.AddComponent<MeshFilter>().sharedMesh = mesh; var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterials = materials; return renderer;
        }
        static MeshCollider MeshCollision(string id, Mesh mesh, Vector3 position, Transform parent, Quaternion rotation = default)
        {
            var go = Child(id, parent); go.transform.localPosition = position; go.transform.localRotation = rotation == default ? Quaternion.identity : rotation;
            var collider = go.AddComponent<MeshCollider>(); collider.sharedMesh = mesh; return collider;
        }
        static void PartSurface(Collider collider, WorldPart part) => Surface(collider,
            part.MaterialRole == "timber" ? S2SurfaceKind.Wood : part.MaterialRole == "roof" || part.MaterialRole == "steel" ? S2SurfaceKind.Metal : S2SurfaceKind.Stone,
            Mathf.Clamp(Mathf.Min(part.Size.x, part.Size.y, part.Size.z), .001f, 2));
        static void Surface(Collider collider, S2SurfaceKind kind, float thickness)
        {
            var surface = collider.gameObject.GetComponent<S2BallisticSurface>() ?? collider.gameObject.AddComponent<S2BallisticSurface>(); surface.Kind = kind; surface.ThicknessMetres = thickness;
        }
        static Bounds PrefabBounds(GameObject prefab)
        {
            var renderers = prefab.GetComponentsInChildren<Renderer>(false);
            if (renderers.Length == 0) throw new InvalidOperationException("S4_PREFAB_HAS_NO_RENDERERS " + prefab.name);
            Bounds bounds = renderers[0].bounds; foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds); return bounds;
        }
        static bool Overlaps(Rect rect, Bounds bounds) => bounds.max.x >= rect.xMin && bounds.min.x <= rect.xMax && bounds.max.z >= rect.yMin && bounds.min.z <= rect.yMax;
        static bool Contains(Rect rect, Bounds bounds) => bounds.min.x >= rect.xMin && bounds.max.x <= rect.xMax && bounds.min.z >= rect.yMin && bounds.max.z <= rect.yMax;
        static int TileCoordinate(float value) => Mathf.FloorToInt((value + 10240) / 640);
        static string Safe(string value) => Regex.Replace(value, "[^A-Za-z0-9_.-]", "_");
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        static string Hierarchy(Transform transform) => transform.parent == null ? transform.name : Hierarchy(transform.parent) + "/" + transform.name;
        static string ColliderId(Collider collider) => Hierarchy(collider.transform) + "/collider-" + Array.IndexOf(collider.GetComponents<Collider>(), collider);
        [Serializable] sealed class RunState { public string Revision, State, Failure, UpdatedUtc; public int CompletedTiles; }
        [Serializable] sealed class SceneList { public string[] Scenes; }
    }
}
