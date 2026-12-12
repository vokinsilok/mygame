using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DevGame.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DevGame.Zone.EditorTools
{
    // Генератор владеет только собственным каталогом Generated; авторские сцены не изменяет.
    public static class BlockoutBuilder
    {
        private const string DataRoot = "Assets/Extensions/Zone/Blockout/Data";
        private const string Generated = "Assets/Extensions/Zone/Blockout/Generated";
        private const string Marker = Generated + "/MAP004-owner.txt";
        private static ChunkCatalog catalog;
        private static readonly Dictionary<string, float[]> heights = new Dictionary<string, float[]>();
        private static readonly Dictionary<Vector2Int, ChunkTile> tilesByCoordinate = new Dictionary<Vector2Int, ChunkTile>();
        private static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        private static Vector2Int firstTile, lastTile;
        private static Vector2 sourceMinimum, sourceMaximum;
        private static float sampleStep;

        [MenuItem("DevGame/Blockout/Generate catalog terrain")]
        public static void Generate()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("MAP_BUILD_REQUIRES_EDIT_MODE");
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(DataRoot + "/blockout-world.json");
            if (json == null) throw new FileNotFoundException("MAP_BUILD_DATA_MISSING");
            catalog = JsonUtility.FromJson<ChunkCatalog>(json.text);
            // Проверяем все входные данные до замены предыдущего Generated.
            LoadTerrainData();
            // Unity запрещает additive-сцены рядом с несохранённой Untitled; сохраняем отдельную копию.
            const string workspace = "Assets/Extensions/Zone/Blockout/Workspaces";
            Directory.CreateDirectory(workspace);
            AssetDatabase.Refresh();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var existing = SceneManager.GetSceneAt(i);
                if (string.IsNullOrEmpty(existing.path))
                    EditorSceneManager.SaveScene(existing, AssetDatabase.GenerateUniqueAssetPath(workspace + "/BeforeGeneration.unity"));
            }
            // Сохранённая служебная сцена остаётся открытой при замене предыдущей генерации.
            var host = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            EditorSceneManager.SaveScene(host, AssetDatabase.GenerateUniqueAssetPath(workspace + "/GenerationHost.unity"));
            SceneManager.SetActiveScene(host);
            if (Directory.Exists(Generated))
            {
                if (!File.Exists(Marker) || File.ReadAllText(Marker) != "MAP-004 generated assets only\n")
                    throw new InvalidOperationException("MAP_BUILD_FOREIGN_FOLDER");
                // Закрываем только наши сгенерированные сцены перед повторной генерацией.
                for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
                {
                    var scene = SceneManager.GetSceneAt(i);
                    if (scene.path.StartsWith(Generated + "/", StringComparison.Ordinal))
                        EditorSceneManager.CloseScene(scene, true);
                }
                AssetDatabase.DeleteAsset(Generated);
            }
            Directory.CreateDirectory(Generated + "/Meshes");
            Directory.CreateDirectory(Generated + "/Materials");
            Directory.CreateDirectory(Generated + "/Scenes");
            File.WriteAllText(Marker, "MAP-004 generated assets only\n");
            AssetDatabase.Refresh();
            materials.Clear();
            CreateMaterial("Terrain", new Color(.40f, .46f, .36f));
            CreateMaterial("Road", new Color(.39f, .36f, .30f));
            CreateMaterial("Trail", new Color(.52f, .49f, .39f));
            CreateMaterial("Walls", new Color(.62f, .63f, .60f));
            CreateMaterial("Roof", new Color(.28f, .31f, .31f));
            CreateMaterial("Wood", new Color(.41f, .33f, .25f));
            CreateMaterial("Hazard", new Color(.77f, .38f, .20f));
            CreateMaterial("Boundary", new Color(.54f, .23f, .20f));
            var scenes = new List<EditorBuildSettingsScene>();
            scenes.Add(new EditorBuildSettingsScene(Generated + "/Scenes/BlockoutBootstrap.unity", true));
            foreach (var tile in catalog.tiles)
            {
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                var tileRoot = new GameObject(tile.SceneName);
                tileRoot.transform.position = catalog.ToLocal(new Vector3(tile.sourceX, 0, tile.sourceZ));
                CreateTerrain(tileRoot.transform, tile);
                foreach (var zone in catalog.zones)
                {
                    if (!OwnsPoint(tile, zone.center)) continue;
                    CreateZone(zone);
                }
                CreateBoundary(tile);
                string path = Generated + "/Scenes/" + tile.SceneName + ".unity";
                EditorSceneManager.SaveScene(scene, path);
                scenes.Add(new EditorBuildSettingsScene(path, true));
                EditorSceneManager.CloseScene(scene, true);
            }
            Scene bootstrap = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(bootstrap);
            var lightObject = new GameObject("Дневной свет — blockout");
            var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional;
            light.intensity = 1.2f; light.shadows = LightShadows.Soft;
            lightObject.transform.rotation = Quaternion.Euler(43, -35, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.53f, .58f, .63f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .00018f; RenderSettings.fogColor = new Color(.70f, .75f, .76f);
            var player = new GameObject("Диагностический пешеход — не production player");
            player.transform.position = catalog.ToLocal(catalog.spawn);
            var controller = player.AddComponent<CharacterController>();
            controller.height = 1.8f; controller.radius = .32f;
            controller.center = new Vector3(0, .9f, 0); controller.stepOffset = .35f;
            controller.slopeLimit = 45; controller.skinWidth = .04f;
            var cameraObject = new GameObject("Камера пешехода");
            cameraObject.tag = "MainCamera"; cameraObject.transform.SetParent(player.transform, false);
            cameraObject.transform.localPosition = new Vector3(0, 1.65f, 0);
            var camera = cameraObject.AddComponent<Camera>(); camera.farClipPlane = 2200;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.7f, .75f, .78f);
            cameraObject.AddComponent<AudioListener>();
            var streamer = new GameObject("Загрузка соседних участков").AddComponent<ChunkSceneStreamer>();
            streamer.Configure(json, player.transform);
            var walker = player.AddComponent<DiagnosticWalker>();
            walker.viewCamera = camera; walker.terrainStreamer = streamer;
            QualitySettings.shadowDistance = 250;
            PlayerSettings.productName = "DevGame Blockout";
            PlayerSettings.companyName = "DevGame";
            PlayerSettings.runInBackground = true;
            PlayerSettings.defaultScreenWidth = 1600; PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            EditorSettings.serializationMode = SerializationMode.ForceText;
            EditorBuildSettings.scenes = scenes.ToArray();
            EditorSceneManager.SaveScene(bootstrap, Generated + "/Scenes/BlockoutBootstrap.unity");
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            EditorSceneManager.OpenScene(Generated + "/Scenes/BlockoutBootstrap.unity", OpenSceneMode.Single);
            Debug.Log("MAP_BUILD_COMPLETED tiles=" + catalog.tiles.Length + " routes=" + catalog.routes.Length);
        }

        private static int Columns(ChunkTile tile) => tile.heightColumns == 0 ? catalog.heightResolution : tile.heightColumns;
        private static int Rows(ChunkTile tile) => tile.heightRows == 0 ? catalog.heightResolution : tile.heightRows;
        private static float Width(ChunkTile tile) => (Columns(tile) - 1) * sampleStep;
        private static float Depth(ChunkTile tile) => (Rows(tile) - 1) * sampleStep;

        private static Vector2Int TileCoordinate(float sourceX, float sourceZ) => new Vector2Int(
            Mathf.FloorToInt(sourceX / catalog.chunkSize), Mathf.FloorToInt(sourceZ / catalog.chunkSize));

        private static bool OwnsPoint(ChunkTile tile, Vector3 point) =>
            TileCoordinate(point.x, point.z) == TileCoordinate(tile.sourceX, tile.sourceZ);

        private static void LoadTerrainData()
        {
            if (catalog == null || catalog.tiles == null || catalog.tiles.Length == 0 ||
                catalog.heightResolution < 2 || !float.IsFinite(catalog.chunkSize) || catalog.chunkSize <= 0 ||
                !float.IsFinite(catalog.originX) || !float.IsFinite(catalog.originZ) ||
                catalog.routes == null || catalog.zones == null || catalog.boundary == null)
                throw new InvalidDataException("MAP_BUILD_DATA_CONTRACT");
            sampleStep = catalog.chunkSize / (catalog.heightResolution - 1);
            heights.Clear(); tilesByCoordinate.Clear();
            firstTile = new Vector2Int(int.MaxValue, int.MaxValue);
            lastTile = new Vector2Int(int.MinValue, int.MinValue);
            foreach (ChunkTile tile in catalog.tiles)
            {
                if (tile == null || string.IsNullOrEmpty(tile.id) || string.IsNullOrEmpty(tile.heightsFile) ||
                    Columns(tile) < 2 || Columns(tile) > catalog.heightResolution ||
                    Rows(tile) < 2 || Rows(tile) > catalog.heightResolution)
                    throw new InvalidDataException("MAP_BUILD_TILE_DIMENSIONS");
                Vector2Int coordinate = TileCoordinate(tile.sourceX, tile.sourceZ);
                if (tile.sourceX != coordinate.x * catalog.chunkSize || tile.sourceZ != coordinate.y * catalog.chunkSize ||
                    tile.id != "x" + coordinate.x + "_z" + coordinate.y || tilesByCoordinate.ContainsKey(coordinate))
                    throw new InvalidDataException("MAP_BUILD_TILE_COORDINATE " + tile.id);
                tilesByCoordinate.Add(coordinate, tile);
                firstTile = Vector2Int.Min(firstTile, coordinate);
                lastTile = Vector2Int.Max(lastTile, coordinate);
                var bytes = File.ReadAllBytes(DataRoot + "/" + tile.heightsFile);
                long count = (long)Columns(tile) * Rows(tile);
                if (bytes.LongLength != count * sizeof(float))
                    throw new InvalidDataException("MAP_BUILD_TILE_LENGTH " + tile.id);
                var values = new float[bytes.Length / sizeof(float)];
                Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
                foreach (float height in values)
                    if (!float.IsFinite(height)) throw new InvalidDataException("MAP_BUILD_TILE_NONFINITE " + tile.id);
                heights.Add(tile.id, values);
            }
            long expectedTiles = ((long)lastTile.x - firstTile.x + 1) * ((long)lastTile.y - firstTile.y + 1);
            if (tilesByCoordinate.Count != expectedTiles)
                throw new InvalidDataException("MAP_BUILD_TILE_COVERAGE");
            ChunkTile corner = tilesByCoordinate[lastTile];
            foreach (KeyValuePair<Vector2Int, ChunkTile> entry in tilesByCoordinate)
            {
                int columns = entry.Key.x == lastTile.x ? Columns(corner) : catalog.heightResolution;
                int rows = entry.Key.y == lastTile.y ? Rows(corner) : catalog.heightResolution;
                if (Columns(entry.Value) != columns || Rows(entry.Value) != rows)
                    throw new InvalidDataException("MAP_BUILD_TILE_COVERAGE " + entry.Value.id);
            }
            sourceMinimum = new Vector2(firstTile.x * catalog.chunkSize, firstTile.y * catalog.chunkSize);
            sourceMaximum = new Vector2(corner.sourceX + Width(corner), corner.sourceZ + Depth(corner));
        }

        private static void CreateMaterial(string name, Color color)
        {
            Shader shader = Shader.Find("Standard");
            if (shader == null) throw new InvalidOperationException("MAP_BUILD_SHADER_MISSING");
            var material = new Material(shader) { name = name, color = color };
            material.SetFloat("_Glossiness", .05f);
            AssetDatabase.CreateAsset(material, Generated + "/Materials/" + name + ".mat");
            materials[name] = material;
        }

        private static void CreateTerrain(Transform parent, ChunkTile tile)
        {
            int columns = Columns(tile), rows = Rows(tile);
            var vertices = new Vector3[columns * rows];
            var uv = new Vector2[vertices.Length];
            for (int z = 0; z < rows; z++) for (int x = 0; x < columns; x++)
            {
                int i = z * columns + x;
                vertices[i] = new Vector3(x * sampleStep, heights[tile.id][i], z * sampleStep);
                uv[i] = new Vector2(x / (float)(columns - 1), z / (float)(rows - 1));
            }
            var indices = new int[(columns - 1) * (rows - 1) * 6];
            int index = 0;
            for (int z = 0; z < rows - 1; z++) for (int x = 0; x < columns - 1; x++)
            {
                int i = z * columns + x;
                indices[index++] = i; indices[index++] = i + columns; indices[index++] = i + 1;
                indices[index++] = i + 1; indices[index++] = i + columns; indices[index++] = i + columns + 1;
            }
            Mesh mesh = SaveMesh("Terrain_" + tile.id, vertices, indices, uv);
            var obj = new GameObject(string.Format(CultureInfo.InvariantCulture, "Рельеф {0} × {1} м", Width(tile), Depth(tile)));
            obj.transform.SetParent(parent, false);
            var normals = new Vector3[vertices.Length];
            for (int z = 0; z < rows; z++) for (int x = 0; x < columns; x++)
            {
                float sx = tile.sourceX + x * sampleStep, sz = tile.sourceZ + z * sampleStep;
                float dx = Height(sx + 1,sz) - Height(sx - 1,sz);
                float dz = Height(sx,sz + 1) - Height(sx,sz - 1);
                normals[z * columns + x] = new Vector3(-dx,2,-dz).normalized;
            }
            mesh.normals = normals; EditorUtility.SetDirty(mesh);
            AttachMesh(obj, mesh, RoadSurfaceMaterial(tile));
        }

        private static Mesh SaveMesh(string name, Vector3[] vertices, int[] indices, Vector2[] uv = null)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32, vertices = vertices, triangles = indices };
            if (uv != null) mesh.uv = uv;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, Generated + "/Meshes/" + name + ".asset");
            return mesh;
        }

        private static void AttachMesh(GameObject obj, Mesh mesh, Material material)
        {
            obj.isStatic = true;
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterial = material;
            obj.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        private static float Height(float sourceX, float sourceZ)
        {
            sourceX = Mathf.Clamp(sourceX, sourceMinimum.x, sourceMaximum.x);
            sourceZ = Mathf.Clamp(sourceZ, sourceMinimum.y, sourceMaximum.y);
            Vector2Int coordinate = TileCoordinate(sourceX, sourceZ);
            coordinate.x = Mathf.Clamp(coordinate.x, firstTile.x, lastTile.x);
            coordinate.y = Mathf.Clamp(coordinate.y, firstTile.y, lastTile.y);
            ChunkTile tile = tilesByCoordinate[coordinate];
            int columns = Columns(tile), rows = Rows(tile);
            float gx = Mathf.Clamp((sourceX - tile.sourceX) / sampleStep, 0, columns - 1);
            float gz = Mathf.Clamp((sourceZ - tile.sourceZ) / sampleStep, 0, rows - 1);
            int ix = Mathf.Min((int)gx, columns - 2), iz = Mathf.Min((int)gz, rows - 2);
            float[] data = heights[tile.id];
            int i = iz * columns + ix;
            float tx = gx - ix, tz = gz - iz;
            // Высота совпадает с плоскостью треугольника MeshCollider, а не с bilinear-поверхностью.
            if (tx + tz <= 1)
                return data[i] + tx * (data[i + 1] - data[i]) + tz * (data[i + columns] - data[i]);
            return data[i + columns + 1] + (1 - tx) * (data[i + columns] - data[i + columns + 1]) +
                (1 - tz) * (data[i + 1] - data[i + columns + 1]);
        }

        private static List<Vector3> GroundSamples(float minX, float maxX, float minZ, float maxZ)
        {
            var xs = new List<float> { minX, maxX };
            var zs = new List<float> { minZ, maxZ };
            for (int i = Mathf.CeilToInt(minX / sampleStep); i * sampleStep < maxX; i++) xs.Add(i * sampleStep);
            for (int i = Mathf.CeilToInt(minZ / sampleStep); i * sampleStep < maxZ; i++) zs.Add(i * sampleStep);
            var samples = new List<Vector3>();
            foreach (float x in xs) foreach (float z in zs) samples.Add(new Vector3(x, Height(x, z), z));
            // Экстремумы кусочно-плоского terrain находятся в вершинах пересечения footprint и сетки.
            // Диагонали всех ячеек лежат на прямых X + Z = k * sampleStep; учитываем пересечения с границей.
            for (int i = Mathf.CeilToInt((minX + minZ) / sampleStep); i * sampleStep <= maxX + maxZ; i++)
            {
                float sum = i * sampleStep;
                Add(minX, sum - minX); Add(maxX, sum - maxX);
                Add(sum - minZ, minZ); Add(sum - maxZ, maxZ);
            }
            return samples;

            void Add(float x, float z)
            {
                if (x >= minX && x <= maxX && z >= minZ && z <= maxZ)
                    samples.Add(new Vector3(x, Height(x, z), z));
            }
        }

        private static void GroundRange(List<Vector3> samples, out Vector3 minimum, out Vector3 maximum)
        {
            minimum = maximum = samples[0];
            foreach (Vector3 point in samples)
            {
                if (point.y < minimum.y) minimum = point;
                if (point.y > maximum.y) maximum = point;
            }
        }

        private static Material RoadSurfaceMaterial(ChunkTile tile)
        {
            // Разметка лежит на самом terrain: отдельные почти совпадающие поверхности не мерцают.
            const int size = 256;
            Color32[] pixels = null;
            Color32 ground = new Color(.40f,.46f,.36f);
            float pixelStepX = Width(tile) / (size - 1), pixelStepZ = Depth(tile) / (size - 1);
            foreach (var route in catalog.routes)
            {
                Color32 color = route.id == "R3" ? new Color(.52f,.49f,.39f) : new Color(.39f,.36f,.30f);
                float halfWidth = route.width / 2;
                for (int i = 0; i < route.points.Length - 1; i++)
                {
                    Vector3 a = route.points[i], b = route.points[i + 1];
                    int minX = Mathf.Max(0,Mathf.FloorToInt((Mathf.Min(a.x,b.x)-halfWidth-tile.sourceX)/pixelStepX));
                    int maxX = Mathf.Min(size-1,Mathf.CeilToInt((Mathf.Max(a.x,b.x)+halfWidth-tile.sourceX)/pixelStepX));
                    int minZ = Mathf.Max(0,Mathf.FloorToInt((Mathf.Min(a.z,b.z)-halfWidth-tile.sourceZ)/pixelStepZ));
                    int maxZ = Mathf.Min(size-1,Mathf.CeilToInt((Mathf.Max(a.z,b.z)+halfWidth-tile.sourceZ)/pixelStepZ));
                    float dx=b.x-a.x,dz=b.z-a.z,denominator=dx*dx+dz*dz;
                    for (int z=minZ;z<=maxZ;z++) for (int x=minX;x<=maxX;x++)
                    {
                        float sx=tile.sourceX+x*pixelStepX,sz=tile.sourceZ+z*pixelStepZ;
                        float t=denominator>0 ? Mathf.Clamp01(((sx-a.x)*dx+(sz-a.z)*dz)/denominator) : 0;
                        float ex=sx-a.x-t*dx,ez=sz-a.z-t*dz;
                        if (ex*ex+ez*ez>halfWidth*halfWidth) continue;
                        if (pixels == null)
                        {
                            pixels = new Color32[size * size];
                            for (int p = 0; p < pixels.Length; p++) pixels[p] = ground;
                        }
                        pixels[z*size+x]=color;
                    }
                }
            }
            // Участок без разметки разделяет один материал и не создаёт дубликат пустой текстуры.
            if (pixels == null) return materials["Terrain"];
            var texture = new Texture2D(size,size,TextureFormat.RGBA32,true) { name="Surface_"+tile.id,wrapMode=TextureWrapMode.Clamp,anisoLevel=4 };
            texture.SetPixels32(pixels); texture.Apply(true,true);
            AssetDatabase.CreateAsset(texture,Generated+"/Materials/Surface_"+tile.id+".asset");
            var material = new Material(materials["Terrain"]) { name="Terrain_"+tile.id,color=Color.white,mainTexture=texture };
            AssetDatabase.CreateAsset(material,Generated+"/Materials/Terrain_"+tile.id+".mat");
            return material;
        }

        private static GameObject Cube(string name, Vector3 source, Vector3 scale, string material)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube); obj.name = name;
            obj.transform.position = catalog.ToLocal(source); obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().sharedMaterial = materials[material]; obj.isStatic = true;
            return obj;
        }

        private static void CreateZone(ChunkZone zone)
        {
            Vector3 center = zone.center;
            if (zone.id == "S1")
            {
                // Простые объёмы задают проходы и масштаб, а не финальную архитектуру поселения.
                Building("Оператор / торговец", center.x - 32, center.z + 28, 18, 12, 4);
                Building("Жилой объём A", center.x + 38, center.z + 28, 14, 10, 3.5f);
                Building("Жилой объём B", center.x + 40, center.z - 32, 14, 10, 3.5f);
                Building("Склад", center.x - 42, center.z - 36, 14, 12, 3.7f);
                Cube("Личный контейнер — макет", new Vector3(center.x - 20, Height(center.x - 20, center.z + 19) + .5f, center.z + 19), new Vector3(1.6f, 1, .7f), "Wood");
                Cube("Стол встречи", new Vector3(center.x, Height(center.x, center.z + 18) + .45f, center.z + 18), new Vector3(2, .9f, 1), "Wood");
            }
            else if (zone.id == "G1")
            {
                Building("Гараж — навес", center.x, center.z + 12, 18, 12, 5, true);
                Cube("Габарит автомобиля — не транспорт", new Vector3(center.x, Height(center.x, center.z) + .8f, center.z), new Vector3(1.9f, 1.6f, 4.4f), "Roof");
            }
            else
            {
                Color color = zone.id == "H1" ? new Color(.78f, .3f, .2f) : zone.id == "H2" ? new Color(.8f, .65f, .18f) : zone.id == "H3" ? new Color(.2f, .6f, .73f) : new Color(.58f, .35f, .75f);
                string materialName = "Zone_" + zone.id;
                CreateMaterial(materialName, color);
                var ring = new GameObject(zone.id + " — область без gameplay воздействия");
                var line = ring.AddComponent<LineRenderer>(); line.sharedMaterial = materials[materialName];
                line.widthMultiplier = .35f; line.positionCount = 97; line.useWorldSpace = true;
                for (int i = 0; i <= 96; i++)
                {
                    float angle = i * Mathf.PI * 2 / 96;
                    float x = center.x + Mathf.Cos(angle) * zone.radiusX, z = center.z + Mathf.Sin(angle) * zone.radiusZ;
                    line.SetPosition(i, catalog.ToLocal(new Vector3(x, Height(x, z) + .35f, z)));
                }
                var marker = Cube(zone.id + " — визуальный сигнальный столб", new Vector3(center.x, Height(center.x, center.z) + 1.5f, center.z), new Vector3(.35f, 3, .35f), materialName);
                // Визуальный ориентир не должен физически перекрывать цель диагностического маршрута.
                UnityEngine.Object.DestroyImmediate(marker.GetComponent<Collider>());
            }
            Sign(zone.id + (zone.id.StartsWith("H") ? " / МАРКЕР, БЕЗ УРОНА" : " / BLOCKOUT"), center.x, center.z + 5);
        }

        private static void Building(string name, float x, float z, float width, float depth, float height, bool open = false)
        {
            var samples = GroundSamples(x - width / 2, x + width / 2, z - depth / 2, z + depth / 2);
            GroundRange(samples, out Vector3 minimum, out Vector3 maximum);
            float floorY = maximum.y + .20f;
            float foundationBottom = minimum.y - .25f, foundationTop = floorY - .20f;
            // Подгоняем черновое основание к исходному склону: массив высот terrain остаётся неизменным.
            Cube(name + " / фундамент", new Vector3(x, (foundationBottom + foundationTop) / 2, z),
                new Vector3(width, foundationTop - foundationBottom, depth), "Walls");
            Cube(name + " / пол", new Vector3(x, floorY - .10f, z), new Vector3(width, .20f, depth), "Walls");
            Cube(name + " / крыша", new Vector3(x, floorY + height + .15f, z), new Vector3(width + .4f, .3f, depth + .4f), "Roof");
            foreach (float side in new[] { -1f, 1f })
            {
                Cube(name + " / боковая стена", new Vector3(x + side * (width / 2 - .2f), floorY + height / 2, z), new Vector3(.4f, height, depth), "Walls");
                if (open) continue;
                Cube(name + " / фасад с проёмом", new Vector3(x + side * (width / 4 + .65f), floorY + height / 2, z - depth / 2), new Vector3(width / 2 - 1.3f, height, .4f), "Walls");
            }
            if (!open) Cube(name + " / задняя стена", new Vector3(x, floorY + height / 2, z + depth / 2), new Vector3(width, height, .4f), "Walls");
            CreateEntranceRamp(name, x, z - depth / 2, floorY, out float rampLength, out float rampSlope, out float rampClearance);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "MAP_BUILD_FOUNDATION name=\"{0}\" sourceX={1:F3} sourceZ={2:F3} width={3:F3} depth={4:F3} " +
                "groundMin={5:F6} groundMax={6:F6} minOffsetX={7:F3} minOffsetZ={8:F3} maxOffsetX={9:F3} maxOffsetZ={10:F3} " +
                "floorY={11:F6} rampLength={12:F3} rampSlope={13:F6} rampClearance={14:F6}",
                name, x, z, width, depth, minimum.y, maximum.y, minimum.x - x, minimum.z - z,
                maximum.x - x, maximum.z - z, floorY, rampLength, rampSlope, rampClearance));
            Sign(name, x, z - depth / 2 - .5f);
        }

        private static void CreateEntranceRamp(string name, float x, float frontZ, float floorY,
            out float length, out float slope, out float clearance)
        {
            const float halfWidth = 1.2f;
            float nearZ = frontZ + .20f;
            for (length = 2; length <= 40; length += 2)
            {
                float farZ = nearZ - length;
                var samples = GroundSamples(x - halfWidth, x + halfWidth, farZ, nearZ);
                GroundRange(samples, out Vector3 minimum, out _);
                float entranceMax = float.MinValue;
                foreach (Vector3 point in samples)
                    if (point.z == farZ) entranceMax = Mathf.Max(entranceMax, point.y);
                float farY = entranceMax + .10f;
                slope = (floorY - farY) / length;
                if (slope < 0 || slope > .5f) continue;
                clearance = float.MaxValue;
                foreach (Vector3 point in samples)
                    clearance = Mathf.Min(clearance, farY + (point.z - farZ) * slope - point.y);
                // Разность плоскостей тоже линейна на треугольнике; этих точек достаточно для всего footprint.
                if (clearance < 0) continue;
                float bottom = minimum.y - .25f;
                var vertices = new[] {
                    new Vector3(-halfWidth,bottom,-length), new Vector3(halfWidth,bottom,-length),
                    new Vector3(-halfWidth,bottom,0), new Vector3(halfWidth,bottom,0),
                    new Vector3(-halfWidth,farY,-length), new Vector3(halfWidth,farY,-length),
                    new Vector3(-halfWidth,floorY,0), new Vector3(halfWidth,floorY,0) };
                var indices = new[] { 0,1,2, 1,3,2, 4,6,5, 5,6,7, 0,4,1, 1,4,5,
                    2,3,6, 3,7,6, 0,2,4, 2,6,4, 1,5,3, 3,5,7 };
                string meshName = string.Format(CultureInfo.InvariantCulture, "Ramp_{0}_{1}", x, frontZ);
                var obj = new GameObject(name + " / входной пандус");
                obj.transform.position = catalog.ToLocal(new Vector3(x, 0, nearZ));
                AttachMesh(obj, SaveMesh(meshName, vertices, indices), materials["Walls"]);
                return;
            }
            throw new InvalidDataException("MAP_BUILD_RAMP_FIT_FAILED " + name);
        }

        private static void Sign(string text, float x, float z)
        {
            var obj = new GameObject("Подпись " + text);
            obj.transform.position = catalog.ToLocal(new Vector3(x, Height(x,z) + 3, z));
            obj.transform.rotation = Quaternion.Euler(0, 180, 0);
            var mesh = obj.AddComponent<TextMesh>(); mesh.text = text; mesh.fontSize = 52;
            mesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            obj.GetComponent<MeshRenderer>().sharedMaterial = mesh.font.material;
            mesh.characterSize = .09f; mesh.anchor = TextAnchor.MiddleCenter; mesh.color = Color.white;
        }

        private static void CreateBoundary(ChunkTile tile)
        {
            for (int i = 0; i < catalog.boundary.Length; i++)
            {
                Vector3 a = catalog.boundary[i], b = catalog.boundary[(i + 1) % catalog.boundary.Length];
                int count = Mathf.CeilToInt(Vector3.Distance(a,b) / 100);
                for (int j = 0; j < count; j++)
                {
                    Vector3 p = Vector3.Lerp(a,b,j/(float)count);
                    if (!OwnsPoint(tile, p)) continue;
                    Cube("Граница участка — диагностический столб", new Vector3(p.x,Height(p.x,p.z)+1,p.z), new Vector3(.2f,2,.2f), "Boundary");
                }
            }
        }

        public static void BuildClient() => Build(false);
        public static void BuildServer() => Build(true);
        private static void Build(bool server)
        {
            string path = server ? "Builds/Server/DevGameServer" : "Builds/Client/DevGameBlockout.app";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var options = new BuildPlayerOptions { scenes = Array.ConvertAll(EditorBuildSettings.scenes, s => s.path),
                locationPathName = path, target = server ? BuildTarget.StandaloneLinux64 : BuildTarget.StandaloneOSX,
                subtarget = (int)(server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player), options = BuildOptions.Development };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("MAP_BUILD_PLAYER_FAILED " + report.summary.result);
        }
    }
}
