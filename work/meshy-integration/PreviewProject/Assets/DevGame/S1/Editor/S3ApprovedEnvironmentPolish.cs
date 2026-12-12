using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DevGame.S1.Editor
{
    // Только явный Editor-вызов. Авторские S3/S2 и Ready/package не записываются.
    public static class S3ApprovedEnvironmentPolish
    {
        const string ScenePath = "Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity";
        const string Root = "Assets/DevGame/S3/Content/Approved/EnvironmentV5";
        const string YardName = "S3 · одобренный участок VIS-v1";
        const string MarkerName = "ART001 · EnvironmentV5 · 2026-10-30-r1";
        const string GroundName = "Грунт v5 · 32м · без коллайдера";
        const string GroundMaterialPath = Root + "/Materials/Yard_GravelWet_V5.mat";
        const string WallMaterialPath = Root + "/Materials/Building_WeatheredPlaster_V5.mat";
        const string OriginalWallPath = "Packages/com.devgame.realism-sample/Ready/Materials/Building_WeatheredPlaster.mat";
        const string ModelPath = Root + "/Models/GroundRelief_32m_v5.fbx";
        static readonly Vector4 WaterBounds = new Vector4(-10, 0, 28, 39);

        [Serializable] sealed class Fields { public float[] groundMacroMeanLinearRGB, wallColorMeanLinearRGB; }
        sealed class GroundStats { public int chunks, vertices, triangles; public Bounds bounds; }
        sealed class ColliderState { public Collider collider; public bool enabled, active; }
        sealed class GateState { public Renderer renderer; public bool enabled; public Material[] materials; }

        [MenuItem("DevGame/S3/Apply approved environment v5 to VIS derivative")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("S3_ENV_V5_EDIT_MODE_REQUIRED");
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var open = SceneManager.GetSceneAt(i);
                if (open.isDirty) throw new InvalidOperationException("S3_ENV_V5_UNSAVED_SCENE " + open.path);
            }
            if (!File.Exists(ProjectFile(ScenePath))) throw new FileNotFoundException("S3_ENV_V5_VIS_DERIVATIVE_REQUIRED", ScenePath);
            string authorHash = HashAsset(S3Builder.ScenePath);
            string s2Hash = HashAsset(S2Builder.ScenePath);
            Debug.Log("S3_ENV_V5_BEGIN derivative=" + ScenePath + " original_sha256=" + authorHash + " s2_sha256=" + s2Hash);

            // Единственный OpenScene в этом методе: уже созданная VIS-производная.
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            RequireDerivative(scene);
            var yards = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Where(t => t.name == YardName).ToArray();
            if (yards.Length != 1) throw new InvalidOperationException("S3_ENV_V5_YARD_COUNT " + yards.Length);
            Transform yard = yards[0];
            Vector3 yardScale = yard.lossyScale;
            var absoluteScale = new Vector3(Mathf.Abs(yardScale.x), Mathf.Abs(yardScale.y), Mathf.Abs(yardScale.z));
            if (yard.position.sqrMagnitude > .000001f || Quaternion.Angle(yard.rotation, Quaternion.identity) > .01f || (absoluteScale - Vector3.one).sqrMagnitude > .000001f)
                throw new InvalidOperationException("S3_ENV_V5_YARD_MUST_BE_METRIC_AT_WORLD_ORIGIN position=" + yard.position + " scale=" + yardScale);
            var markers = yard.Cast<Transform>().Where(t => t.name == MarkerName).ToArray();
            if (markers.Length > 1) throw new InvalidOperationException("S3_ENV_V5_DUPLICATE_MARKER");
            if (markers.Length == 1)
            {
                ValidateApplied(yard, markers[0]);
                AssertProtected(authorHash, s2Hash);
                Debug.Log("S3_ENV_V5_ALREADY_APPLIED marker=" + MarkerName + " original_sha256=" + authorHash + " scene_not_saved=true");
                return;
            }

            var hero = yard.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "GEO_Ground_HeroYard").ToArray();
            if (hero.Length != 1) throw new InvalidOperationException("S3_ENV_V5_HERO_RENDERER_COUNT " + hero.Length);
            var gate = CaptureGate(yard);
            var colliders = yard.GetComponentsInChildren<Collider>(true).Select(c => new ColliderState { collider = c, enabled = c.enabled, active = c.gameObject.activeSelf }).ToArray();
            EnsureFolder(Root + "/Materials"); EnsureFolder(Root + "/Meshes");
            var field = JsonUtility.FromJson<Fields>(File.ReadAllText(ProjectFile(Root + "/SourceContract/FIELD_PARAMETERS.json")));
            RequireMean(field?.groundMacroMeanLinearRGB, "ground"); RequireMean(field?.wallColorMeanLinearRGB, "wall");
            ConfigureModel();
            ConfigureTextures();
            Shader groundShader = RequireShader(Root + "/Shaders/GroundDetailV5.shader", "DevGame/RealismSample/GroundDetailV5");
            Shader wallShader = RequireShader(Root + "/Shaders/WallWeatheringV5.shader", "DevGame/RealismSample/WallWeatheringV5");
            var groundMaterial = CreateGroundMaterial(groundShader, field);
            var wallMaterial = CreateWallMaterial(wallShader, field);

            var marker = new GameObject(MarkerName); marker.transform.SetParent(yard, false);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) ?? throw new InvalidOperationException("S3_ENV_V5_GROUND_MODEL_MISSING");
            var ground = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            PrefabUtility.UnpackPrefabInstance(ground, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            ground.name = GroundName; ground.transform.SetParent(marker.transform, false);
            // Базис FBX сохраняется; globalScale=1 и метрический atlas проверяются ниже.
            ground.transform.localPosition = Vector3.zero;
            if (ground.GetComponentsInChildren<Collider>(true).Length != 0) throw new InvalidOperationException("S3_ENV_V5_NEW_COLLIDER_FORBIDDEN");
            AlignGroundToAtlas(ground.transform, yard);
            foreach (var renderer in ground.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.sharedMaterials = Enumerable.Repeat(groundMaterial, renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount).ToArray();
                renderer.shadowCastingMode = ShadowCastingMode.On; renderer.receiveShadows = true;
                GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, StaticEditorFlags.BatchingStatic);
            }
            var stats = InspectGround(ground.transform);
            AssertEmptyWaterIntersection(stats.bounds);
            int wallCopies = BakeWallCopies(yard, wallMaterial);
            if (wallCopies == 0) throw new InvalidOperationException("S3_ENV_V5_NO_PLASTER_WALLS");
            hero[0].enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(hero[0]);
            AssertGateUnchanged(gate);
            AssertCollidersUnchanged(yard, colliders);
            ValidateApplied(yard, marker.transform);
            AssertProtected(authorHash, s2Hash);
            RequireDerivative(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("S3_ENV_V5_VIS_SAVE_FAILED");
            AssertProtected(authorHash, s2Hash);
            Debug.Log("S3_ENV_V5_APPLIED chunks=" + stats.chunks + " vertices=" + stats.vertices + " triangles=" + stats.triangles + " wall_mesh_copies=" + wallCopies + " colliders_preserved=" + colliders.Length + " gate_approach_preserved=true original_sha256=" + authorHash + " s2_sha256=" + s2Hash);
        }

        static string ProjectFile(string assetPath) => Path.Combine(Path.GetDirectoryName(Application.dataPath), assetPath);
        static string HashAsset(string path)
        {
            string file = ProjectFile(path);
            if (!File.Exists(file)) throw new FileNotFoundException("S3_ENV_V5_PROTECTED_SCENE_MISSING", file);
            using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file))).Replace("-", "").ToLowerInvariant();
        }
        static void AssertProtected(string authorHash, string s2Hash)
        {
            if (HashAsset(S3Builder.ScenePath) != authorHash) throw new InvalidOperationException("S3_ENV_V5_ORIGINAL_S3_CHANGED");
            if (HashAsset(S2Builder.ScenePath) != s2Hash) throw new InvalidOperationException("S3_ENV_V5_ORIGINAL_S2_CHANGED");
        }
        static void RequireDerivative(Scene scene)
        {
            if (!scene.IsValid() || scene.path != ScenePath || scene.path == S3Builder.ScenePath || scene.path == S2Builder.ScenePath)
                throw new InvalidOperationException("S3_ENV_V5_WRONG_SCENE " + scene.path);
        }
        static void EnsureFolder(string path)
        {
            if (!path.StartsWith(Root + "/", StringComparison.Ordinal)) throw new InvalidOperationException("S3_ENV_V5_WRITE_SCOPE " + path);
            Directory.CreateDirectory(ProjectFile(path)); AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (!AssetDatabase.IsValidFolder(path)) throw new InvalidOperationException("S3_ENV_V5_FOLDER_IMPORT_FAILED " + path);
        }
        static void SaveOwned(Object asset)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            if (!path.StartsWith(Root + "/", StringComparison.Ordinal)) throw new InvalidOperationException("S3_ENV_V5_ASSET_SAVE_SCOPE " + path);
            EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset);
        }
        static void RequireMean(float[] mean, string label)
        {
            if (mean == null || mean.Length != 3 || mean.Any(v => float.IsNaN(v) || float.IsInfinity(v) || v <= 0)) throw new InvalidOperationException("S3_ENV_V5_BAD_MEAN " + label);
        }
        static Vector4 Mean(float[] values) => new Vector4(values[0], values[1], values[2], 1);
        static Shader RequireShader(string path, string expected)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (shader == null || shader.name != expected) throw new InvalidOperationException("S3_ENV_V5_SHADER_NULL_OR_WRONG " + path);
            if (ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("S3_ENV_V5_SHADER_COMPILE_ERROR " + path);
            Debug.Log("S3_ENV_V5_SHADER path=" + path + " name=" + shader.name + " supported=" + shader.isSupported);
            return shader;
        }
        static void ConfigureModel()
        {
            AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter ?? throw new InvalidOperationException("S3_ENV_V5_MODEL_IMPORTER_MISSING");
            importer.globalScale = 1; importer.useFileScale = true; importer.isReadable = true;
            importer.importCameras = false; importer.importLights = false; importer.importAnimation = false; importer.animationType = ModelImporterAnimationType.None;
            importer.addCollider = false; importer.importNormals = ModelImporterNormals.Import; importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.meshCompression = ModelImporterMeshCompression.Off; importer.weldVertices = false;
            importer.optimizeMeshVertices = false; importer.optimizeMeshPolygons = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None; importer.SaveAndReimport();
        }
        static void ConfigureTextures()
        {
            ConfigureTexture("Ground_PhotoGravel_BaseColor_2048.png", true, false, false, false);
            ConfigureTexture("Ground_CompactedGrayGravel_Normal.png", false, true, false, false);
            ConfigureTexture("Ground_CompactedGrayGravel_Roughness.png", false, false, false, false);
            ConfigureTexture("Ground_CompactedGrayGravel_MetallicSmoothness.png", false, false, false, true);
            ConfigureTexture("Ground_CompactedGrayGravel_AO.png", false, false, false, false);
            ConfigureTexture("Ground_MacroColor_512.png", true, false, true, false);
            ConfigureTexture("Ground_CompactionWetness_512.png", false, false, true, true);
            ConfigureTexture("Wall_PhotoWeatheringColor_1024.png", true, false, true, false);
            ConfigureTexture("Wall_SourceAwareWeatheringMask_1024.png", false, false, true, true);
        }
        static void ConfigureTexture(string name, bool srgb, bool normal, bool clamp, bool alpha)
        {
            string path = Root + "/Textures/" + name;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter ?? throw new InvalidOperationException("S3_ENV_V5_TEXTURE_IMPORTER_MISSING " + path);
            // Shape обязателен: неполная новая meta могла импортироваться Cubemap,
            // при этом PNG/путь исправны, но LoadAssetAtPath<Texture2D> вернёт null.
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = srgb; importer.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = false; importer.flipGreenChannel = false; importer.isReadable = false;
            importer.mipmapEnabled = true; importer.mipMapsPreserveCoverage = false; importer.anisoLevel = 16;
            importer.filterMode = FilterMode.Trilinear; importer.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            importer.npotScale = TextureImporterNPOTScale.None; importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            var settings = importer.GetDefaultPlatformTextureSettings(); settings.format = TextureImporterFormat.RGBA32; settings.maxTextureSize = 2048; settings.textureCompression = TextureImporterCompression.Uncompressed; settings.crunchedCompression = false; importer.SetPlatformTextureSettings(settings);
            var standalone = importer.GetPlatformTextureSettings("Standalone"); standalone.name = "Standalone"; standalone.overridden = true; standalone.format = TextureImporterFormat.RGBA32; standalone.maxTextureSize = 2048; standalone.textureCompression = TextureImporterCompression.Uncompressed; standalone.crunchedCompression = false; importer.SetPlatformTextureSettings(standalone);
            importer.SaveAndReimport();
        }
        static Texture2D Texture(string name)
        {
            string path = Root + "/Textures/" + name;
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null) throw new InvalidOperationException("S3_ENV_V5_TEXTURE_NULL path=" + path + " main_type=" + AssetDatabase.GetMainAssetTypeAtPath(path));
            return texture;
        }
        static Material CreateGroundMaterial(Shader shader, Fields field)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialPath);
            if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, GroundMaterialPath); }
            material.name = "Yard_GravelWet_V5"; material.shader = shader; material.color = Color.white;
            material.SetTexture("_MainTex", Texture("Ground_PhotoGravel_BaseColor_2048.png"));
            material.SetTexture("_BumpMap", Texture("Ground_CompactedGrayGravel_Normal.png"));
            material.SetTexture("_MetallicGlossMap", Texture("Ground_CompactedGrayGravel_MetallicSmoothness.png"));
            material.SetTexture("_OcclusionMap", Texture("Ground_CompactedGrayGravel_AO.png"));
            material.SetTexture("_MacroTex", Texture("Ground_MacroColor_512.png"));
            material.SetTexture("_MacroMask", Texture("Ground_CompactionWetness_512.png"));
            foreach (string property in new[] { "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_MacroTex", "_MacroMask" }) { material.SetTextureScale(property, Vector2.one); material.SetTextureOffset(property, Vector2.zero); }
            material.SetVector("_MacroMean", Mean(field.groundMacroMeanLinearRGB)); material.SetVector("_AtlasMinMeters", new Vector4(-16, -16, 0, 0));
            material.SetFloat("_AtlasSizeMeters", 32); material.SetFloat("_TileMeters", 2.25f); material.SetFloat("_BumpScale", .7f);
            material.SetFloat("_Metallic", 0); material.SetFloat("_Glossiness", .14f); material.SetFloat("_GlossMapScale", 1); material.SetFloat("_OcclusionStrength", .8f);
            SaveOwned(material); return material;
        }
        static Material CreateWallMaterial(Shader shader, Fields field)
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>(OriginalWallPath) ?? throw new InvalidOperationException("S3_ENV_V5_ORIGINAL_WALL_MATERIAL_MISSING");
            var material = AssetDatabase.LoadAssetAtPath<Material>(WallMaterialPath);
            if (material == null) { material = new Material(source); AssetDatabase.CreateAsset(material, WallMaterialPath); }
            material.shader = source.shader; material.CopyPropertiesFromMaterial(source); material.shader = shader; material.name = "Building_WeatheredPlaster_V5";
            material.SetTexture("_WeatheringColor", Texture("Wall_PhotoWeatheringColor_1024.png")); material.SetTexture("_WeatheringMask", Texture("Wall_SourceAwareWeatheringMask_1024.png"));
            material.SetVector("_WeatheringMean", Mean(field.wallColorMeanLinearRGB));
            material.SetFloat("_WeatheringEnabled", 1); SaveOwned(material); return material;
        }

        static float GroundAtlasError(Transform model, Transform yard)
        {
            float error = 0;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh; var vertices = mesh.vertices; var uv = mesh.uv;
                if (uv.Length != vertices.Length) throw new InvalidOperationException("S3_ENV_V5_GROUND_ATLAS_MISSING " + filter.name);
                Matrix4x4 matrix = AuthoringWorldToYard(yard) * filter.transform.localToWorldMatrix;
                for (int i = 0; i < vertices.Length; i++) { Vector3 p = matrix.MultiplyPoint3x4(vertices[i]); error = Mathf.Max(error, Mathf.Abs(p.x - (uv[i].x * 32 - 16)), Mathf.Abs(p.z - (uv[i].y * 32 - 16))); }
            }
            return error;
        }
        static void AlignGroundToAtlas(Transform ground, Transform yard)
        {
            float before = GroundAtlasError(ground, yard);
            if (before > .001f) { var scale = ground.localScale; ground.localScale = new Vector3(-scale.x, scale.y, scale.z); if (GroundAtlasError(ground, yard) > .001f) throw new InvalidOperationException("S3_ENV_V5_FBX_ATLAS_BASIS_MISMATCH " + before); }
            Debug.Log("S3_ENV_V5_GROUND_BASIS scale=" + ground.localScale + " max_atlas_error_m=" + GroundAtlasError(ground, yard).ToString("G9", CultureInfo.InvariantCulture));
        }
        static GroundStats InspectGround(Transform ground)
        {
            var result = new GroundStats(); bool first = true;
            foreach (var filter in ground.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh ?? throw new InvalidOperationException("S3_ENV_V5_NULL_GROUND_MESH");
                var renderer = filter.GetComponent<MeshRenderer>() ?? throw new InvalidOperationException("S3_ENV_V5_NULL_GROUND_RENDERER");
                result.chunks++; result.vertices += mesh.vertexCount; result.triangles += mesh.triangles.Length / 3;
                if (first) { result.bounds = renderer.bounds; first = false; } else result.bounds.Encapsulate(renderer.bounds);
            }
            if (result.chunks != 16 || result.vertices != 57916 || result.triangles != 111854) throw new InvalidOperationException("S3_ENV_V5_MESH_STATS_MISMATCH chunks=" + result.chunks + " vertices=" + result.vertices + " triangles=" + result.triangles);
            if (Mathf.Abs(result.bounds.min.x + 16) > .01f || Mathf.Abs(result.bounds.max.x - 16) > .01f || Mathf.Abs(result.bounds.min.z + 16) > .01f || Mathf.Abs(result.bounds.max.z - 16) > .01f) throw new InvalidOperationException("S3_ENV_V5_GROUND_METRES_OR_BOUNDS_MISMATCH " + result.bounds);
            if (result.bounds.min.y < -.04f || result.bounds.min.y > -.03f || result.bounds.max.y > 0 || result.bounds.max.y < -.015f) throw new InvalidOperationException("S3_ENV_V5_RELIEF_HEIGHT_MISMATCH " + result.bounds);
            return result;
        }
        static void AssertEmptyWaterIntersection(Bounds ground)
        {
            bool intersects = ground.min.x < WaterBounds.y && ground.max.x > WaterBounds.x && ground.min.z < WaterBounds.w && ground.max.z > WaterBounds.z;
            Debug.Log("S3_ENV_V5_WATER ground_xz=[-16,16;-16,16] s2_water_xz=[-10,0;28,39] intersection=" + (intersects ? "NONEMPTY" : "EMPTY"));
            if (intersects) throw new InvalidOperationException("S3_ENV_V5_WATER_INTERSECTION_FORBIDDEN");
        }
        static int BakeWallCopies(Transform yard, Material material)
        {
            int count = 0, exterior = 0, interior = 0;
            foreach (var filter in yard.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = filter.GetComponent<Renderer>();
                if (renderer == null || !renderer.sharedMaterials.Any(m => m != null && AssetDatabase.GetAssetPath(m) == OriginalWallPath)) continue;
                var original = filter.sharedMesh ?? throw new InvalidOperationException("S3_ENV_V5_NULL_WALL_MESH " + filter.name);
                var copy = Object.Instantiate(original); copy.name = original.name + "_EnvironmentV5_UV3";
                var vertices = copy.vertices; var normals = copy.normals; var uv3 = new List<Vector2>(vertices.Length);
                if (normals.Length != vertices.Length) throw new InvalidOperationException("S3_ENV_V5_WALL_NORMALS_MISSING " + filter.name);
                Matrix4x4 pointMatrix = AuthoringWorldToYard(yard) * filter.transform.localToWorldMatrix;
                Matrix4x4 normalMatrix = pointMatrix.inverse.transpose;
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 p = pointMatrix.MultiplyPoint3x4(vertices[i]), n = normalMatrix.MultiplyVector(normals[i]).normalized;
                    Vector2 atlas = WallAtlas(p, n); uv3.Add(atlas); if (atlas.x < 0) interior++; else exterior++;
                }
                copy.SetUVs(2, uv3); if (copy.tangents.Length != vertices.Length) copy.RecalculateTangents();
                string path = Root + "/Meshes/Wall_" + HierarchyKey(filter.transform, yard) + ".asset";
                var asset = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (asset == null) { AssetDatabase.CreateAsset(copy, path); asset = copy; }
                else { EditorUtility.CopySerialized(copy, asset); Object.DestroyImmediate(copy); }
                SaveOwned(asset); filter.sharedMesh = asset;
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) if (materials[i] != null && AssetDatabase.GetAssetPath(materials[i]) == OriginalWallPath) materials[i] = material;
                renderer.sharedMaterials = materials;
                PrefabUtility.RecordPrefabInstancePropertyModifications(filter); PrefabUtility.RecordPrefabInstancePropertyModifications(renderer); count++;
            }
            if (exterior == 0) throw new InvalidOperationException("S3_ENV_V5_WALL_ATLAS_NO_EXTERIOR");
            Debug.Log("S3_ENV_V5_WALL_UV3 mesh_copies=" + count + " exterior_vertices=" + exterior + " clean_interior_vertices=" + interior + " original_ready_unchanged=true");
            return count;
        }
        static Vector2 WallAtlas(Vector3 p, Vector3 n)
        {
            float u; Vector2 offset;
            if (n.z < -.5f && p.z < 4.24f) { u = (p.x + 10) / 13; offset = Vector2.zero; }
            else if (n.x > .5f && p.x > 2.8f) { u = (p.z - 4) / 10; offset = new Vector2(.5f, 0); }
            else if (n.z > .5f && p.z > 13.8f) { u = (3 - p.x) / 13; offset = new Vector2(0, .5f); }
            else if (n.x < -.5f && p.x < -9.8f) { u = (14 - p.z) / 10; offset = new Vector2(.5f, .5f); }
            else return new Vector2(-1, -1);
            return offset + new Vector2((.5f + Mathf.Clamp01(u) * 511) / 1024, (.5f + Mathf.Clamp01(p.y / 5.6f) * 511) / 1024);
        }
        static Matrix4x4 AuthoringWorldToYard(Transform yard)
        {
            // Ready/Yard scaleX=-1 уже компенсирует FBX при показе в Unity.
            // Дизайн/UV-atlas заданы в метрах X/Z этого показанного участка,
            // поэтому знак импортного basis не должен зеркалить новые поля.
            Vector3 scale = yard.lossyScale;
            return Matrix4x4.Scale(new Vector3(Mathf.Sign(scale.x), Mathf.Sign(scale.y), Mathf.Sign(scale.z))) * yard.worldToLocalMatrix;
        }
        static string HierarchyKey(Transform node, Transform yard)
        {
            var parts = new List<string>(); for (var t = node; t != null && t != yard; t = t.parent) parts.Add(t.name + "#" + t.GetSiblingIndex());
            parts.Reverse(); using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(string.Join("/", parts)))).Replace("-", "").Substring(0, 20).ToLowerInvariant();
        }
        static GateState[] CaptureGate(Transform yard)
        {
            var gates = yard.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "GEO_Ground_GateApproach").Select(r => new GateState { renderer = r, enabled = r.enabled, materials = r.sharedMaterials }).ToArray();
            if (gates.Length != 1 || !gates[0].materials.Any(m => m != null && m.shader != null && m.shader.name == "DevGame/S3/ApprovedGround")) throw new InvalidOperationException("S3_ENV_V5_EXISTING_GATE_WATER_CUT_REQUIRED");
            return gates;
        }
        static void AssertGateUnchanged(GateState[] gate)
        {
            foreach (var item in gate) if (item.renderer == null || item.renderer.enabled != item.enabled || !item.renderer.sharedMaterials.SequenceEqual(item.materials)) throw new InvalidOperationException("S3_ENV_V5_GATE_APPROACH_CHANGED");
        }
        static void AssertCollidersUnchanged(Transform yard, ColliderState[] state)
        {
            if (yard.GetComponentsInChildren<Collider>(true).Length != state.Length || state.Any(s => s.collider == null || s.collider.enabled != s.enabled || s.collider.gameObject.activeSelf != s.active)) throw new InvalidOperationException("S3_ENV_V5_EXISTING_COLLIDERS_CHANGED");
        }
        static void ValidateApplied(Transform yard, Transform marker)
        {
            var ground = marker.Find(GroundName) ?? throw new InvalidOperationException("S3_ENV_V5_MARKER_INCOMPLETE_GROUND");
            AssertEmptyWaterIntersection(InspectGround(ground).bounds);
            if (ground.GetComponentsInChildren<Collider>(true).Length != 0) throw new InvalidOperationException("S3_ENV_V5_UNEXPECTED_GROUND_COLLIDER");
            var hero = yard.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "GEO_Ground_HeroYard").ToArray();
            if (hero.Length != 1 || hero[0].enabled) throw new InvalidOperationException("S3_ENV_V5_OLD_HERO_RENDERER_STILL_ENABLED");
            var groundMaterial = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialPath);
            if (groundMaterial == null || ground.GetComponentsInChildren<MeshRenderer>(true).Any(r => r.sharedMaterials.Any(m => m != groundMaterial))) throw new InvalidOperationException("S3_ENV_V5_GROUND_MATERIAL_MISMATCH");
            var wallMaterial = AssetDatabase.LoadAssetAtPath<Material>(WallMaterialPath);
            if (wallMaterial == null || wallMaterial.shader == null || wallMaterial.shader.name != "DevGame/RealismSample/WallWeatheringV5" || wallMaterial.GetFloat("_WeatheringEnabled") != 1) throw new InvalidOperationException("S3_ENV_V5_WALL_BINDING_INCOMPLETE");
            int walls = 0;
            foreach (var filter in yard.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = filter.GetComponent<Renderer>(); if (renderer == null || !renderer.sharedMaterials.Contains(wallMaterial)) continue;
                if (!AssetDatabase.GetAssetPath(filter.sharedMesh).StartsWith(Root + "/Meshes/", StringComparison.Ordinal) || filter.sharedMesh.uv3.Length != filter.sharedMesh.vertexCount) throw new InvalidOperationException("S3_ENV_V5_WALL_COPY_UV3_MISSING " + filter.name);
                walls++;
            }
            if (walls == 0) throw new InvalidOperationException("S3_ENV_V5_MARKER_INCOMPLETE_WALLS");
            CaptureGate(yard);
        }
    }
}
