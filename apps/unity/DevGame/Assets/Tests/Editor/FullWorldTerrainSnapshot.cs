#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.QA
{
    public static partial class TerrainReferenceQa
    {
        public static bool IsFullWorldCaptureRunning => FullWorldTerrainSnapshot.IsRunning;

        // Полная проверка не читает exporter bytes и не удерживает 1681 сцену в памяти.
        private static class FullWorldTerrainSnapshot
        {
            private sealed class CaptureState
            {
                public string output;
                public string[] paths;
                public int next;
                public SceneSetup[] originalSetup;
                public readonly Manifest report = new Manifest();
                public readonly List<Surface> settlementSurfaces = new List<Surface>();
                public readonly List<BuildingBox> floors = new List<BuildingBox>();
                public readonly List<BuildingBox> foundations = new List<BuildingBox>();
                public readonly List<RampSurface> ramps = new List<RampSurface>();
                public readonly HashSet<string> identifiers = new HashSet<string>();
            }

            private static CaptureState state;
            public static bool IsRunning => state != null;

            public static void Start()
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    throw new InvalidOperationException("MAP006_QA_EDIT_MODE_REQUIRED");
                if (state != null) throw new InvalidOperationException("MAP006_QA_CAPTURE_ALREADY_RUNNING");
                string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../../work/qa-map006"));
                if (File.Exists(Path.Combine(output, "unity-terrain-manifest.json")))
                    throw new InvalidOperationException("MAP006_QA_SNAPSHOT_EXISTS_ARCHIVE_BEFORE_RETEST");
                Directory.CreateDirectory(Path.Combine(output, "vertices"));
                string[] paths = Directory.GetFiles(Generated + "/Scenes", "Chunk_*.unity");
                Array.Sort(paths, StringComparer.Ordinal);
                state = new CaptureState { output = output, paths = paths, originalSetup = EditorSceneManager.GetSceneManagerSetup() };
                state.report.utc = DateTime.UtcNow.ToString("O");
                state.report.unityVersion = Application.unityVersion;
                if (paths.Length != 1681) state.report.failures.Add("MAP006_QA_SCENE_TOTAL " + paths.Length);
                EditorApplication.update += Tick;
                Debug.Log("MAP006_QA_SNAPSHOT_STARTED scenes=" + paths.Length);
            }

            private static void Tick()
            {
                CaptureState capture = state;
                if (capture == null) return;
                try
                {
                    if (EditorApplication.isPlayingOrWillChangePlaymode)
                        throw new InvalidOperationException("MAP006_QA_PLAYMODE_DURING_CAPTURE");
                    if (capture.next < capture.paths.Length)
                    {
                        ReadScene(capture, capture.paths[capture.next++].Replace('\\', '/'));
                        // После возврата ReadScene ссылки на preview-объекты уже не удерживаются.
                        if (capture.next % 32 == 0) EditorUtility.UnloadUnusedAssetsImmediate();
                        if (capture.next % 100 == 0) Debug.Log("MAP006_QA_SNAPSHOT_PROGRESS " + capture.next + "/" + capture.paths.Length);
                        return;
                    }
                    Finish(capture);
                }
                catch (Exception exception)
                {
                    capture.report.failures.Add("MAP006_QA_SNAPSHOT_EXCEPTION " + exception.GetType().Name + " " + exception.Message);
                    Finish(capture, false);
                }
            }

            private static void ReadScene(CaptureState capture, string path)
            {
                string id = Path.GetFileNameWithoutExtension(path).Substring("Chunk_".Length);
                Match match = Regex.Match(id, "^x([0-9]+)_z([0-9]+)$");
                if (!match.Success || !int.TryParse(match.Groups[1].Value, out int tx) ||
                    !int.TryParse(match.Groups[2].Value, out int tz) || tx > 40 || tz > 40)
                { capture.report.failures.Add("MAP006_QA_SCENE_ID " + path); return; }
                if (!capture.identifiers.Add(id)) capture.report.failures.Add("MAP006_QA_DUPLICATE_TILE " + id);
                var scene = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    capture.report.sceneCount++;
                    var terrain = new List<MeshFilter>();
                    foreach (GameObject root in scene.GetRootGameObjects())
                    {
                        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                        {
                            if (filter.sharedMesh != null && filter.sharedMesh.name.StartsWith("Terrain_", StringComparison.Ordinal)) terrain.Add(filter);
                            if (filter.name.EndsWith(" / входной пандус", StringComparison.Ordinal)) capture.ramps.Add(ReadRamp(filter, path));
                        }
                        foreach (var box in root.GetComponentsInChildren<BoxCollider>(true))
                        {
                            if (box.name.EndsWith(" / пол", StringComparison.Ordinal)) capture.floors.Add(ReadBox(box, path));
                            if (box.name.EndsWith(" / основание", StringComparison.Ordinal) || box.name.EndsWith(" / фундамент", StringComparison.Ordinal))
                                capture.foundations.Add(ReadBox(box, path));
                        }
                    }
                    if (terrain.Count != 1) { capture.report.failures.Add("MAP006_QA_TERRAIN_COUNT " + path + " " + terrain.Count); return; }
                    ReadMesh(capture, terrain[0], path, id, tx, tz);
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }

            private static void ReadMesh(CaptureState capture, MeshFilter filter, string path, string id, int tx, int tz)
            {
                Mesh mesh = filter.sharedMesh;
                int columns = tx == 40 ? 48 : 51, rows = tz == 40 ? 48 : 51;
                var collider = filter.GetComponent<MeshCollider>();
                int[] triangles = mesh.triangles;
                var tile = new TileSnapshot {
                    id = id, scenePath = path, meshAssetPath = AssetDatabase.GetAssetPath(mesh),
                    vertexFile = "vertices/" + id + ".xyz.f32", vertexCount = mesh.vertexCount,
                    heightColumns = columns, heightRows = rows, triangleIndexCount = triangles.Length,
                    position = filter.transform.position, scale = filter.transform.lossyScale,
                    colliderMeshAssetPath = collider == null ? null : AssetDatabase.GetAssetPath(collider.sharedMesh),
                    colliderMatches = collider != null && collider.sharedMesh == mesh,
                    colliderEnabled = collider != null && collider.enabled && filter.gameObject.activeInHierarchy,
                    colliderConvex = collider != null && collider.convex, colliderTrigger = collider != null && collider.isTrigger
                };
                capture.report.tiles.Add(tile);
                if (mesh.name != "Terrain_" + id || tile.meshAssetPath != Generated + "/Meshes/Terrain_" + id + ".asset")
                    capture.report.failures.Add("MAP006_QA_MESH_ID_PATH " + id);
                if (mesh.vertexCount != columns * rows || triangles.Length != (columns - 1) * (rows - 1) * 6)
                    capture.report.failures.Add("MAP006_QA_MESH_SIZE " + id);
                if (!tile.colliderMatches || !tile.colliderEnabled || tile.colliderConvex || tile.colliderTrigger)
                    capture.report.failures.Add("MAP006_QA_COLLIDER_CONTRACT " + id);
                if (Vector3.Distance(tile.scale, Vector3.one) > Tolerance || Quaternion.Angle(filter.transform.rotation, Quaternion.identity) > Tolerance)
                    capture.report.failures.Add("MAP006_QA_TERRAIN_TRANSFORM " + id);
                Vector3[] vertices = mesh.vertices;
                if (!ValidTopology(vertices, triangles, columns, rows)) capture.report.failures.Add("MAP006_QA_TOPOLOGY " + id);
                if (vertices.Length == 0) return;
                var bounds = new Bounds(filter.transform.TransformPoint(vertices[0]), Vector3.zero);
                using (var writer = new BinaryWriter(File.Create(Path.Combine(capture.output, tile.vertexFile))))
                {
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        Vector3 world = filter.transform.TransformPoint(vertices[i]);
                        vertices[i] = world;
                        if (!Finite(world)) capture.report.failures.Add("MAP006_QA_NONFINITE " + id + " " + i);
                        writer.Write(world.x); writer.Write(world.y); writer.Write(world.z);
                        bounds.Encapsulate(world);
                    }
                }
                capture.report.vertexCount += vertices.Length;
                // Для контакта пяти зданий нужны только участки вокруг S1.
                if (tx >= 26 && tx <= 28 && tz >= 1 && tz <= 3)
                    capture.settlementSurfaces.Add(new Surface { vertices = vertices, triangles = triangles, bounds = bounds });
            }

            private static bool ValidTopology(Vector3[] vertices, int[] triangles, int columns, int rows)
            {
                if (triangles.Length != (columns - 1) * (rows - 1) * 6) return false;
                var cells = new byte[(columns - 1) * (rows - 1)];
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int ia = triangles[i], ib = triangles[i + 1], ic = triangles[i + 2];
                    if (ia < 0 || ib < 0 || ic < 0 || ia >= vertices.Length || ib >= vertices.Length || ic >= vertices.Length) return false;
                    Vector3 a = vertices[ia], b = vertices[ib], c = vertices[ic];
                    if (!Finite(a) || !Finite(b) || !Finite(c) || Vector3.Cross(b - a, c - a).y <= 0) return false;
                    float minX = Mathf.Min(a.x, b.x, c.x), minZ = Mathf.Min(a.z, b.z, c.z);
                    float maxX = Mathf.Max(a.x, b.x, c.x), maxZ = Mathf.Max(a.z, b.z, c.z);
                    int x = Mathf.RoundToInt(minX / 10), z = Mathf.RoundToInt(minZ / 10);
                    if (x < 0 || z < 0 || x >= columns - 1 || z >= rows - 1 ||
                        Mathf.Abs(minX - x * 10) > Tolerance || Mathf.Abs(minZ - z * 10) > Tolerance ||
                        Mathf.Abs(maxX - minX - 10) > Tolerance || Mathf.Abs(maxZ - minZ - 10) > Tolerance) return false;
                    int mask = CornerMask(a, minX, minZ) | CornerMask(b, minX, minZ) | CornerMask(c, minX, minZ);
                    byte half = mask == 7 ? (byte)1 : mask == 14 ? (byte)2 : (byte)0;
                    int cell = z * (columns - 1) + x;
                    if (half == 0 || (cells[cell] & half) != 0) return false;
                    cells[cell] |= half;
                }
                foreach (byte cell in cells) if (cell != 3) return false;
                return true;
            }

            private static int CornerMask(Vector3 vertex, float x, float z)
            {
                int dx = Mathf.RoundToInt((vertex.x - x) / 10), dz = Mathf.RoundToInt((vertex.z - z) / 10);
                if (dx < 0 || dx > 1 || dz < 0 || dz > 1 ||
                    Mathf.Abs(vertex.x - x - dx * 10) > Tolerance || Mathf.Abs(vertex.z - z - dz * 10) > Tolerance) return 0;
                return 1 << (dz * 2 + dx);
            }

            private static void Finish(CaptureState capture, bool complete = true)
            {
                EditorApplication.update -= Tick;
                state = null;
                if (!SameSetup(capture.originalSetup, EditorSceneManager.GetSceneManagerSetup()))
                    capture.report.failures.Add("MAP006_QA_EDITOR_SETUP_CHANGED");
                if (complete)
                {
                    long indices = 0;
                    foreach (TileSnapshot tile in capture.report.tiles) indices += tile.triangleIndexCount;
                    if (capture.identifiers.Count != 1681 || capture.report.sceneCount != 1681 || capture.report.tiles.Count != 1681 ||
                        capture.report.vertexCount != 4359744 || indices != 25141254)
                        capture.report.failures.Add("MAP006_QA_TILE_VERTEX_TRIANGLE_TOTAL");
                    CheckFoundations(capture.report, capture.floors, capture.foundations, capture.settlementSurfaces);
                    CheckRamps(capture.report, capture.floors, capture.ramps, capture.settlementSurfaces);
                }
                capture.report.status = capture.report.failures.Count == 0 ? "passed" : "failed";
                File.WriteAllText(Path.Combine(capture.output, "unity-terrain-manifest.json"), JsonUtility.ToJson(capture.report, true));
                File.WriteAllText(Path.Combine(capture.output, "snapshot-complete.txt"), "MAP006_QA_SNAPSHOT " + capture.report.status);
                EditorUtility.UnloadUnusedAssetsImmediate();
                Debug.Log("MAP006_QA_SNAPSHOT " + capture.report.status + " scenes=" + capture.report.sceneCount + " vertices=" + capture.report.vertexCount);
            }
        }
    }
}
#endif
