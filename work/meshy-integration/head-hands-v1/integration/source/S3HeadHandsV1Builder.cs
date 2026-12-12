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
using Object = UnityEngine.Object;

namespace DevGame.S1.Editor
{
    /// <summary>Только новая визуальная поставка в изолированной копии. Исходные prefab/scene не сохраняются.</summary>
    public static class S3HeadHandsV1Builder
    {
        const string Project = "/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject";
        const string Root = "Assets/DevGame/S3/Content/HeadsHandsV1";
        const string Resource = Root + "/Resources/DevGame/HeadsV1/Male.prefab";
        const string DefaultSettings = "HEAD_HANDS_V1.json";
        const string ShaderPath = Root + "/HeadHandsPbr.shader";
        static readonly S1ItemTemplate[] HeldTemplates = { S1ItemTemplate.Food, S1ItemTemplate.Water, S1ItemTemplate.Bandage, S1ItemTemplate.RepairKit, S1ItemTemplate.Medkit };
        static readonly S1ItemTemplate[] Medicines = { S1ItemTemplate.Saline, S1ItemTemplate.Sedative, S1ItemTemplate.Splint, S1ItemTemplate.Painkiller, S1ItemTemplate.Antiseptic, S1ItemTemplate.Enterosorbent, S1ItemTemplate.Antibiotic };

        [Serializable] public sealed class FileInput { public string source, sha256; }
        [Serializable] public sealed class MeshInput { public string source, sha256, meshName; public bool reflectX; }
        [Serializable] public sealed class PbrInput
        {
            public string name;
            public FileInput albedo, normal, roughness, mask;
            public float[] baseColor;
            public float normalScale = 1, roughnessScale = 1;
        }
        [Serializable] public sealed class Pose
        {
            public float[] position = { 0, 0, 0 }, euler = { 0, 0, 0 }, scale = { 1, 1, 1 };
            public bool visible = true;
            public bool followItem;
        }
        [Serializable] public sealed class HeldInput
        {
            public string template, sourcePrefab, sourceSHA256;
            public Pose leftPose = new Pose(), rightPose = new Pose();
        }
        [Serializable] public sealed class HelmetFit
        {
            public float upOffset;
            public float[] scale = { 1, 1, 1 };
        }
        [Serializable] public sealed class Settings
        {
            public string sourceScene, sourceSceneSHA256;
            public string outputScene = Root + "/Scenes/S3_Meshy_S3B_HeadHandsV1.unity";
            public MeshInput[] headLods, leftLods, rightLods;
            public PbrInput[] headMaterials, leftMaterials, rightMaterials;
            public HeldInput[] held;
            public HelmetFit helmetFit;
            public float[] headLodTransitions = { .10f, .035f, 0 };
            public float[] handLodTransitions = { .55f, .22f, 0 };
        }
        [Serializable] sealed class FileHash { public string path, sha256; }
        [Serializable] sealed class HeldReceipt
        {
            public string template, source, target, pose;
            public int disabledLegacyArmRenderers;
            public Pose leftPose, rightPose, itemAnchor, leftAnchor, rightAnchor;
        }
        [Serializable] sealed class MeshReceipt
        {
            public string asset;
            public int vertices, triangles, materialSlots;
            public Vector3 boundsCenter, boundsSize;
        }
        [Serializable] sealed class MeshImportReceipt
        {
            public string source, sourceSHA256, meshName, importedAsset;
            public int lod;
            public int[] trianglesPerSubmesh;
            public bool reflectX;
            public float importedMatrixDeterminant, bakedMatrixDeterminant;
            public Vector3 boundsCenter, boundsSize;
        }
        [Serializable] sealed class HelmetFitReceipt
        {
            public string originalTemplate, originalSHA256, fittedTemplate;
            public float upOffset;
            public Vector3 scale, prefabBoundsCenter, prefabBoundsSize;
        }
        [Serializable] sealed class Receipt
        {
            public string createdUtc, unityVersion, sourceScene, sourceSceneSHA256, outputScene, resource;
            public string status = "imported-and-authored; player builds and in-game review pending";
            public List<FileHash> protectedSources = new List<FileHash>();
            public List<FileHash> generated = new List<FileHash>();
            public List<HeldReceipt> held = new List<HeldReceipt>();
            public List<MeshReceipt> meshes = new List<MeshReceipt>();
            public List<MeshImportReceipt> meshImports = new List<MeshImportReceipt>();
            public HelmetFitReceipt helmetFit;
            public int headLods = 3, hairShapesPerLod = 8, leftLods = 3, rightLods = 3;
            public float maxHairDisplacementMeters = .02f;
            public bool inGameVerified, ownerAccepted;
        }
        sealed class BuildState
        {
            public readonly Dictionary<string, string> imports = new Dictionary<string, string>();
            public readonly HashSet<string> generated = new HashSet<string>();
            public readonly Dictionary<string, string> protectedFiles = new Dictionary<string, string>();
            public readonly Receipt receipt = new Receipt();
        }

        [MenuItem("DevGame/S3/Heads and hands V1/Prepare isolated visual delta")]
        public static void Run()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-headHandsConfig");
            if (index >= 0 && index + 1 >= args.Length) throw new InvalidDataException("HEAD_HANDS_CONFIG_ARGUMENT");
            RunFromConfig(index >= 0 ? args[index + 1] : DefaultSettings);
        }

        public static void Review() => S3HeadHandsV1Preview.Run();

        public static void RunFromConfig(string configPath)
        {
            string actualProject = Path.GetFullPath(Path.Combine(Application.dataPath, "..")).TrimEnd(Path.DirectorySeparatorChar);
            if (actualProject != Project) throw new InvalidOperationException("HEAD_HANDS_ISOLATED_PROJECT_REQUIRED");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("HEAD_HANDS_UNSAVED_SCENE");
            if (!Path.IsPathRooted(configPath)) configPath = Path.Combine(Project, configPath);
            var config = JsonUtility.FromJson<Settings>(File.ReadAllText(configPath));
            Validate(config);
            var state = new BuildState();
            Protect(state, config.sourceScene, config.sourceSceneSHA256);
            foreach (var input in config.held) Protect(state, input.sourcePrefab, input.sourceSHA256);
            // Полный preflight хешей до первого импорта/создания нового ассета.
            foreach (var input in config.headLods.Concat(config.leftLods).Concat(config.rightLods))
                Protect(state, input.source, input.sha256);
            foreach (var material in config.headMaterials.Concat(config.leftMaterials).Concat(config.rightMaterials))
                foreach (var input in new[] { material.albedo, material.normal, material.roughness, material.mask })
                    if (input != null && !string.IsNullOrEmpty(input.source)) Protect(state, input.source, input.sha256);
            EnsureFolder(Root + "/Generated/Meshes"); EnsureFolder(Root + "/Generated/Materials");
            EnsureFolder(Root + "/Generated/Held"); EnsureFolder(Root + "/Imported");
            EnsureFolder(Path.GetDirectoryName(Resource).Replace('\\', '/'));
            EnsureFolder(Path.GetDirectoryName(config.outputScene).Replace('\\', '/'));
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null || shader.name != "DevGame/HeadsHandsV1/PBR Regions") throw new InvalidOperationException("HEAD_HANDS_SHADER_MISSING");
            var headMaterials = MakeMaterials(config.headMaterials, "Head", shader, state);
            var leftMaterials = MakeMaterials(config.leftMaterials, "Left", shader, state);
            var rightMaterials = MakeMaterials(config.rightMaterials, "Right", shader, state);
            var headMeshes = new Mesh[3][];
            var leftMeshes = new Mesh[3]; var rightMeshes = new Mesh[3];
            for (int lod = 0; lod < 3; lod++)
            {
                var basis = ReadMesh(config.headLods[lod], lod, state);
                try
                {
                    RequireSlots(basis, headMaterials); RequireHead(basis);
                    headMeshes[lod] = new Mesh[8];
                    for (int style = 0; style < 8; style++)
                        headMeshes[lod][style] = SaveMesh(HairShape(basis, style), $"Head_LOD{lod}_Style{style:00}", state);
                }
                finally { Object.DestroyImmediate(basis); }
                leftMeshes[lod] = MakeArm(config.leftLods[lod], lod, "Left", leftMaterials, state);
                rightMeshes[lod] = MakeArm(config.rightLods[lod], lod, "Right", rightMaterials, state);
            }
            SaveHead(headMeshes, headMaterials, config.headLodTransitions, state);
            var scene = EditorSceneManager.OpenScene(config.sourceScene, OpenSceneMode.Single);
            var presentations = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<S2PresentationController>(true)).ToArray();
            if (presentations.Length != 1) throw new InvalidOperationException("HEAD_HANDS_EXPECT_ONE_PRESENTATION");
            var presentation = presentations[0];
            var originalHelmet = presentation.Helmet;
            if (config.helmetFit != null) presentation.Helmet = SaveFittedHelmet(originalHelmet, config.helmetFit, state);
            var fallbacks = new[] { presentation.Food, presentation.Water, presentation.Bandage, presentation.Medkit, presentation.RepairKit, presentation.Radio };
            var replaced = new HashSet<S1ItemTemplate>(HeldTemplates.Concat(Medicines));
            var retained = (presentation.HeldPrefabOverrides ?? Array.Empty<S2PresentationController.HeldPrefabOverride>())
                .Where(entry => entry == null || !replaced.Contains(entry.Template)).ToArray();
            var entries = new List<S2PresentationController.HeldPrefabOverride>(retained);
            GameObject medkit = null;
            foreach (var input in config.held)
            {
                var template = (S1ItemTemplate)Enum.Parse(typeof(S1ItemTemplate), input.template, false);
                var held = SaveHeld(input, template, leftMeshes, rightMeshes, leftMaterials, rightMaterials, config.handLodTransitions, state);
                entries.Add(new S2PresentationController.HeldPrefabOverride { Template = template, Prefab = held });
                if (template == S1ItemTemplate.Medkit) medkit = held;
            }
            foreach (var template in Medicines)
                entries.Add(new S2PresentationController.HeldPrefabOverride { Template = template, Prefab = medkit });
            presentation.HeldPrefabOverrides = entries.ToArray();
            if (!fallbacks.SequenceEqual(new[] { presentation.Food, presentation.Water, presentation.Bandage, presentation.Medkit, presentation.RepairKit, presentation.Radio }))
                throw new InvalidOperationException("HEAD_HANDS_FALLBACK_CHANGED");
            if (config.helmetFit == null && presentation.Helmet != originalHelmet) throw new InvalidOperationException("HEAD_HANDS_ORIGINAL_HELMET_CHANGED");
            VerifyProtected(state);
            EditorUtility.SetDirty(presentation);
            if (!EditorSceneManager.SaveScene(scene, config.outputScene)) throw new IOException("HEAD_HANDS_SCENE_SAVE");
            state.generated.Add(config.outputScene);
            AssetDatabase.SaveAssets();
            VerifyProtected(state);
            state.receipt.createdUtc = DateTime.UtcNow.ToString("O"); state.receipt.unityVersion = Application.unityVersion;
            state.receipt.sourceScene = config.sourceScene; state.receipt.sourceSceneSHA256 = config.sourceSceneSHA256;
            state.receipt.outputScene = config.outputScene; state.receipt.resource = Resource;
            foreach (var pair in state.protectedFiles.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                state.receipt.protectedSources.Add(new FileHash { path = pair.Key, sha256 = pair.Value });
            foreach (string path in state.generated.OrderBy(path => path, StringComparer.Ordinal))
            {
                state.receipt.generated.Add(new FileHash { path = path, sha256 = Hash(path) });
                if (File.Exists(Physical(path + ".meta"))) state.receipt.generated.Add(new FileHash { path = path + ".meta", sha256 = Hash(path + ".meta") });
            }
            string receiptPath = Root + "/Generated/IMPORT_RECEIPT.json";
            File.WriteAllText(Physical(receiptPath), JsonUtility.ToJson(state.receipt, true) + "\n");
            AssetDatabase.ImportAsset(receiptPath);
            Debug.Log("HEAD_HANDS_V1_AUTHORED " + Resource + "; " + config.outputScene + "; game review pending");
        }

        static void Validate(Settings config)
        {
            if (config == null) throw new InvalidDataException("HEAD_HANDS_CONFIG_EMPTY");
            RequireAssetPath(config.sourceScene, ".unity"); RequireOutput(config.outputScene, ".unity");
            if (config.sourceScene.StartsWith(Root + "/", StringComparison.Ordinal)) throw new InvalidDataException("HEAD_HANDS_SOURCE_SCENE_MUST_BE_EXTERNAL_TO_OUTPUT");
            RequireLods(config.headLods); RequireLods(config.leftLods); RequireLods(config.rightLods);
            RequireMaterials(config.headMaterials, true); RequireMaterials(config.leftMaterials, false); RequireMaterials(config.rightMaterials, false);
            RequireTransitions(config.headLodTransitions); RequireTransitions(config.handLodTransitions);
            if (config.helmetFit != null)
            {
                var fit = config.helmetFit; Vector3 scale = Vector(fit.scale);
                if (!Finite(fit.upOffset) || Mathf.Abs(fit.upOffset) > .20f || scale.x < .5f || scale.x > 1.5f || scale.y < .5f || scale.y > 1.5f || scale.z < .5f || scale.z > 1.5f)
                    throw new InvalidDataException("HEAD_HANDS_HELMET_FIT_RANGE");
            }
            if (config.held == null || config.held.Length != HeldTemplates.Length) throw new InvalidDataException("HEAD_HANDS_EXPECT_FIVE_HELD");
            var templates = new HashSet<S1ItemTemplate>();
            foreach (var held in config.held)
            {
                if (held == null || !Enum.TryParse<S1ItemTemplate>(held.template, false, out var template) || !HeldTemplates.Contains(template) || !templates.Add(template))
                    throw new InvalidDataException("HEAD_HANDS_HELD_TEMPLATE");
                RequireAssetPath(held.sourcePrefab, ".prefab");
                if (held.sourcePrefab.StartsWith(Root + "/", StringComparison.Ordinal)) throw new InvalidDataException("HEAD_HANDS_GENERATED_CANNOT_BE_SOURCE");
                RequirePose(held.leftPose); RequirePose(held.rightPose);
            }
        }
        static void RequireLods(MeshInput[] inputs)
        {
            if (inputs == null || inputs.Length != 3 || inputs.Any(input => input == null || string.IsNullOrEmpty(input.source) || !input.source.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("HEAD_HANDS_EXPECT_THREE_FBX_LODS");
        }
        static void RequireMaterials(PbrInput[] inputs, bool requireMask)
        {
            if (inputs == null || inputs.Length == 0) throw new InvalidDataException("HEAD_HANDS_MATERIALS_EMPTY");
            foreach (var input in inputs)
            {
                if (input == null || !Finite(input.normalScale) || input.normalScale < 0 || input.normalScale > 2 || !Finite(input.roughnessScale) || input.roughnessScale < 0 || input.roughnessScale > 1)
                    throw new InvalidDataException("HEAD_HANDS_PBR_SETTINGS");
                bool textured = input.albedo != null && !string.IsNullOrEmpty(input.albedo.source);
                if (textured && (input.normal == null || string.IsNullOrEmpty(input.normal.source) || input.roughness == null || string.IsNullOrEmpty(input.roughness.source) || requireMask && (input.mask == null || string.IsNullOrEmpty(input.mask.source))))
                    throw new InvalidDataException("HEAD_HANDS_PBR_MAPS_OR_MASK");
                if (!textured && input.baseColor == null) throw new InvalidDataException("HEAD_HANDS_MATERIAL_REQUIRES_TEXTURE_OR_BASE_COLOR");
                if (input.baseColor != null) ColorValue(input.baseColor);
            }
        }
        static void RequireTransitions(float[] values)
        {
            if (values == null || values.Length != 3 || values.Any(value => !Finite(value) || value < 0 || value >= 1) || values[0] <= values[1] || values[1] <= values[2])
                throw new InvalidDataException("HEAD_HANDS_LOD_TRANSITIONS");
        }
        static void RequirePose(Pose pose)
        {
            if (pose == null) throw new InvalidDataException("HEAD_HANDS_POSE_MISSING");
            Vector(pose.position); Vector(pose.euler);
            var scale = Vector(pose.scale);
            if (scale.x <= 0 || scale.y <= 0 || scale.z <= 0) throw new InvalidDataException("HEAD_HANDS_POSE_SCALE");
        }
        static Vector3 Vector(float[] values)
        {
            if (values == null || values.Length != 3 || values.Any(value => !Finite(value))) throw new InvalidDataException("HEAD_HANDS_VECTOR");
            return new Vector3(values[0], values[1], values[2]);
        }
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static Color ColorValue(float[] values)
        {
            if (values == null || (values.Length != 3 && values.Length != 4) || values.Any(value => !Finite(value) || value < 0)) throw new InvalidDataException("HEAD_HANDS_COLOR");
            return new Color(values[0], values[1], values[2], values.Length == 4 ? values[3] : 1);
        }
        static void RequireAssetPath(string path, string extension)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) || !path.EndsWith(extension, StringComparison.Ordinal) || path.Contains("..") || path.Contains('\\'))
                throw new InvalidDataException("HEAD_HANDS_ASSET_PATH " + path);
        }
        static void RequireOutput(string path, string extension)
        {
            RequireAssetPath(path, extension);
            if (!path.StartsWith(Root + "/", StringComparison.Ordinal)) throw new InvalidDataException("HEAD_HANDS_OUTPUT_SCOPE " + path);
        }
        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/'); EnsureFolder(parent);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(path)))) throw new IOException("HEAD_HANDS_CREATE_FOLDER " + path);
        }
        static string Hash(string path)
        {
            using var sha = SHA256.Create();
            using var stream = File.OpenRead(Physical(path));
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
        static string Physical(string path) => path.StartsWith("Assets/", StringComparison.Ordinal) ? Path.Combine(Project, path) : Path.GetFullPath(path);
        static void Protect(BuildState state, string path, string expected)
        {
            if (string.IsNullOrWhiteSpace(expected) || expected.Length != 64 || !expected.All(Uri.IsHexDigit) || Hash(path) != expected.ToLowerInvariant())
                throw new InvalidDataException("HEAD_HANDS_SOURCE_HASH " + path);
            state.protectedFiles[path] = expected.ToLowerInvariant();
            if (path.StartsWith("Assets/", StringComparison.Ordinal) && File.Exists(Physical(path + ".meta"))) state.protectedFiles[path + ".meta"] = Hash(path + ".meta");
        }
        static void VerifyProtected(BuildState state)
        {
            foreach (var pair in state.protectedFiles)
                if (Hash(pair.Key) != pair.Value) throw new InvalidOperationException("HEAD_HANDS_SOURCE_CHANGED " + pair.Key);
        }
        static string CopyInput(string source, string expected, string role, BuildState state)
        {
            string key = role + ":" + expected.ToLowerInvariant();
            if (state.imports.TryGetValue(key, out string existing)) return existing;
            string name = Path.GetFileName(source);
            name = new string(name.Select(character => char.IsLetterOrDigit(character) || character == '.' || character == '-' || character == '_' ? character : '_').ToArray());
            string target = Root + "/Imported/" + role + "_" + expected.Substring(0, 12).ToLowerInvariant() + "_" + name;
            if (!File.Exists(Physical(target)) || Hash(target) != expected.ToLowerInvariant()) File.Copy(Physical(source), Physical(target), true);
            AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport);
            state.imports.Add(key, target); state.generated.Add(target);
            return target;
        }
        static string ImportModel(MeshInput input, BuildState state)
        {
            string path = CopyInput(input.source, input.sha256, "model", state);
            string key = "configured:" + path;
            if (state.imports.ContainsKey(key)) return path;
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) throw new InvalidDataException("HEAD_HANDS_MODEL_IMPORTER " + path);
            importer.globalScale = 1; importer.useFileScale = true; importer.isReadable = true;
            importer.importAnimation = false; importer.animationType = ModelImporterAnimationType.None;
            importer.importBlendShapes = false; importer.importCameras = false; importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.SaveAndReimport(); state.imports[key] = path;
            return path;
        }
        static Texture2D ImportTexture(FileInput input, string role, BuildState state)
        {
            if (input == null || string.IsNullOrEmpty(input.source)) return null;
            string path = CopyInput(input.source, input.sha256, role, state);
            string key = "configured:" + path;
            if (!state.imports.ContainsKey(key))
            {
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) throw new InvalidDataException("HEAD_HANDS_TEXTURE_IMPORTER " + path);
                importer.textureType = role == "normal" ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.sRGBTexture = role == "albedo"; importer.mipmapEnabled = true; importer.isReadable = false;
                // Сохраняем плотность лица в исходном 4k atlas; maxTextureSize не увеличивает меньшие источники.
                importer.maxTextureSize = role == "roughness" ? 2048 : 4096;
                importer.textureCompression = role == "mask" ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
                importer.filterMode = FilterMode.Trilinear; importer.wrapMode = TextureWrapMode.Repeat;
                importer.SaveAndReimport(); state.imports[key] = path;
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path) ?? throw new InvalidOperationException("HEAD_HANDS_TEXTURE_MISSING " + path);
        }
        static Material[] MakeMaterials(PbrInput[] inputs, string label, Shader shader, BuildState state)
        {
            var materials = new Material[inputs.Length];
            for (int slot = 0; slot < inputs.Length; slot++)
            {
                var input = inputs[slot]; string path = Root + $"/Generated/Materials/{label}_{slot:00}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    if (File.Exists(Physical(path))) throw new IOException("HEAD_HANDS_MATERIAL_PATH_OCCUPIED " + path);
                    material = new Material(shader); AssetDatabase.CreateAsset(material, path);
                }
                material.shader = shader; material.name = string.IsNullOrEmpty(input.name) ? label + " PBR " + slot : input.name;
                material.SetTexture("_MainTex", ImportTexture(input.albedo, "albedo", state));
                material.SetTexture("_BumpMap", ImportTexture(input.normal, "normal", state));
                material.SetTexture("_RoughnessMap", ImportTexture(input.roughness, "roughness", state));
                material.SetColor("_Color", input.baseColor != null ? ColorValue(input.baseColor) : Color.white);
                var mask = ImportTexture(input.mask, "mask", state);
                material.SetTexture("_RegionMask", mask != null ? mask : Texture2D.blackTexture);
                material.SetFloat("_NormalScale", input.normalScale); material.SetFloat("_RoughnessScale", input.roughnessScale);
                material.SetColor("_SkinTint", Color.white); material.SetColor("_HairTint", Color.white);
                EditorUtility.SetDirty(material); materials[slot] = material; state.generated.Add(path);
            }
            return materials;
        }
        static Mesh ReadMesh(MeshInput input, int lod, BuildState state)
        {
            string path = ImportModel(input, state);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new InvalidOperationException("HEAD_HANDS_FBX_MISSING " + path);
            var candidates = model.GetComponentsInChildren<MeshFilter>(true).Where(filter => filter.sharedMesh != null).ToArray();
            if (!string.IsNullOrEmpty(input.meshName))
                candidates = candidates.Where(filter => filter.name == input.meshName || filter.sharedMesh.name == input.meshName).ToArray();
            else if (candidates.Length != 1)
                candidates = candidates.Where(filter => filter.name.EndsWith("_LOD" + lod, StringComparison.OrdinalIgnoreCase) || filter.sharedMesh.name.EndsWith("_LOD" + lod, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (candidates.Length != 1) throw new InvalidDataException("HEAD_HANDS_EXPECT_ONE_STATIC_MESH " + path + " selector=" + input.meshName + " lod=" + lod);
            var selectedFilter = candidates[0]; var source = selectedFilter.sharedMesh;
            if (!source.isReadable || source.vertexCount < 3 || source.uv.Length != source.vertexCount || source.normals.Length != source.vertexCount)
                throw new InvalidDataException("HEAD_HANDS_MESH_DATA " + path);
            var mesh = Object.Instantiate(source);
            // FBX-root conversion is included: every generated mesh stores metres in an identity transform.
            Matrix4x4 importedMatrix = selectedFilter.transform.localToWorldMatrix;
            Matrix4x4 matrix = input.reflectX ? Matrix4x4.Scale(new Vector3(-1, 1, 1)) * importedMatrix : importedMatrix;
            Matrix4x4 normalMatrix = matrix.inverse.transpose;
            var vertices = source.vertices; var normals = source.normals; var tangents = source.tangents;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = matrix.MultiplyPoint3x4(vertices[i]); normals[i] = normalMatrix.MultiplyVector(normals[i]).normalized;
                if (!Finite(vertices[i].x) || !Finite(vertices[i].y) || !Finite(vertices[i].z)) throw new InvalidDataException("HEAD_HANDS_NONFINITE_MESH");
                if (tangents.Length == vertices.Length)
                {
                    var tangent = matrix.MultiplyVector(new Vector3(tangents[i].x, tangents[i].y, tangents[i].z)).normalized;
                    tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, tangents[i].w * (matrix.determinant < 0 ? -1 : 1));
                }
            }
            mesh.vertices = vertices; mesh.normals = normals;
            if (tangents.Length == vertices.Length) mesh.tangents = tangents; else mesh.RecalculateTangents();
            if (matrix.determinant < 0)
                for (int slot = 0; slot < mesh.subMeshCount; slot++)
                {
                    var triangles = mesh.GetTriangles(slot);
                    for (int i = 0; i < triangles.Length; i += 3) { int swap = triangles[i]; triangles[i] = triangles[i + 1]; triangles[i + 1] = swap; }
                    mesh.SetTriangles(triangles, slot, false);
                }
            mesh.RecalculateBounds();
            state.receipt.meshImports.Add(new MeshImportReceipt { source = input.source, sourceSHA256 = input.sha256, meshName = input.meshName, importedAsset = path, lod = lod, trianglesPerSubmesh = Enumerable.Range(0, mesh.subMeshCount).Select(slot => (int)mesh.GetIndexCount(slot) / 3).ToArray(), reflectX = input.reflectX, importedMatrixDeterminant = importedMatrix.determinant, bakedMatrixDeterminant = matrix.determinant, boundsCenter = mesh.bounds.center, boundsSize = mesh.bounds.size });
            return mesh;
        }
        static void RequireSlots(Mesh mesh, Material[] materials)
        {
            if (mesh.subMeshCount != materials.Length) throw new InvalidDataException("HEAD_HANDS_MATERIAL_SLOT_COUNT " + mesh.name + " mesh=" + mesh.subMeshCount + " materials=" + materials.Length);
            for (int slot = 0; slot < mesh.subMeshCount; slot++)
                if (mesh.GetTopology(slot) != MeshTopology.Triangles || mesh.GetIndexCount(slot) == 0) throw new InvalidDataException("HEAD_HANDS_TRIANGLE_SUBMESH");
        }
        static void RequireHead(Mesh mesh)
        {
            if (mesh.bounds.size.y < .18f || mesh.bounds.size.y > .36f || mesh.bounds.min.y < -.10f || mesh.bounds.max.y > .40f || Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.z) > .40f)
                throw new InvalidDataException("HEAD_HANDS_HEAD_METRES " + mesh.bounds);
            var colors = mesh.colors32;
            if (colors.Length != mesh.vertexCount || !colors.Any(color => color.r > 0) || !colors.Any(color => color.r == 0))
                throw new InvalidDataException("HEAD_HANDS_CONSERVATIVE_SCALP_VERTEX_MASK_REQUIRED");
        }
        static Mesh HairShape(Mesh basis, int style)
        {
            var mesh = Object.Instantiate(basis);
            if (style == 0) return mesh;
            var vertices = basis.vertices; var colors = basis.colors32; var normals = basis.normals; var tangents = basis.tangents;
            Vector3 center = basis.bounds.center;
            for (int i = 0; i < vertices.Length; i++)
            {
                float mask = colors[i].r / 255f;
                if (mask <= 0) continue;
                Vector3 vertex = vertices[i];
                float top = Mathf.InverseLerp(basis.bounds.min.y, basis.bounds.max.y, vertex.y);
                var radial = new Vector3(vertex.x - center.x, 0, vertex.z - center.z).normalized;
                Vector3 delta;
                switch (style)
                {
                    case 1: delta = -normals[i] * .0035f; break;
                    case 2: delta = Vector3.up * (.011f * top) + radial * .002f; break;
                    case 3: delta = new Vector3(.007f * top, .006f * top, 0); break;
                    case 4: delta = new Vector3(0, .008f * top, -.010f * top); break;
                    case 5: delta = -radial * (.006f * (1 - top)) + Vector3.up * (.007f * top); break;
                    case 6: delta = Vector3.up * (.006f * Mathf.Sin(vertex.x * 65 + vertex.z * 28)) + radial * .003f; break;
                    default: delta = new Vector3(-.006f * top, .004f * top, .006f * top); break;
                }
                delta = Vector3.ClampMagnitude(delta * Mathf.SmoothStep(0, 1, mask), .02f);
                vertices[i] += delta;
            }
            mesh.vertices = vertices; mesh.RecalculateNormals(); mesh.RecalculateTangents();
            // Исходная normal-map основа лица, глаз и зубов остаётся точной вне scalp mask.
            var changedNormals = mesh.normals; var changedTangents = mesh.tangents;
            for (int i = 0; i < vertices.Length; i++) if (colors[i].r == 0)
            {
                changedNormals[i] = normals[i];
                if (tangents.Length == vertices.Length) changedTangents[i] = tangents[i];
            }
            mesh.normals = changedNormals; mesh.tangents = changedTangents; mesh.RecalculateBounds();
            return mesh;
        }
        static Mesh SaveMesh(Mesh mesh, string name, BuildState state)
        {
            mesh.name = name; string path = Root + "/Generated/Meshes/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing); EditorUtility.SetDirty(existing); Object.DestroyImmediate(mesh); mesh = existing;
            }
            else
            {
                if (File.Exists(Physical(path))) throw new IOException("HEAD_HANDS_MESH_PATH_OCCUPIED " + path);
                AssetDatabase.CreateAsset(mesh, path);
            }
            state.generated.Add(path);
            state.receipt.meshes.Add(new MeshReceipt { asset = path, vertices = mesh.vertexCount, triangles = mesh.triangles.Length / 3, materialSlots = mesh.subMeshCount, boundsCenter = mesh.bounds.center, boundsSize = mesh.bounds.size });
            return mesh;
        }
        static Mesh MakeArm(MeshInput input, int lod, string side, Material[] materials, BuildState state)
        {
            var mesh = ReadMesh(input, lod, state);
            try
            {
                RequireSlots(mesh, materials);
                float extent = Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.y, mesh.bounds.size.z);
                if (extent < .10f || extent > 1.5f) throw new InvalidDataException("HEAD_HANDS_ARM_METRES " + mesh.bounds);
                var saved = SaveMesh(mesh, side + "_LOD" + lod, state); mesh = null; return saved;
            }
            finally { if (mesh != null) Object.DestroyImmediate(mesh); }
        }
        static MeshRenderer MakeRenderer(Transform parent, string name, Mesh mesh, Material[] materials, int layer, bool fp)
        {
            var node = new GameObject(name) { layer = layer }; node.transform.SetParent(parent, false);
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>(); renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = fp ? ShadowCastingMode.Off : ShadowCastingMode.On;
            renderer.receiveShadows = true; return renderer;
        }
        static void SetLods(GameObject root, Renderer[] renderers, float[] transitions, IEnumerable<Mesh> allMeshes)
        {
            var group = root.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.None;
            group.SetLODs(Enumerable.Range(0, 3).Select(index => new LOD(transitions[index], new[] { renderers[index] })).ToArray());
            var bounds = allMeshes.First().bounds;
            foreach (var mesh in allMeshes.Skip(1)) bounds.Encapsulate(mesh.bounds);
            group.localReferencePoint = bounds.center; group.size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        }
        static void SaveHead(Mesh[][] meshes, Material[] materials, float[] transitions, BuildState state)
        {
            var root = new GameObject("Male textured head");
            try
            {
                var visuals = new TexturedAvatarHead.LodVisual[3]; var renderers = new Renderer[3];
                for (int lod = 0; lod < 3; lod++)
                {
                    var renderer = MakeRenderer(root.transform, "Head_LOD" + lod, meshes[lod][0], materials, 0, false);
                    visuals[lod] = new TexturedAvatarHead.LodVisual { Filter = renderer.GetComponent<MeshFilter>(), Renderer = renderer, HairShapes = meshes[lod] };
                    renderers[lod] = renderer;
                }
                SetLods(root, renderers, transitions, meshes.SelectMany(lod => lod));
                var head = root.AddComponent<TexturedAvatarHead>(); head.SetVisuals(visuals);
                if (!head.IsReady) throw new InvalidOperationException("HEAD_HANDS_HEAD_COMPONENT_NOT_READY");
                if (PrefabUtility.SaveAsPrefabAsset(root, Resource) == null) throw new IOException("HEAD_HANDS_RESOURCE_SAVE");
                state.generated.Add(Resource);
            }
            finally { Object.DestroyImmediate(root); }
        }
        static GameObject SaveHeld(HeldInput input, S1ItemTemplate template, Mesh[] left, Mesh[] right, Material[] leftMaterials, Material[] rightMaterials, float[] transitions, BuildState state)
        {
            string target = Root + "/Generated/Held/Held" + template + ".prefab";
            var root = PrefabUtility.LoadPrefabContents(input.sourcePrefab);
            try
            {
                var motion = root.GetComponent<S2UsePresentation>();
                if (motion == null || motion.ItemRoot == null || motion.LeftArm == null || motion.RightArm == null ||
                    motion.ItemRoot.parent != root.transform || motion.LeftArm.parent != root.transform || motion.RightArm.parent != root.transform ||
                    motion.LeftArm == motion.RightArm || motion.ItemRoot == motion.LeftArm || motion.ItemRoot == motion.RightArm)
                    throw new InvalidOperationException("HEAD_HANDS_HELD_MOTION_CONTRACT " + input.sourcePrefab);
                var expectedPose = template == S1ItemTemplate.Food ? S2UsePresentation.UsePose.Eat : template == S1ItemTemplate.Water ? S2UsePresentation.UsePose.Drink : template == S1ItemTemplate.Bandage ? S2UsePresentation.UsePose.Wrap : template == S1ItemTemplate.RepairKit ? S2UsePresentation.UsePose.Repair : S2UsePresentation.UsePose.Treat;
                if (motion.Pose != expectedPose) throw new InvalidOperationException("HEAD_HANDS_HELD_POSE_CHANGED");
                var originalItem = motion.ItemRoot; var originalLeft = motion.LeftArm; var originalRight = motion.RightArm;
                var itemAnchor = CapturePose(originalItem); var leftAnchor = CapturePose(originalLeft); var rightAnchor = CapturePose(originalRight);
                int disabled = 0;
                // Все старые arm LOD, включая соседние renderer: предмет живёт строго внутри ItemRoot.
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                    if (renderer.transform != motion.ItemRoot && !renderer.transform.IsChildOf(motion.ItemRoot)) { renderer.enabled = false; disabled++; }
                if (disabled < 2) throw new InvalidOperationException("HEAD_HANDS_LEGACY_ARMS_NOT_FOUND");
                foreach (var group in root.GetComponentsInChildren<LODGroup>(true))
                    if (group.GetLODs().SelectMany(lod => lod.renderers).Any(renderer => renderer != null && renderer.transform != motion.ItemRoot && !renderer.transform.IsChildOf(motion.ItemRoot))) group.enabled = false;
                AddArm(motion.LeftArm, "Real left hand", left, leftMaterials, input.leftPose, transitions);
                AddArm(motion.RightArm, "Real right hand", right, rightMaterials, input.rightPose, transitions);
                motion.LeftArmFollowsItem = input.leftPose.followItem;
                motion.RightArmFollowsItem = input.rightPose.followItem;
                // Anchors, ItemRoot, root TRS и S2UsePresentation references не менялись.
                if (motion.ItemRoot != originalItem || motion.LeftArm != originalLeft || motion.RightArm != originalRight ||
                    !SamePose(itemAnchor, originalItem) || !SamePose(leftAnchor, originalLeft) || !SamePose(rightAnchor, originalRight))
                    throw new InvalidOperationException("HEAD_HANDS_MOTION_ANCHORS_CHANGED");
                if (PrefabUtility.SaveAsPrefabAsset(root, target) == null) throw new IOException("HEAD_HANDS_HELD_SAVE");
                state.receipt.held.Add(new HeldReceipt { template = template.ToString(), source = input.sourcePrefab, target = target, pose = motion.Pose.ToString(), disabledLegacyArmRenderers = disabled, leftPose = input.leftPose, rightPose = input.rightPose, itemAnchor = itemAnchor, leftAnchor = leftAnchor, rightAnchor = rightAnchor });
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            state.generated.Add(target);
            return AssetDatabase.LoadAssetAtPath<GameObject>(target) ?? throw new InvalidOperationException("HEAD_HANDS_GENERATED_HELD_MISSING");
        }
        static GameObject SaveFittedHelmet(GameObject template, HelmetFit fit, BuildState state)
        {
            if (template == null) throw new InvalidOperationException("HEAD_HANDS_ORIGINAL_HELMET_MISSING");
            string source = AssetDatabase.GetAssetPath(template);
            RequireAssetPath(source, ".prefab");
            if (source.StartsWith(Root + "/", StringComparison.Ordinal)) throw new InvalidOperationException("HEAD_HANDS_FITTED_HELMET_CANNOT_BE_SOURCE");
            string sourceHash = Hash(source); Protect(state, source, sourceHash);
            string target = Root + "/Generated/Equipment/FittedHelmet.prefab";
            EnsureFolder(Root + "/Generated/Equipment");
            var root = new GameObject("FittedHelmet") { layer = template.layer };
            try
            {
                // Новый identity wrapper; исходный template остаётся вложенным prefab без Apply/Save.
                var child = (GameObject)PrefabUtility.InstantiatePrefab(template, root.transform);
                child.transform.localPosition += Vector3.up * fit.upOffset;
                child.transform.localScale = Vector3.Scale(child.transform.localScale, Vector(fit.scale));
                var bounds = S2RenderClone.Bounds(root);
                if (PrefabUtility.SaveAsPrefabAsset(root, target) == null) throw new IOException("HEAD_HANDS_FITTED_HELMET_SAVE");
                state.receipt.helmetFit = new HelmetFitReceipt { originalTemplate = source, originalSHA256 = sourceHash, fittedTemplate = target, upOffset = fit.upOffset, scale = Vector(fit.scale), prefabBoundsCenter = bounds.center, prefabBoundsSize = bounds.size };
            }
            finally { Object.DestroyImmediate(root); }
            state.generated.Add(target);
            return AssetDatabase.LoadAssetAtPath<GameObject>(target) ?? throw new InvalidOperationException("HEAD_HANDS_FITTED_HELMET_MISSING");
        }
        static void AddArm(Transform anchor, string name, Mesh[] meshes, Material[] materials, Pose pose, float[] transitions)
        {
            var root = new GameObject(name) { layer = anchor.gameObject.layer }; root.transform.SetParent(anchor, false);
            root.transform.localPosition = Vector(pose.position); root.transform.localRotation = Quaternion.Euler(Vector(pose.euler)); root.transform.localScale = Vector(pose.scale);
            var renderers = new Renderer[3];
            for (int lod = 0; lod < 3; lod++) renderers[lod] = MakeRenderer(root.transform, "LOD" + lod, meshes[lod], materials, root.layer, true);
            SetLods(root, renderers, transitions, meshes);
            root.SetActive(pose.visible);
        }
        static Pose CapturePose(Transform node)
        {
            Vector3 position = node.localPosition, euler = node.localEulerAngles, scale = node.localScale;
            return new Pose { position = new[] { position.x, position.y, position.z }, euler = new[] { euler.x, euler.y, euler.z }, scale = new[] { scale.x, scale.y, scale.z }, visible = node.gameObject.activeSelf };
        }
        static bool SamePose(Pose pose, Transform node) => Vector(pose.position) == node.localPosition && Vector(pose.scale) == node.localScale && Quaternion.Angle(Quaternion.Euler(Vector(pose.euler)), node.localRotation) < .001f && pose.visible == node.gameObject.activeSelf;
    }
}
