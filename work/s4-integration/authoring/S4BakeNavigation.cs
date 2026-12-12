using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DevGame.S1;
using DevGame.S4.WorldContent;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace DevGame.S4.Editor
{
    // Производство persistent NavMesh для уже изготовленных собственных collision сцен, без запуска игры.
    public static class S4BakeNavigation
    {
        const string Root = "Assets/DevGame/S4/OriginalWorld/original-002";
        const string Author = "Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
        const string AuthorSha = "f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4";
        const string SettingsId = "agent0-radius0.5-height2-climb0.75-slope45-voxel0.25-tile128-workers2-v1";
        [Serializable] sealed class Catalog { public string Schema; public TileSources[] Tiles; }
        [Serializable] sealed class TileSources { public string Id, CollisionScene, SourcePath, Sha256; public int Count; }
        [Serializable] sealed class Bundle { public S4WorldNavSource[] Sources; }
        [Serializable] sealed class TileReceipt
        {
            public string TileId, Settings, SourceCatalogSha256, ScenePath, SceneBefore, SceneAfter, DataPath, DataSha256, DataMetaSha256;
            public int SourceCount; public double ElapsedSeconds;
        }
        static string Hash(string path) { using var sha = SHA256.Create(); using var f = File.OpenRead(path); return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant(); }
        static void Require(bool value, string code) { if (!value) throw new InvalidOperationException(code); }
        static void NewJson(string path, object value) { using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write); using var writer = new StreamWriter(file); writer.Write(JsonUtility.ToJson(value, true)); }
        static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
        public static void Run()=>Bake(false);
        public static void PrepareNavigationOutsideResources()=>Bake(true);
        static void Bake(bool preparingResources)
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode && Hash(Author) == AuthorSha, "S4_NAV_AUTHOR_PIN_OR_PLAY");
            for (int i = 0; i < SceneManager.sceneCount; i++) Require(!SceneManager.GetSceneAt(i).isDirty, "S4_NAV_UNSAVED_SCENE");
            Require(Hash("Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity")=="2dab5017419a2ee28505c5594da8f22a492895f3ae30dd8afc70a6a0c52ddc1a", "S4_NAV_ROOT_ENTRY_CHANGED");
            EditorSceneManager.OpenScene("Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity", OpenSceneMode.Single);
            string final = Root + "/manifest-navigable.json"; Require(!File.Exists(final), "S4_NAV_FINAL_REFUSE_OVERWRITE");
            var manifest = JsonUtility.FromJson<S4OriginalWorldManifest>(File.ReadAllText(Root + (preparingResources ? "/manifest-services.json" : "/manifest-resources.json")));
            Require(!preparingResources||!File.Exists(Root+"/manifest-navigation-prepared.json"),"S4_NAV_PREPARATION_REFUSE_OVERWRITE");
            Require(manifest != null && manifest.Revision == "original-002" && manifest.Surface?.Tiles?.Length == 1024 && !manifest.RuntimeActivationApproved, "S4_NAV_GENERATED_MANIFEST_REQUIRED");
            Require(Hash(manifest.NavigationSourceCatalog) == manifest.NavigationSourceCatalogSha256, "S4_NAV_CATALOG_PIN");
            var catalog = JsonUtility.FromJson<Catalog>(File.ReadAllText(manifest.NavigationSourceCatalog));
            Require(catalog?.Schema == "devgame-s4-navigation-catalog-v1" && catalog.Tiles?.Length == 1024, "S4_NAV_CATALOG_SCHEMA");
            var byScene = catalog.Tiles.ToDictionary(t => t.CollisionScene, StringComparer.Ordinal);
            var sourceZ = manifest.Surface.Tiles.ToDictionary(t => byScene[t.CollisionScene].SourcePath, t => t.Z, StringComparer.Ordinal);
            var scenePins = manifest.SourcePins.Where(p => p.Role == "generated-collision-scene").ToDictionary(p => p.Path, p => p.Sha256, StringComparer.Ordinal);
            var pins = manifest.SourcePins.ToDictionary(p => p.Path, StringComparer.Ordinal);
            string receiptDir = Path.Combine(Repo, "work/s4-integration/navigation-production"); Directory.CreateDirectory(receiptDir);
            Directory.CreateDirectory(Root + "/NavigationData"); AssetDatabase.Refresh();
            var settings = NavMesh.GetSettingsByID(0); Require(settings.agentTypeID == 0, "S4_NAV_AGENT0_REQUIRED");
            settings.agentRadius = .5f; settings.agentHeight = 2; settings.agentClimb = .75f; settings.agentSlope = 45;
            settings.overrideVoxelSize = true; settings.voxelSize = .25f; settings.overrideTileSize = true; settings.tileSize = 128; settings.maxJobWorkers = 2; settings.minRegionArea = 1; settings.buildHeightMesh = false;
            var cache = new Dictionary<string, NavMeshBuildSource[]>(StringComparer.Ordinal);
            var resourceTiles=new HashSet<string>(manifest.Anchors.Where(a=>a.Kind=="water-service"||a.Kind=="search-source-candidate").Select(a=>manifest.Surface.Tiles.Single(t=>t.X==Mathf.FloorToInt((a.Position.x-manifest.Surface.Origin.x)/manifest.Surface.TileMeters)&&t.Z==Mathf.FloorToInt((a.Position.z-manifest.Surface.Origin.y)/manifest.Surface.TileMeters)).Id),StringComparer.Ordinal);
            Require(resourceTiles.Count>0&&resourceTiles.Count<100,"S4_NAV_RESOURCE_TILE_CENSUS");
            var previous = SceneManager.GetActiveScene(); int completed = 0;
            try
            {
                foreach (var tile in manifest.Surface.Tiles.OrderBy(t => t.Z).ThenBy(t => t.X))
                {
                    if(preparingResources&&resourceTiles.Contains(tile.Id))continue;
                    Require(Hash(Author) == AuthorSha, "S4_NAV_AUTHOR_CHANGED");
                    string receiptPath = Path.Combine(receiptDir, tile.Id + ".json"), dataPath = Root + "/NavigationData/" + tile.Id + ".asset";
                    if (File.Exists(receiptPath))
                    {
                        var done = JsonUtility.FromJson<TileReceipt>(File.ReadAllText(receiptPath));
                        Require(done != null && done.Settings == SettingsId && done.TileId == tile.Id && done.SourceCatalogSha256 == manifest.NavigationSourceCatalogSha256 && (done.SceneBefore == scenePins[tile.CollisionScene] || done.SceneAfter == scenePins[tile.CollisionScene]) && done.SceneAfter == Hash(tile.CollisionScene) && done.DataPath == dataPath && done.DataSha256 == Hash(dataPath) && done.DataMetaSha256 == Hash(dataPath + ".meta"), "S4_NAV_RESUME_RECEIPT_MISMATCH");
                        AddPins(done); completed++; continue;
                    }
                    Require(!File.Exists(dataPath) && Hash(tile.CollisionScene) == scenePins[tile.CollisionScene], "S4_NAV_UNRECEIPTED_PARTIAL_OR_SCENE_DRIFT");
                    double began = EditorApplication.timeSinceStartup; var sources = new List<NavMeshBuildSource>();
                    foreach (var neighbor in manifest.Surface.Tiles.Where(t => Mathf.Abs(t.X - tile.X) <= 1 && Mathf.Abs(t.Z - tile.Z) <= 1).OrderBy(t => t.Id, StringComparer.Ordinal))
                    {
                        var record = byScene[neighbor.CollisionScene];
                        if (!cache.TryGetValue(record.SourcePath, out var loaded))
                        {
                            Require(Hash(record.SourcePath) == record.Sha256, "S4_NAV_SOURCE_PIN");
                            var bundle = JsonUtility.FromJson<Bundle>(File.ReadAllText(record.SourcePath)); Require(bundle?.Sources?.Length == record.Count && record.Count > 0, "S4_NAV_SOURCE_SCHEMA");
                            loaded = bundle.Sources.Select(ConvertSource).ToArray(); cache.Add(record.SourcePath, loaded);
                        }
                        sources.AddRange(loaded);
                    }
                    // Все datasets используют единую origin0 и сетку32м:640 делится на32 без смещения швов.
                    var bounds = new Bounds(new Vector3(-10240 + tile.X * 640 + 320, (tile.MinimumY + tile.MaximumY) * .5f, -10240 + tile.Z * 640 + 320), new Vector3(640, tile.MaximumY - tile.MinimumY, 640));
                    var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
                    Require(data != null, "S4_NAV_EMPTY_TILE:" + tile.Id); data.name = tile.Id + "-navigation"; AssetDatabase.CreateAsset(data, dataPath); AssetDatabase.SaveAssets();
                    Scene scene = default;
                    try
                    {
                        scene = EditorSceneManager.OpenScene(tile.CollisionScene, OpenSceneMode.Additive); SceneManager.SetActiveScene(scene);
                        var markers = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<S4SurfaceTileContent>(true)).ToArray();
                        Require(markers.Length == 1 && markers[0].TileId == tile.Id && markers[0].Role == S4SurfaceTileRole.Collision && markers[0].Navigation == null, "S4_NAV_COLLISION_MARKER_INVALID");
                        markers[0].Navigation = data; markers[0].NavigationPosition = Vector3.zero; markers[0].NavigationRotation = Quaternion.identity;
                        EditorSceneManager.MarkSceneDirty(scene); Require(EditorSceneManager.SaveScene(scene, tile.CollisionScene, false), "S4_NAV_SCENE_SAVE_FAILED");
                    }
                    finally { if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous); }
                    var receipt = new TileReceipt { TileId = tile.Id, Settings = SettingsId, SourceCatalogSha256 = manifest.NavigationSourceCatalogSha256, ScenePath = tile.CollisionScene, SceneBefore = scenePins[tile.CollisionScene], SceneAfter = Hash(tile.CollisionScene), DataPath = dataPath, DataSha256 = Hash(dataPath), DataMetaSha256 = Hash(dataPath + ".meta"), SourceCount = sources.Count, ElapsedSeconds = EditorApplication.timeSinceStartup - began };
                    NewJson(receiptPath, receipt); AddPins(receipt); completed++;
                    if (completed % 8 == 0)
                    {
                        foreach (var key in cache.Keys.Where(k => sourceZ[k] < tile.Z - 1 || sourceZ[k] > tile.Z + 1).ToArray()) cache.Remove(key);
                        EditorUtility.UnloadUnusedAssetsImmediate(); Debug.Log("S4_NAVIGATION_PROGRESS tiles=" + completed + "/1024");
                    }
                }
                manifest.SourcePins = pins.Values.OrderBy(p => p.Path, StringComparer.Ordinal).ToArray();
                if(preparingResources)
                {
                    Require(completed==1024-resourceTiles.Count,"S4_NAV_PREPARATION_CENSUS");
                    foreach(var tile in manifest.Surface.Tiles.Where(t=>resourceTiles.Contains(t.Id)))
                        Require(Hash(tile.CollisionScene)==scenePins[tile.CollisionScene]&&!File.Exists(Root+"/NavigationData/"+tile.Id+".asset"),"S4_NAV_RESOURCE_TILE_CHANGED");
                    NewJson(Root+"/manifest-navigation-prepared.json",manifest);AssetDatabase.Refresh();Require(Hash(Author)==AuthorSha,"S4_NAV_PREPARATION_AUTHOR_FINAL");
                    Debug.Log("S4_NAVIGATION_PREPARED completed="+completed+" deferredResourceTiles="+resourceTiles.Count+"; no runtime/full navigation PASS");return;
                }
                Require(completed==1024,"S4_NAV_FINAL_CENSUS");
                manifest.RemainingProduction = manifest.RemainingProduction.Concat(new[] { "Tiled NavMesh generated; runtime seam/migration/cancellation/unload checks still required in T4" }).ToArray();
                NewJson(final, manifest);
                // Клиент читает компактный immutable runtime manifest; полный census остаётся отдельным pinned evidence.
                var runtime = JsonUtility.FromJson<S4OriginalWorldManifest>(JsonUtility.ToJson(manifest));
                runtime.SourcePins = Array.Empty<S4WorldSourcePin>(); runtime.EvidenceManifest = final; runtime.EvidenceManifestSha256 = Hash(final);
                NewJson(Root + "/manifest-runtime.json", runtime);
                AssetDatabase.Refresh(); Require(Hash(Author) == AuthorSha, "S4_NAV_AUTHOR_FINAL_PIN");
                Debug.Log("S4_TILED_NAVIGATION_CREATED tiles=" + completed + "; runtime paths/game not verified");
            }
            finally { if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous); }
            void AddPins(TileReceipt receipt)
            {
                pins[receipt.ScenePath].Sha256 = receipt.SceneAfter;
                pins[receipt.DataPath] = new S4WorldSourcePin { Path = receipt.DataPath, Role = "generated-navigation-data", Guid = AssetDatabase.AssetPathToGUID(receipt.DataPath), Sha256 = receipt.DataSha256 };
                pins[receipt.DataPath + ".meta"] = new S4WorldSourcePin { Path = receipt.DataPath + ".meta", Role = "generated-navigation-data-meta", Sha256 = receipt.DataMetaSha256 };
            }
        }
        static NavMeshBuildSource ConvertSource(S4WorldNavSource source)
        {
            Require(source != null && source.Area >= 0 && source.Area < 32, "S4_NAV_SOURCE_AREA");
            var result = new NavMeshBuildSource { area = source.Area, transform = Matrix4x4.TRS(source.Position, source.Rotation, source.Scale) };
            if (source.Shape == "Mesh") { result.shape = NavMeshBuildSourceShape.Mesh; result.sourceObject = AssetDatabase.LoadAssetAtPath<Mesh>(source.MeshAssetPath); Require(result.sourceObject != null, "S4_NAV_SOURCE_MESH_MISSING"); }
            else if (source.Shape == "Box") { result.shape = NavMeshBuildSourceShape.Box; result.size = source.Size; result.transform *= Matrix4x4.Translate(source.Center); }
            else throw new InvalidOperationException("S4_NAV_SOURCE_SHAPE");
            return result;
        }
    }
}
