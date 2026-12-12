#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.QA
{
    // Снимок строится из сохранённых сцен и mesh assets, без чтения исходных height bytes.
    public static partial class TerrainReferenceQa
    {
        private const string Generated = "Assets/Extensions/Zone/Blockout/Generated";
        private const float Tolerance = .001f;

        [Serializable] public sealed class TileSnapshot
        {
            public string id, scenePath, meshAssetPath, colliderMeshAssetPath, vertexFile;
            public int vertexCount, triangleIndexCount, heightColumns, heightRows;
            public Vector3 position, scale;
            public bool colliderMatches, colliderEnabled, colliderConvex, colliderTrigger;
        }
        [Serializable] public sealed class FoundationSnapshot
        {
            public string name, scenePath;
            public Vector3 minimum, maximum;
            public int samples;
            public float terrainMinimum = float.PositiveInfinity, terrainMaximum = float.NegativeInfinity;
            public float maximumBottomGap, minimumTopClearance = float.PositiveInfinity;
        }
        [Serializable] public sealed class RampSnapshot
        {
            public string name, scenePath, meshAssetPath;
            public Vector3 minimum, maximum;
            public int samples;
            public float slope, maximumTerrainIntrusion, maximumBottomGap;
            public bool colliderMatches;
        }
        [Serializable] public sealed class Manifest
        {
            public string utc, unityVersion, status = "running";
            public string coordinates = "Unity local-world; sourceX=localX+13000; sourceZ=localZ+2500; metres";
            public string vertexEncoding = "float32 little-endian XYZ";
            public int sceneCount, vertexCount, duplicateBorderVertices;
            public float maximumSeamDifference;
            public List<TileSnapshot> tiles = new List<TileSnapshot>();
            public List<FoundationSnapshot> foundations = new List<FoundationSnapshot>();
            public List<RampSnapshot> ramps = new List<RampSnapshot>();
            public List<string> failures = new List<string>();
        }
        private sealed class Surface
        {
            public Vector3[] vertices;
            public int[] triangles;
            public Bounds bounds;
        }
        private sealed class BuildingBox
        {
            public string name, scenePath;
            public Bounds bounds;
        }
        private sealed class RampSurface
        {
            public RampSnapshot snapshot;
            public Surface surface;
        }

        [MenuItem("DevGame/QA/Snapshot terrain reference")]
        public static void Capture()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("MAP005_QA_EDIT_MODE_REQUIRED");
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../../work/qa-map005"));
            Directory.CreateDirectory(Path.Combine(output, "vertices"));
            var report = new Manifest { utc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion };
            var surfaces = new List<Surface>();
            var floors = new List<BuildingBox>();
            var foundations = new List<BuildingBox>();
            var ramps = new List<RampSurface>();
            var borders = new Dictionary<string, Vector3>();
            var originalSetup = EditorSceneManager.GetSceneManagerSetup();
            string[] paths = Directory.GetFiles(Generated + "/Scenes", "Chunk_*.unity");
            Array.Sort(paths, StringComparer.Ordinal);
            foreach (string rawPath in paths)
            {
                string path = rawPath.Replace('\\', '/');
                // Preview не меняет открытые сцены и не требует сохранять авторскую работу.
                var scene = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    report.sceneCount++;
                    var terrain = new List<MeshFilter>();
                    foreach (GameObject root in scene.GetRootGameObjects())
                    {
                        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                        {
                            if (filter.sharedMesh != null && filter.sharedMesh.name.StartsWith("Terrain_", StringComparison.Ordinal)) terrain.Add(filter);
                            if (filter.name.EndsWith(" / входной пандус", StringComparison.Ordinal)) ramps.Add(ReadRamp(filter, path));
                        }
                        foreach (var box in root.GetComponentsInChildren<BoxCollider>(true))
                        {
                            if (box.name.EndsWith(" / пол", StringComparison.Ordinal)) floors.Add(ReadBox(box, path));
                            if (box.name.EndsWith(" / основание", StringComparison.Ordinal) || box.name.EndsWith(" / фундамент", StringComparison.Ordinal))
                                foundations.Add(ReadBox(box, path));
                        }
                    }
                    if (terrain.Count != 1) { report.failures.Add("MAP005_QA_TERRAIN_COUNT " + path + " " + terrain.Count); continue; }
                    ReadTerrain(terrain[0], path, output, report, surfaces, borders);
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
            var afterSetup = EditorSceneManager.GetSceneManagerSetup();
            if (!SameSetup(originalSetup, afterSetup)) report.failures.Add("MAP005_QA_EDITOR_SETUP_CHANGED");
            if (report.sceneCount != 100 || report.tiles.Count != 100 || report.vertexCount != 260100)
                report.failures.Add("MAP005_QA_TILE_VERTEX_TOTAL");
            if (report.maximumSeamDifference > Tolerance) report.failures.Add("MAP005_QA_SEAM_MISMATCH");
            CheckFoundations(report, floors, foundations, surfaces);
            CheckRamps(report, floors, ramps, surfaces);
            report.status = report.failures.Count == 0 ? "passed" : "failed";
            File.WriteAllText(Path.Combine(output, "unity-terrain-manifest.json"), JsonUtility.ToJson(report, true));
            Debug.Log("MAP005_QA_SNAPSHOT " + report.status + " scenes=" + report.sceneCount + " vertices=" + report.vertexCount);
            if (report.failures.Count != 0) throw new InvalidDataException(string.Join("; ", report.failures));
        }

        [MenuItem("DevGame/QA/Snapshot full world terrain")]
        public static void CaptureFullWorld() => FullWorldTerrainSnapshot.Start();

        private static void ReadTerrain(MeshFilter filter, string scenePath, string output, Manifest report,
            List<Surface> surfaces, Dictionary<string, Vector3> borders)
        {
            Mesh mesh = filter.sharedMesh;
            var collider = filter.GetComponent<MeshCollider>();
            string id = mesh.name.Substring("Terrain_".Length);
            var tile = new TileSnapshot {
                id = id, scenePath = scenePath, meshAssetPath = AssetDatabase.GetAssetPath(mesh),
                vertexFile = "vertices/" + id + ".xyz.f32", vertexCount = mesh.vertexCount,
                triangleIndexCount = mesh.triangles.Length, position = filter.transform.position, scale = filter.transform.lossyScale,
                colliderMeshAssetPath = collider == null ? null : AssetDatabase.GetAssetPath(collider.sharedMesh),
                colliderMatches = collider != null && collider.sharedMesh == mesh,
                colliderEnabled = collider != null && collider.enabled && filter.gameObject.activeInHierarchy,
                colliderConvex = collider != null && collider.convex, colliderTrigger = collider != null && collider.isTrigger
            };
            report.tiles.Add(tile);
            if (tile.meshAssetPath != Generated + "/Meshes/Terrain_" + id + ".asset") report.failures.Add("MAP005_QA_MESH_PATH " + id);
            if (!tile.colliderMatches || !tile.colliderEnabled || tile.colliderConvex || tile.colliderTrigger)
                report.failures.Add("MAP005_QA_COLLIDER_CONTRACT " + id);
            if (Vector3.Distance(tile.scale, Vector3.one) > Tolerance || Quaternion.Angle(filter.transform.rotation, Quaternion.identity) > Tolerance)
                report.failures.Add("MAP005_QA_TERRAIN_TRANSFORM " + id);
            Vector3[] vertices = mesh.vertices;
            var bounds = new Bounds(filter.transform.TransformPoint(vertices[0]), Vector3.zero);
            using (var writer = new BinaryWriter(File.Create(Path.Combine(output, tile.vertexFile))))
            {
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 local = vertices[i];
                    Vector3 world = filter.transform.TransformPoint(local);
                    vertices[i] = world;
                    if (!Finite(world)) report.failures.Add("MAP005_QA_NONFINITE " + id + " " + i);
                    writer.Write(world.x); writer.Write(world.y); writer.Write(world.z);
                    bounds.Encapsulate(world);
                    if (local.x != 0 && local.x != 500 && local.z != 0 && local.z != 500) continue;
                    string key = world.x.ToString("R", CultureInfo.InvariantCulture) + ":" + world.z.ToString("R", CultureInfo.InvariantCulture);
                    if (borders.TryGetValue(key, out Vector3 other))
                    {
                        report.duplicateBorderVertices++;
                        report.maximumSeamDifference = Mathf.Max(report.maximumSeamDifference, Vector3.Distance(other, world));
                    }
                    else borders.Add(key, world);
                }
            }
            report.vertexCount += vertices.Length;
            surfaces.Add(new Surface { vertices = vertices, triangles = mesh.triangles, bounds = bounds });
        }

        private static BuildingBox ReadBox(BoxCollider box, string path)
        {
            Bounds result = new Bounds(box.transform.TransformPoint(box.center), Vector3.zero);
            for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2)
                result.Encapsulate(box.transform.TransformPoint(box.center + Vector3.Scale(box.size * .5f, new Vector3(x, y, z))));
            return new BuildingBox { name = box.name, scenePath = path, bounds = result };
        }

        private static RampSurface ReadRamp(MeshFilter filter, string path)
        {
            Mesh mesh = filter.sharedMesh;
            if (mesh == null) throw new InvalidDataException("MAP005_QA_RAMP_MESH_MISSING " + path);
            Vector3[] vertices = mesh.vertices;
            var bounds = new Bounds(filter.transform.TransformPoint(vertices[0]), Vector3.zero);
            for (int i = 0; i < vertices.Length; i++) { vertices[i] = filter.transform.TransformPoint(vertices[i]); bounds.Encapsulate(vertices[i]); }
            var collider = filter.GetComponent<MeshCollider>();
            return new RampSurface {
                snapshot = new RampSnapshot { name = filter.name, scenePath = path, meshAssetPath = AssetDatabase.GetAssetPath(mesh),
                    minimum = bounds.min, maximum = bounds.max,
                    colliderMatches = collider != null && collider.sharedMesh == mesh && collider.enabled && filter.gameObject.activeInHierarchy && !collider.convex && !collider.isTrigger },
                surface = new Surface { vertices = vertices, triangles = mesh.triangles, bounds = bounds }
            };
        }

        private static void CheckFoundations(Manifest report, List<BuildingBox> floors, List<BuildingBox> foundations, List<Surface> surfaces)
        {
            if (floors.Count != 5 || foundations.Count != 5) report.failures.Add("MAP005_QA_BUILDING_TOTAL floors=" + floors.Count + " foundations=" + foundations.Count);
            foreach (BuildingBox foundation in foundations)
            {
                var result = new FoundationSnapshot { name = foundation.name, scenePath = foundation.scenePath,
                    minimum = foundation.bounds.min, maximum = foundation.bounds.max };
                report.foundations.Add(result);
                Bounds bounds = foundation.bounds;
                int nx = Mathf.CeilToInt(bounds.size.x / .5f), nz = Mathf.CeilToInt(bounds.size.z / .5f);
                for (int z = 0; z <= nz; z++) for (int x = 0; x <= nx; x++)
                {
                    float px = Mathf.Lerp(bounds.min.x, bounds.max.x, (float)x / nx);
                    float pz = Mathf.Lerp(bounds.min.z, bounds.max.z, (float)z / nz);
                    if (!TryHeight(surfaces, px, pz, out float height)) { report.failures.Add("MAP005_QA_FOUNDATION_NO_TERRAIN " + foundation.name); continue; }
                    result.samples++;
                    result.terrainMinimum = Mathf.Min(result.terrainMinimum, height);
                    result.terrainMaximum = Mathf.Max(result.terrainMaximum, height);
                    result.maximumBottomGap = Mathf.Max(result.maximumBottomGap, bounds.min.y - height);
                    result.minimumTopClearance = Mathf.Min(result.minimumTopClearance, bounds.max.y - height);
                }
                if (result.maximumBottomGap > Tolerance || result.minimumTopClearance < -Tolerance)
                    report.failures.Add("MAP005_QA_FOUNDATION_CONTACT " + foundation.name);
                string prefix = foundation.name.Substring(0, foundation.name.LastIndexOf(" / ", StringComparison.Ordinal));
                BuildingBox floor = floors.Find(value => value.name == prefix + " / пол" && value.scenePath == foundation.scenePath);
                if (floor == null || Mathf.Abs(floor.bounds.min.y - bounds.max.y) > Tolerance)
                    report.failures.Add("MAP005_QA_FOUNDATION_FLOOR " + foundation.name);
            }
        }

        private static void CheckRamps(Manifest report, List<BuildingBox> floors, List<RampSurface> ramps, List<Surface> terrain)
        {
            if (ramps.Count != 5) report.failures.Add("MAP005_QA_RAMP_TOTAL " + ramps.Count);
            foreach (RampSurface ramp in ramps)
            {
                RampSnapshot result = ramp.snapshot;
                report.ramps.Add(result);
                Bounds bounds = ramp.surface.bounds;
                var topSurface = new List<Surface> { ramp.surface };
                float middleX = bounds.center.x;
                bool hasStart = TryHeight(topSurface, middleX, bounds.min.z, out float start);
                bool hasEnd = TryHeight(topSurface, middleX, bounds.max.z, out float end);
                result.slope = (end - start) / bounds.size.z;
                string prefix = result.name.Substring(0, result.name.LastIndexOf(" / ", StringComparison.Ordinal));
                BuildingBox floor = floors.Find(value => value.name == prefix + " / пол" && value.scenePath == result.scenePath);
                if (!result.colliderMatches || !hasStart || !hasEnd || result.slope < -Tolerance || result.slope > .5f + Tolerance ||
                    Mathf.Abs(bounds.size.x - 2.4f) > Tolerance || floor == null || Mathf.Abs(end - floor.bounds.max.y) > Tolerance)
                    report.failures.Add("MAP005_QA_RAMP_CONTRACT " + result.name);
                int nx = Mathf.CeilToInt(bounds.size.x / .5f), nz = Mathf.CeilToInt(bounds.size.z / .5f);
                for (int z = 0; z <= nz; z++) for (int x = 0; x <= nx; x++)
                {
                    float px = Mathf.Lerp(bounds.min.x, bounds.max.x, (float)x / nx);
                    float pz = Mathf.Lerp(bounds.min.z, bounds.max.z, (float)z / nz);
                    if (!TryHeight(terrain, px, pz, out float ground) || !TryHeight(topSurface, px, pz, out float top))
                    { report.failures.Add("MAP005_QA_RAMP_SURFACE_MISSING " + result.name); continue; }
                    result.samples++;
                    result.maximumTerrainIntrusion = Mathf.Max(result.maximumTerrainIntrusion, ground - top);
                    result.maximumBottomGap = Mathf.Max(result.maximumBottomGap, bounds.min.y - ground);
                }
                if (result.maximumTerrainIntrusion > Tolerance || result.maximumBottomGap > Tolerance)
                    report.failures.Add("MAP005_QA_RAMP_CONTACT " + result.name);
            }
        }

        private static bool TryHeight(List<Surface> surfaces, float x, float z, out float height)
        {
            bool found = false; height = float.NegativeInfinity;
            foreach (Surface surface in surfaces)
            {
                if (x < surface.bounds.min.x - Tolerance || x > surface.bounds.max.x + Tolerance || z < surface.bounds.min.z - Tolerance || z > surface.bounds.max.z + Tolerance) continue;
                for (int i = 0; i < surface.triangles.Length; i += 3)
                {
                    Vector3 a = surface.vertices[surface.triangles[i]], b = surface.vertices[surface.triangles[i + 1]], c = surface.vertices[surface.triangles[i + 2]];
                    float denominator = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(denominator) < .000001f) continue;
                    float u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / denominator;
                    float v = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / denominator;
                    float w = 1 - u - v;
                    if (u < -.000001f || v < -.000001f || w < -.000001f) continue;
                    height = Mathf.Max(height, u * a.y + v * b.y + w * c.y);
                    found = true;
                }
            }
            return found;
        }

        private static bool SameSetup(SceneSetup[] a, SceneSetup[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i].path != b[i].path || a[i].isLoaded != b[i].isLoaded || a[i].isActive != b[i].isActive) return false;
            return true;
        }
        private static bool Finite(Vector3 value) => !float.IsNaN(value.x) && !float.IsInfinity(value.x) && !float.IsNaN(value.y) && !float.IsInfinity(value.y) && !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }
}
#endif
