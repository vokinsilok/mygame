#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DevGame.S2.Content;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    /// <summary>Импортирует только новый ItemsV2 и его девять Sprite. Сцены и действующие ссылки не меняет.</summary>
    public static class S3ApprovedItemImporter
    {
        public const string Root = "Assets/DevGame/S3/Content/Approved/ItemsV2";
        public const string SpriteRoot = "Assets/Resources/DevGameItems";
        const string LegacyHeldRoot = "Assets/DevGame/S2/Content/Generated";
        const string FrozenSourceManifestSha = "1c27755d1fd246314dd8030987cfa903c04424fa6ecd0ce743d778b530984f20";

        // JsonUtility writes these serialized DTO fields at import time.
#pragma warning disable CS0649
        [Serializable] sealed class ImportManifest
        {
            public int schemaVersion;
            public string sourcePack, sourceManifestSha256;
            public ItemSpec[] items;
            public SpriteSpec[] sprites;
            public FileSpec[] files;
        }
        [Serializable] sealed class ItemSpec
        {
            public string itemType, model, collision;
            public int templateId;
            public bool heldPrototype;
        }
        [Serializable] sealed class SpriteSpec { public string itemType, path; public int templateId; }
        [Serializable] sealed class FileSpec { public string path, sha256; }
        [Serializable] sealed class MaterialManifest { public MaterialSpec[] materials; }
        [Serializable] sealed class MaterialSpec
        {
            public string name, alphaMode;
            public MaterialMaps maps;
            public float normalStrength, ior, transmission;
        }
        [Serializable] sealed class MaterialMaps { public string BaseColor, Normal, MetallicSmoothness, AO; }
        [Serializable] sealed class CollisionSpec { public string itemType; public ColliderBox unityYUp; }
        [Serializable] sealed class ColliderBox { public string type; public float[] center, size; }
#pragma warning restore CS0649

        [MenuItem("DevGame/S3/Import approved ItemsV2 (prefabs and sprites only)")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("ITEMS_V2_EDITOR_ONLY");
            var manifest = Read<ImportManifest>(Root + "/IMPORT.json");
            if (manifest.schemaVersion != 2 || manifest.sourceManifestSha256 != FrozenSourceManifestSha)
                throw new InvalidOperationException("ITEMS_V2_FROZEN_SOURCE_MISMATCH");
            ValidateInputs(manifest);
            Directory.CreateDirectory(Root + "/Materials");
            Directory.CreateDirectory(Root + "/Prefabs/Visual");
            Directory.CreateDirectory(Root + "/Prefabs/World");
            Directory.CreateDirectory(Root + "/Prefabs/HeldPrototype");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var definitions = Read<MaterialManifest>(Root + "/MATERIALS.json").materials;
            if (definitions == null || definitions.Length == 0) throw new InvalidOperationException("ITEMS_V2_MATERIALS_MISSING");
            ConfigureTextures(definitions);
            var materials = definitions.ToDictionary(s => "IT2_" + s.name, BuildMaterial, StringComparer.Ordinal);
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                foreach (var spec in manifest.items)
                {
                    ConfigureModel(spec, materials);
                    BuildVisualAndWorld(spec, materials, preview);
                    if (spec.heldPrototype) BuildHeldPrototype(spec.itemType, preview);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
            foreach (var spec in manifest.sprites) ConfigureSprite(spec);
            AssetDatabase.SaveAssets();
            Debug.Log("S3_ITEMS_V2_IMPORTED prefabs-only models=" + manifest.items.Length + " sprites=" + manifest.sprites.Length + " scene_assignment=not_applied");
        }

        static T Read<T>(string path) where T : class
        {
            if (!File.Exists(path)) throw new FileNotFoundException("ITEMS_V2_INPUT_MISSING", path);
            var value = JsonUtility.FromJson<T>(File.ReadAllText(path));
            if (value == null) throw new InvalidDataException("ITEMS_V2_JSON_INVALID " + path);
            return value;
        }

        static string Hash(string path)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }

        static bool OwnedInput(string path) => !string.IsNullOrEmpty(path) && !path.Contains("..") &&
            (path.StartsWith(Root + "/", StringComparison.Ordinal) || path.StartsWith(SpriteRoot + "/", StringComparison.Ordinal));

        static void ValidateInputs(ImportManifest manifest)
        {
            if (manifest.items == null || manifest.items.Length != 7 || manifest.sprites == null || manifest.sprites.Length != 9 || manifest.files == null)
                throw new InvalidDataException("ITEMS_V2_MANIFEST_INCOMPLETE");
            foreach (var file in manifest.files)
            {
                if (!OwnedInput(file.path) || !File.Exists(file.path) || Hash(file.path) != file.sha256)
                    throw new InvalidDataException("ITEMS_V2_INPUT_HASH " + file.path);
            }
            var expected = new Dictionary<string, S1ItemTemplate>(StringComparer.Ordinal)
            {
                ["Food"] = S1ItemTemplate.Food, ["Water"] = S1ItemTemplate.Water,
                ["Bandage"] = S1ItemTemplate.Bandage, ["Medkit"] = S1ItemTemplate.Medkit,
                ["RepairKit"] = S1ItemTemplate.RepairKit, ["ArmorVest"] = S1ItemTemplate.ArmorVest,
                ["Helmet"] = S1ItemTemplate.Helmet, ["M700"] = S1ItemTemplate.M700, ["Ammo308"] = S1ItemTemplate.Ammo308
            };
            if (manifest.sprites.Select(s => s.itemType).Distinct(StringComparer.Ordinal).Count() != 9)
                throw new InvalidDataException("ITEMS_V2_DUPLICATE_SPRITE");
            if (manifest.items.Select(s => s.itemType).Distinct(StringComparer.Ordinal).Count() != 7 || manifest.items.Any(s => s.itemType == "M700" || s.itemType == "Ammo308"))
                throw new InvalidDataException("ITEMS_V2_MODEL_SET");
            foreach (var sprite in manifest.sprites)
                if (!expected.TryGetValue(sprite.itemType, out var id) || sprite.templateId != (int)id || sprite.path != SpriteRoot + "/" + sprite.itemType + ".png")
                    throw new InvalidDataException("ITEMS_V2_SPRITE_TEMPLATE " + sprite.itemType);
            foreach (var item in manifest.items)
                if (!expected.TryGetValue(item.itemType, out var id) || item.templateId != (int)id || !OwnedInput(item.model) || !OwnedInput(item.collision))
                    throw new InvalidDataException("ITEMS_V2_MODEL_TEMPLATE " + item.itemType);
        }

        static string TexturePath(string relative)
        {
            if (string.IsNullOrEmpty(relative) || relative.Contains("..") || !relative.StartsWith("textures/", StringComparison.Ordinal))
                throw new InvalidDataException("ITEMS_V2_TEXTURE_PATH " + relative);
            return Root + "/" + relative;
        }

        static void ConfigureTextures(MaterialSpec[] materials)
        {
            var roles = new Dictionary<string, string>(StringComparer.Ordinal);
            var alpha = new HashSet<string>(StringComparer.Ordinal);
            foreach (var spec in materials)
            {
                if (spec.maps == null) throw new InvalidDataException("ITEMS_V2_MAPS_MISSING " + spec.name);
                foreach (var pair in new[] { (spec.maps.BaseColor, "BaseColor"), (spec.maps.Normal, "Normal"), (spec.maps.MetallicSmoothness, "MetallicSmoothness"), (spec.maps.AO, "AO") })
                {
                    string path = TexturePath(pair.Item1);
                    if (roles.TryGetValue(path, out string previous) && previous != pair.Item2) throw new InvalidDataException("ITEMS_V2_TEXTURE_ROLE_CONFLICT " + path);
                    roles[path] = pair.Item2;
                }
                if (spec.alphaMode != "Opaque") alpha.Add(TexturePath(spec.maps.BaseColor));
            }
            foreach (var pair in roles)
            {
                var importer = AssetImporter.GetAtPath(pair.Key) as TextureImporter ?? throw new InvalidOperationException("ITEMS_V2_TEXTURE_IMPORTER " + pair.Key);
                bool normal = pair.Value == "Normal", colour = pair.Value == "BaseColor";
                importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.convertToNormalmap = false;
                importer.flipGreenChannel = false;
                importer.sRGBTexture = colour;
                importer.alphaSource = normal ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = colour && alpha.Contains(pair.Key); // MS.A is data, never transparency.
                importer.mipmapEnabled = true;
                importer.maxTextureSize = 1024;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.isReadable = false;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 4;
                importer.textureShape = TextureImporterShape.Texture2D;
                importer.SaveAndReimport();
            }
        }

        static Texture2D Map(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath(path)) ?? throw new InvalidOperationException("ITEMS_V2_TEXTURE_UNAVAILABLE " + path);

        static Material BuildMaterial(MaterialSpec source)
        {
            var shader = Shader.Find("Standard") ?? throw new InvalidOperationException("ITEMS_V2_STANDARD_SHADER_MISSING");
            string path = Root + "/Materials/IT2_" + source.name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); }
            material.shader = shader; material.name = "IT2_" + source.name; material.color = Color.white;
            material.SetTexture("_MainTex", Map(source.maps.BaseColor));
            material.SetTexture("_BumpMap", Map(source.maps.Normal)); material.SetFloat("_BumpScale", source.normalStrength); material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap", Map(source.maps.MetallicSmoothness)); material.SetFloat("_Metallic", 1); material.SetFloat("_Glossiness", 1); material.SetFloat("_GlossMapScale", 1);
            material.SetFloat("_SmoothnessTextureChannel", 0); material.EnableKeyword("_METALLICGLOSSMAP"); material.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            material.SetTexture("_OcclusionMap", Map(source.maps.AO)); material.SetFloat("_OcclusionStrength", .4f);
            foreach (string map in new[] { "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" })
            { material.SetTextureScale(map, Vector2.one); material.SetTextureOffset(map, Vector2.zero); }
            // Metric UVs already contain the authored tiling; do not multiply by tileMetres again.
            material.DisableKeyword("_ALPHATEST_ON"); material.DisableKeyword("_ALPHABLEND_ON"); material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.SetOverrideTag("RenderType", "Opaque"); material.SetFloat("_Mode", 0);
            material.SetInt("_SrcBlend", (int)BlendMode.One); material.SetInt("_DstBlend", (int)BlendMode.Zero); material.SetInt("_ZWrite", 1); material.renderQueue = -1;
            if (source.alphaMode == "Clip")
            {
                material.SetOverrideTag("RenderType", "TransparentCutout"); material.SetFloat("_Mode", 1); material.SetFloat("_Cutoff", .35f);
                material.EnableKeyword("_ALPHATEST_ON"); material.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else if (source.alphaMode == "Blend")
            {
                material.SetOverrideTag("RenderType", "Transparent"); material.SetFloat("_Mode", 3);
                material.SetInt("_SrcBlend", (int)BlendMode.One); material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha); material.SetInt("_ZWrite", 0);
                material.EnableKeyword("_ALPHAPREMULTIPLY_ON"); material.renderQueue = (int)RenderQueue.Transparent;
                // Standard preserves alpha/PBR maps, but has no physical transmission/IOR. Native PET inspection remains required.
            }
            else if (source.alphaMode != "Opaque") throw new InvalidDataException("ITEMS_V2_ALPHA_MODE " + source.alphaMode);
            EditorUtility.SetDirty(material); return material;
        }

        static Material Resolve(Material source, Dictionary<string, Material> materials)
        {
            if (source == null || !materials.TryGetValue(source.name, out var result)) throw new InvalidOperationException("ITEMS_V2_UNMAPPED_MATERIAL " + (source == null ? "<null>" : source.name));
            return result;
        }

        static void ConfigureModel(ItemSpec spec, Dictionary<string, Material> materials)
        {
            var importer = AssetImporter.GetAtPath(spec.model) as ModelImporter ?? throw new InvalidOperationException("ITEMS_V2_MODEL_IMPORTER " + spec.model);
            importer.globalScale = 1; importer.useFileScale = true;
            importer.importCameras = false; importer.importLights = false; importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None; importer.addCollider = false; importer.isReadable = false;
            importer.importNormals = ModelImporterNormals.Import; importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(spec.model) ?? throw new InvalidOperationException("ITEMS_V2_MODEL_UNAVAILABLE " + spec.model);
            foreach (var source in model.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct())
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), source.name), Resolve(source, materials));
            importer.SaveAndReimport();
        }

        static bool InLod(Transform item, Transform root, string suffix)
        {
            for (var current = item; current != null && current != root; current = current.parent)
                if (current.name.EndsWith(suffix, StringComparison.Ordinal)) return true;
            return false;
        }

        static void BuildVisualAndWorld(ItemSpec spec, Dictionary<string, Material> materials, Scene preview)
        {
            var root = new GameObject(spec.itemType) { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(root, preview); root.hideFlags = HideFlags.None;
            try
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(spec.model) ?? throw new InvalidOperationException("ITEMS_V2_MODEL_MISSING " + spec.model);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                foreach (var auto in model.GetComponentsInChildren<LODGroup>(true)) UnityEngine.Object.DestroyImmediate(auto);
                var high = new List<Renderer>(); var low = new List<Renderer>();
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    for (var node = renderer.transform; node != null && node != root.transform; node = node.parent) node.gameObject.SetActive(true);
                    renderer.enabled = true; renderer.sharedMaterials = renderer.sharedMaterials.Select(m => Resolve(m, materials)).ToArray();
                    if (InLod(renderer.transform, root.transform, "_LOD0")) high.Add(renderer);
                    else if (InLod(renderer.transform, root.transform, "_LOD1")) low.Add(renderer);
                    else throw new InvalidOperationException("ITEMS_V2_UNKNOWN_LOD " + renderer.name);
                }
                if (high.Count == 0 || low.Count == 0) throw new InvalidOperationException("ITEMS_V2_LOD_MISSING " + spec.itemType);
                var collision = Read<CollisionSpec>(spec.collision);
                if (collision.itemType != spec.itemType || collision.unityYUp == null || collision.unityYUp.type != "BoxCollider") throw new InvalidDataException("ITEMS_V2_COLLISION_SPEC " + spec.itemType);
                var bounds = high[0].bounds; foreach (var renderer in high.Skip(1)) bounds.Encapsulate(renderer.bounds);
                var expected = Vector(collision.unityYUp.size);
                if ((bounds.size - expected).magnitude > Mathf.Max(.001f, expected.magnitude * .015f)) throw new InvalidOperationException("ITEMS_V2_IMPORTED_METRIC_SIZE " + spec.itemType + " actual=" + bounds.size + " expected=" + expected);
                var lod = root.AddComponent<LODGroup>(); lod.fadeMode = LODFadeMode.None;
                lod.SetLODs(new[] { new LOD(.35f, high.ToArray()), new LOD(.07f, low.ToArray()) }); lod.RecalculateBounds();
                SavePrefab(root, Root + "/Prefabs/Visual/" + spec.itemType + ".prefab");
                var box = root.AddComponent<BoxCollider>(); box.center = Vector(collision.unityYUp.center); box.size = expected;
                SavePrefab(root, Root + "/Prefabs/World/" + spec.itemType + ".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static Vector3 Vector(float[] values)
        {
            if (values == null || values.Length != 3 || values.Any(float.IsNaN) || values.Any(float.IsInfinity)) throw new InvalidDataException("ITEMS_V2_VECTOR");
            return new Vector3(values[0], values[1], values[2]);
        }

        static void SavePrefab(GameObject value, string path)
        {
            if (PrefabUtility.SaveAsPrefabAsset(value, path) == null) throw new IOException("ITEMS_V2_PREFAB_SAVE " + path);
        }

        static void BuildHeldPrototype(string itemType, Scene preview)
        {
            var legacy = AssetDatabase.LoadAssetAtPath<GameObject>(LegacyHeldRoot + "/Held" + itemType + ".prefab") ?? throw new InvalidOperationException("ITEMS_V2_LEGACY_HELD_MISSING " + itemType);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(legacy, preview);
            try
            {
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                var motion = instance.GetComponent<S2UsePresentation>();
                if (motion == null || motion.ItemRoot == null || motion.LeftArm == null || motion.RightArm == null) throw new InvalidOperationException("ITEMS_V2_LEGACY_HELD_CONTRACT " + itemType);
                var old = motion.ItemRoot; var parent = old.parent; var position = old.localPosition; var rotation = old.localRotation; var scale = old.localScale;
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Prefabs/Visual/" + itemType + ".prefab");
                var replacement = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
                PrefabUtility.UnpackPrefabInstance(replacement, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                replacement.transform.localPosition = position; replacement.transform.localRotation = rotation; replacement.transform.localScale = scale;
                foreach (var group in replacement.GetComponentsInChildren<LODGroup>(true)) UnityEngine.Object.DestroyImmediate(group);
                foreach (var node in replacement.GetComponentsInChildren<Transform>(true).Where(t => t.name.EndsWith("_LOD1", StringComparison.Ordinal)).ToArray()) UnityEngine.Object.DestroyImmediate(node.gameObject);
                motion.ItemRoot = replacement.transform; UnityEngine.Object.DestroyImmediate(old.gameObject);
                instance.name = "Held" + itemType + "_V2_Prototype";
                // Arms, UsePose and complete ItemRoot local TRS remain the legacy contract. No scene automatically adopts this grip.
                SavePrefab(instance, Root + "/Prefabs/HeldPrototype/Held" + itemType + ".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        static void ConfigureSprite(SpriteSpec spec)
        {
            var importer = AssetImporter.GetAtPath(spec.path) as TextureImporter ?? throw new InvalidOperationException("ITEMS_V2_SPRITE_IMPORTER " + spec.path);
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100; importer.spritePivot = new Vector2(.5f, .5f); importer.spriteBorder = Vector4.zero;
            var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings); settings.spriteMeshType = SpriteMeshType.FullRect; settings.spriteAlignment = (int)SpriteAlignment.Center; importer.SetTextureSettings(settings);
            importer.sRGBTexture = true; importer.alphaSource = TextureImporterAlphaSource.FromInput; importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false; importer.isReadable = false; importer.maxTextureSize = 512;
            importer.textureCompression = TextureImporterCompression.Uncompressed; importer.crunchedCompression = false;
            importer.wrapMode = TextureWrapMode.Clamp; importer.filterMode = FilterMode.Bilinear; importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.SaveAndReimport();
            if (AssetDatabase.LoadAssetAtPath<Sprite>(spec.path) == null) throw new InvalidOperationException("ITEMS_V2_SPRITE_UNAVAILABLE " + spec.itemType);
        }
    }
}
#endif
