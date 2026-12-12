#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DevGame.S1.Content.Editor
{
    /// <summary>Только контент: не открывает, не сохраняет и не заменяет сцену.</summary>
    public static class S1ContentBuilder
    {
        public const string Root = "Assets/DevGame/S1/Content";
        public const string PrefabPath = Root + "/Generated/ZastavaPump.prefab";
        const string Legacy = "Assets/DevGame/VisualSlice/Content/environment/v1";
        static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        [MenuItem("DevGame/S1/Build Zastava Pump content prefab")]
        public static void BuildPrefab()
        {
            var section = CreateSection();
            try
            {
                PrefabUtility.SaveAsPrefabAsset(section, PrefabPath);
                var gun = Model("Carbine", null, Vector3.zero, false);
                try { PrefabUtility.SaveAsPrefabAsset(gun, Root + "/Generated/CarbineVisual.prefab"); }
                finally { UnityEngine.Object.DestroyImmediate(gun); }
                BuildDetectorPrefab();
                RepairPreviousGeneratedMaterials();
                AssetDatabase.SaveAssets();
                Debug.Log("S1_CONTENT_WRITTEN " + PrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(section); }
        }

        [MenuItem("DevGame/S1/Build detector visual prefab only")]
        public static void BuildDetectorPrefab()
        {
            Directory.CreateDirectory(Root + "/Generated/Materials");
            AssetDatabase.Refresh(); Materials.Clear(); PrepareImports();
            var detector = Model("Detector", null, Vector3.zero, false, false);
            detector.name = "DetectorFeedback";
            try
            {
                detector.AddComponent<DetectorFeedback>().PingClip = LoadAudio("DetectorPing");
                PrefabUtility.SaveAsPrefabAsset(detector, Root + "/Generated/DetectorFeedback.prefab");
                AssetDatabase.SaveAssets();
            }
            finally { UnityEngine.Object.DestroyImmediate(detector); }
        }

        public static GameObject CreateSection()
        {
            Directory.CreateDirectory(Root + "/Generated/Materials");
            AssetDatabase.Refresh();
            Materials.Clear();
            PrepareImports();
            var root = new GameObject("Застава — старая насосная [S1 content v1]");
            try
            {
                Model("Ground", root.transform, Vector3.zero, true, false);
                Model("TraderShelter", root.transform, new Vector3(0, 0, 6), true).transform.localRotation = Quaternion.Euler(0, 180, 0);
                Model("PumpHouse", root.transform, new Vector3(0, 0, -47), true);
                Model("PressureTank", root.transform, new Vector3(8, 0, -46), true);
                AddAudio(root.transform, "Wind", new Vector3(0, 2, -20), false, .4f);
                AddAudio(root.transform, "Pump", new Vector3(0, 1, -47), true, .5f);
                var anchors = new GameObject("Anchors").transform; anchors.SetParent(root.transform, false);
                Anchor("PlayerSpawnA", anchors, new Vector3(-2, .08f, 0));
                Anchor("PlayerSpawnB", anchors, new Vector3(2, .08f, 0));
                var trader = Anchor("Trader", anchors, new Vector3(0, .05f, 6.7f));
                var stash = Anchor("Stash", anchors, new Vector3(9, .02f, -27));
                var artifact = Anchor("Artifact", anchors, new Vector3(-2, .26f, -49));
                var mutant = Anchor("MutantSpawn", anchors, new Vector3(2, .02f, -32));
                Model("StashChest", stash, Vector3.zero, false);
                Model("ArtifactCluster", artifact, Vector3.zero, false);
                Model("Burrower", mutant, Vector3.zero, false);
                // Торговца привязывает gameplay-композиция координатора к Anchors/Trader.
                var lamp = new GameObject("Холодное свечение минерала").AddComponent<Light>();
                lamp.transform.SetParent(artifact, false); lamp.transform.localPosition = Vector3.up * .7f;
                lamp.type = LightType.Point; lamp.range = 4; lamp.intensity = 1.5f;
                lamp.color = new Color(.2f, .8f, .9f); lamp.shadows = LightShadows.None;
                var vegetation = new GameObject("Берёзовые полосы и обочины").transform;
                vegetation.SetParent(root.transform, false);
                var random = new System.Random(281026);
                for (int i = 0; i < 66; i++)
                {
                    float z = -65 + (float)random.NextDouble() * 78;
                    float x = (i % 2 == 0 ? -1 : 1) * (14 + (float)random.NextDouble() * 17);
                    var tree = LegacyModel(i % 4 == 0 ? "shrub_wild" : "birch_young", vegetation, new Vector3(x, 0, z));
                    tree.transform.localRotation = Quaternion.Euler(0, (float)random.NextDouble() * 360, 0);
                    tree.transform.localScale = Vector3.one * (.8f + (float)random.NextDouble() * .6f);
                }
                for (int i = 0; i < 80; i++)
                {
                    float z = -64 + (float)random.NextDouble() * 76;
                    float x = (i % 2 == 0 ? -1 : 1) * (4.5f + (float)random.NextDouble() * 7);
                    var grass = LegacyModel("grass_verge", vegetation, new Vector3(x, .01f, z));
                    grass.transform.localRotation = Quaternion.Euler(0, (float)random.NextDouble() * 360, 0);
                }
                for (int i = 0; i < 12; i++)
                {
                    var rocks = Model("Rocks", root.transform,
                        new Vector3(i % 2 == 0 ? -12 : 13, 0, -14 - i * 4), true);
                    rocks.transform.localRotation = Quaternion.Euler(0, i * 71, 0);
                }
                Sign(root.transform, "ЗАСТАВА\nТОРГОВЕЦ", new Vector3(0, 2.7f, 4.1f), 0);
                Sign(root.transform, "СТАРАЯ НАСОСНАЯ\nОПАСНАЯ ЗОНА", new Vector3(0, 2.8f, -43.55f), 180);
                // Mark the path with low concrete posts, not invisible movement walls.
                for (int i = 0; i < 6; i++)
                {
                    var post = Model("Rocks", root.transform, new Vector3(-5, -.25f, -8 - i * 6), true);
                    post.transform.localScale = new Vector3(.28f, .7f, .28f);
                }
                return root;
            }
            catch { UnityEngine.Object.DestroyImmediate(root); throw; }
        }

        static void PrepareImports()
        {
            foreach (string path in Directory.GetFiles(Root + "/Models", "*.obj"))
            {
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) throw new InvalidOperationException("Модель ещё не импортирована: " + path);
                bool motionMesh = Path.GetFileName(path).StartsWith("Burrower", StringComparison.Ordinal) ||
                    Path.GetFileName(path).StartsWith("BlindDog", StringComparison.Ordinal);
                if (Mathf.Approximately(importer.globalScale, 1) && importer.importNormals == ModelImporterNormals.Import && (!motionMesh || importer.isReadable)) continue;
                if (motionMesh) importer.isReadable = true;
                importer.globalScale = 1; importer.importNormals = ModelImporterNormals.Import;
                importer.importTangents = ModelImporterTangents.CalculateMikk;
                importer.SaveAndReimport();
            }
        }

        static Transform Anchor(string name, Transform parent, Vector3 position)
        {
            var node = new GameObject(name).transform; node.SetParent(parent, false);
            node.localPosition = position;
            if (name.StartsWith("PlayerSpawn", StringComparison.Ordinal)) node.localRotation = Quaternion.Euler(0, 180, 0);
            return node;
        }

        static GameObject Model(string id, Transform parent, Vector3 position, bool collision, bool lod = true)
        {
            var node = new GameObject(id); node.transform.SetParent(parent, false); node.transform.localPosition = position;
            // Preserve the scene-facing Burrower node/name and its prefab identity; S1 uses the canonical blind dog.
            string meshId = id == "Burrower" ? "BlindDog" : id;
            var high = Import(Root + "/Models/" + meshId + "_LOD0.obj", node.transform);
            if (collision)
                foreach (var filter in high.GetComponentsInChildren<MeshFilter>())
                { var col = filter.gameObject.AddComponent<MeshCollider>(); col.sharedMesh = filter.sharedMesh; }
            if (lod)
            {
                var low = Import(Root + "/Models/" + meshId + "_LOD1.obj", node.transform);
                var group = node.AddComponent<LODGroup>();
                group.SetLODs(new[] {new LOD(.15f, high.GetComponentsInChildren<Renderer>()), new LOD(.012f, low.GetComponentsInChildren<Renderer>())});
                group.RecalculateBounds();
            }
            if (id == "Burrower") node.AddComponent<MutantMotion>();
            if (id == "Carbine") node.AddComponent<GunFeedback>().ShotClip = LoadAudio("CarbineShot");
            return node;
        }

        static AudioClip LoadAudio(string id)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/" + id + ".wav");
            if (clip == null) throw new FileNotFoundException("Нет собственного WAV S1", id);
            return clip;
        }

        static GameObject LegacyModel(string id, Transform parent, Vector3 position)
        {
            var node = new GameObject(id); node.transform.SetParent(parent, false); node.transform.localPosition = position;
            var high = Import(Legacy + "/models/" + id + "_LOD0.obj", node.transform);
            var low = Import(Legacy + "/models/" + id + "_LOD1.obj", node.transform);
            var group = node.AddComponent<LODGroup>();
            group.SetLODs(new[] {new LOD(.12f, high.GetComponentsInChildren<Renderer>()), new LOD(.009f, low.GetComponentsInChildren<Renderer>())});
            group.RecalculateBounds();
            return node;
        }

        static GameObject Import(string path, Transform parent)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (source == null) throw new FileNotFoundException("Не найден mesh S1", path);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
            instance.transform.SetParent(parent, false);
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>())
                renderer.sharedMaterials = renderer.sharedMaterials.Select(m => MaterialFor(ResolveSemantic(path, m == null ? null : m.name))).ToArray();
            return instance;
        }

        static readonly HashSet<string> Semantics = new HashSet<string>(StringComparer.Ordinal)
        {
            "Concrete", "Metal", "Wood", "Earth", "Path", "Rust", "Skin", "Ivory", "Glow",
            "BarkDark", "BirchBark", "LeafBirch", "LeafLight", "LeafShrub", "GrassDry", "GrassGreen"
        };

        static string[] SourceSemantics(string path)
        {
            return File.ReadLines(path).Where(line => line.StartsWith("usemtl ", StringComparison.Ordinal))
                .Select(line => line.Substring(7).Trim()).Distinct().ToArray();
        }

        static string ResolveSemantic(string modelPath, string importedName)
        {
            if (string.IsNullOrEmpty(importedName))
                throw new InvalidOperationException("S1_MATERIAL_MISSING slot: " + modelPath);
            string candidate = importedName.Replace(" (Instance)", "");
            string prefix = Path.GetFileNameWithoutExtension(modelPath) + "-";
            if (candidate.StartsWith(prefix, StringComparison.Ordinal)) candidate = candidate.Substring(prefix.Length);
            if (!Semantics.Contains(candidate) || !SourceSemantics(modelPath).Contains(candidate))
                throw new InvalidOperationException("S1_MATERIAL_UNKNOWN model=" + modelPath + " imported=" + importedName +
                    " resolved=" + candidate + " declared=" + string.Join(",", SourceSemantics(modelPath)));
            return candidate;
        }

        static Material MaterialFor(string name)
        {
            if (!Semantics.Contains(name)) throw new InvalidOperationException("S1_MATERIAL_UNKNOWN semantic=" + name);
            if (Materials.TryGetValue(name, out var cached)) return cached;
            string r7 = "Assets/DevGame/VisualSlice/EnvironmentFacadeR7/Materials/";
            string reused = name == "Concrete" ? "Concrete_Plinth" : name == "Metal" ? "Downpipe_DullGalvanizedPaint_r7" : name == "Wood" ? "WindowTimber_r7" : null;
            if (reused != null)
            {
                cached = AssetDatabase.LoadAssetAtPath<Material>(r7 + reused + ".mat");
                if (cached == null) throw new FileNotFoundException("Нет разрешённого R7 материала", reused);
                Materials[name] = cached; return cached;
            }
            string path = Root + "/Generated/Materials/" + name + ".mat";
            cached = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Standard");
            if (shader == null) throw new InvalidOperationException("S1 рассчитан на сохранённый Standard renderer");
            bool create = cached == null;
            if (create) cached = new Material(shader) {name = name};
            // Reapply the complete canonical state on every generation; existing GUID stays stable.
            cached.shader = shader; cached.name = name;
            cached.shaderKeywords = Array.Empty<string>();
            cached.mainTexture = null; cached.mainTextureScale = Vector2.one; cached.mainTextureOffset = Vector2.zero;
            cached.SetTexture("_BumpMap", null); cached.SetTexture("_MetallicGlossMap", null);
            cached.SetFloat("_Metallic", 0); cached.SetFloat("_Glossiness", .12f);
            cached.SetFloat("_Mode", 0); cached.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            cached.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero); cached.SetInt("_ZWrite", 1);
            cached.renderQueue = -1;
            cached.color = name == "Earth" ? new Color(.16f,.19f,.115f) : name == "Path" ? new Color(.30f,.25f,.17f) :
                name == "Rust" ? new Color(.36f,.16f,.075f) : name == "Skin" ? new Color(.24f,.16f,.13f) :
                name == "Ivory" ? new Color(.7f,.66f,.48f) : name == "Glow" ? new Color(.15f,.75f,.8f) : Color.white;
            bool foliage = name.StartsWith("Leaf", StringComparison.Ordinal) || name.StartsWith("Grass", StringComparison.Ordinal);
            bool textured = name == "Earth" || name == "Path" || foliage || name == "BarkDark" || name == "BirchBark";
            if (textured)
            {
                string albedoPath = name == "Earth"
                    ? "Assets/DevGame/VisualSlice/Content/RealismV1/EnvironmentR5/textures/brown_mud_leaves_01_BaseColor.png"
                    : Legacy + "/textures/" + (name == "Path" ? "GravelShoulder" : name) + "_BaseColor.png";
                var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
                if (albedo == null) throw new FileNotFoundException("S1_MATERIAL_TEXTURE_MISSING " + name, albedoPath);
                cached.mainTexture = albedo; cached.color = Color.white;
            }
            if (name == "Glow")
            {
                cached.EnableKeyword("_EMISSION"); cached.SetColor("_EmissionColor", new Color(.1f,.7f,.9f) * 2);
            }
            else cached.SetColor("_EmissionColor", Color.black);
            if (create) AssetDatabase.CreateAsset(cached, path);
            else EditorUtility.SetDirty(cached);
            Materials[name] = cached; return cached;
        }

        static void RepairPreviousGeneratedMaterials()
        {
            // Preserve old references/GUIDs too: an already-instantiated scene may still reference these assets.
            var prefixes = Directory.GetFiles(Root + "/Models", "*.obj")
                .Select(path => Path.GetFileNameWithoutExtension(path) + "-").ToArray();
            foreach (string path in Directory.GetFiles(Root + "/Generated/Materials", "*.mat"))
            {
                string oldName = Path.GetFileNameWithoutExtension(path);
                string prefix = prefixes.FirstOrDefault(value => oldName.StartsWith(value, StringComparison.Ordinal));
                if (prefix == null) continue;
                string semantic = oldName.Substring(prefix.Length);
                if (!Semantics.Contains(semantic))
                    throw new InvalidOperationException("S1_LEGACY_MATERIAL_UNKNOWN " + path);
                var previous = AssetDatabase.LoadAssetAtPath<Material>(path);
                var canonical = MaterialFor(semantic);
                previous.shader = canonical.shader;
                previous.CopyPropertiesFromMaterial(canonical);
                previous.name = oldName;
                EditorUtility.SetDirty(previous);
            }
        }

        [MenuItem("DevGame/S1/Diagnose content material bindings")]
        public static void DiagnoseMaterials()
        {
            var report = new System.Text.StringBuilder();
            report.AppendLine("S1 material binding diagnostic UTC " + DateTime.UtcNow.ToString("O"));
            var paths = Directory.GetFiles(Root + "/Models", "*.obj").Concat(new[] {
                Legacy + "/models/birch_young_LOD0.obj", Legacy + "/models/shrub_wild_LOD0.obj", Legacy + "/models/grass_verge_LOD0.obj" });
            int errors = 0;
            foreach (string path in paths)
            {
                report.AppendLine("MODEL " + path + " declared-usemtl=" + string.Join(",", SourceSemantics(path)));
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                report.AppendLine("IMPORT materialNaming=" + (importer == null ? "missing" : importer.materialName.ToString()));
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (source == null) { report.AppendLine("ERROR missing imported object"); errors++; continue; }
                foreach (var renderer in source.GetComponentsInChildren<Renderer>(true))
                {
                    var filter = renderer.GetComponent<MeshFilter>(); var mesh = filter == null ? null : filter.sharedMesh;
                    report.AppendLine("RENDERER " + renderer.name + " mesh=" + (mesh == null ? "none" : mesh.name) +
                        " submesh-count=" + (mesh == null ? -1 : mesh.subMeshCount) + " material-count=" + renderer.sharedMaterials.Length);
                    for (int i = 0; i < renderer.sharedMaterials.Length; i++)
                    {
                        var material = renderer.sharedMaterials[i];
                        report.AppendLine("  SLOT/submesh " + i + " " + DescribeMaterial(material));
                        try { report.AppendLine("  SEMANTIC " + ResolveSemantic(path, material == null ? null : material.name)); }
                        catch (Exception error) { report.AppendLine("  ERROR " + error.Message); errors++; }
                    }
                }
            }
            foreach (string path in Directory.GetFiles(Root + "/Generated/Materials", "*.mat"))
                report.AppendLine("GENERATED " + DescribeMaterial(AssetDatabase.LoadAssetAtPath<Material>(path)));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab != null)
                foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                    foreach (var material in renderer.sharedMaterials)
                        report.AppendLine("PREFAB renderer=" + renderer.name + " " + DescribeMaterial(material));
            report.AppendLine("semantic-errors=" + errors);
            Directory.CreateDirectory(Root + "/Diagnostics");
            File.WriteAllText(Root + "/Diagnostics/material-bindings.txt", report.ToString());
            AssetDatabase.Refresh();
            Debug.Log("S1_MATERIAL_DIAGNOSTIC semantic-errors=" + errors + " report=" + Root + "/Diagnostics/material-bindings.txt");
        }

        static string DescribeMaterial(Material material)
        {
            if (material == null) return "MISSING MATERIAL";
            string path = AssetDatabase.GetAssetPath(material);
            var texture = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
            string texturePath = texture == null ? "" : AssetDatabase.GetAssetPath(texture);
            var importer = texture == null ? null : AssetImporter.GetAtPath(texturePath) as TextureImporter;
            return "name=" + material.name + " material-guid=" + AssetDatabase.AssetPathToGUID(path) +
                " shader=" + (material.shader == null ? "MISSING" : material.shader.name) +
                " color=" + (material.HasProperty("_Color") ? material.color.ToString("F4") : "n/a") +
                " texture=" + texturePath + " texture-guid=" + AssetDatabase.AssetPathToGUID(texturePath) +
                " srgb=" + (importer == null ? "n/a" : importer.sRGBTexture.ToString());
        }

        [MenuItem("DevGame/S1/Patch generated content prefabs")]
        public static void PatchGeneratedPrefab()
        {
            BuildPrefab();
            DiagnoseMaterials();
        }

        static void AddAudio(Transform parent, string id, Vector3 position, bool spatial, float volume)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/" + id + ".wav");
            if (clip == null) throw new FileNotFoundException("Нет петли S1", id);
            var source = new GameObject(id + " ambience").AddComponent<AudioSource>();
            source.transform.SetParent(parent, false); source.transform.localPosition = position;
            source.clip = clip; source.loop = true; source.playOnAwake = true;
            source.spatialBlend = spatial ? 1 : 0; source.volume = volume;
            source.minDistance = 3; source.maxDistance = 22; source.rolloffMode = AudioRolloffMode.Linear;
        }

        static void Sign(Transform parent, string text, Vector3 position, float yaw)
        {
            var sign = new GameObject(text.Split('\n')[0]); sign.transform.SetParent(parent, false);
            sign.transform.localPosition = position; sign.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var mesh = sign.AddComponent<TextMesh>(); mesh.text = text; mesh.fontSize = 48; mesh.characterSize = .065f;
            mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center;
            mesh.color = new Color(.87f,.81f,.58f);
        }
    }
}
#endif
