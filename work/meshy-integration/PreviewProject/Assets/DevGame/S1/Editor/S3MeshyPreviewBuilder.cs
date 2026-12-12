using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DevGame.S1.Content;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    // Только изолированная копия проекта. Не использует frozen ItemsV2 importer.
    public static class S3MeshyPreviewBuilder
    {
        const string Root = "Assets/DevGame/S3/Content/Meshy/";
        const string ManifestPath = Root + "UNITY_IMPORT.json";
        const string DoubleShader = Root + "Shaders/MeshyDoubleSidedStandard.shader";
        const string ActiveProject = "/Users/vokinsilok/DevGame/apps/unity/DevGame";
        const string VisualScene = "Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity";
        public const string ScenePath = "Assets/DevGame/S3/Scenes/S3_Meshy.unity";

        [Serializable] sealed class Isolation { public string projectPath; public bool previewOnly; }
        [Serializable] sealed class Manifest
        {
            public int schemaVersion;
            public string sourceScene, evidencePath;
            public bool wireRifle;
            public Item[] items;
            public Item stashVisual;
        }
        [Serializable] sealed class Item
        {
            public string templateName, assetId, fbx, fbxSHA256, sourceLengthAxis;
            public string heldOverridePrefab;
            public float importScale = 1, expectedLengthMeters;
            public float[] geometryPosition, geometryEuler, geometryScale;
            public float[] heldPosition, heldEuler, heldScale, iconViewEuler;
            public bool poseVerified, taskIdVerified, taskLicenseVerified;
            public bool visualOnly;
            public MaterialSpec[] materials;
        }
        [Serializable] sealed class MaterialSpec
        {
            public string exportedMaterialName, stagedMaterial;
            public string baseColor, normal, metallicSmoothness, ao;
            public string baseColorSHA256, normalSHA256, metallicSmoothnessSHA256, aoSHA256;
            public bool doubleSided;
            public int baseColorLimit = 4096, normalLimit = 2048, dataLimit = 2048;
        }
        [Serializable] sealed class ItemEvidence
        {
            public string templateName, assetId, fbxSHA256, visualPrefab, worldPrefab, icon, heldPrefab, blocker;
            public string runtimeIcon, runtimeIconMetaSHA256;
            public bool runtimeIconMetaUnchanged;
            public float actualLengthMeters, actualLengthAfterPoseMeters;
            public int[] triangles;
            public bool poseVerified, taskIdVerified, taskLicenseVerified;
        }
        [Serializable] sealed class Evidence
        {
            public string createdUtc, unityVersion, manifestSHA256, sourceScene, sourceSceneSHA256, scene;
            public bool authorSceneUnchanged, inGameVerified, ownerAccepted;
            public ItemEvidence[] items;
        }
        [Serializable] sealed class BuildEvidence
        {
            public string createdUtc, unityVersion, scene, sceneSHA256, path, executableSHA256;
            public string product = "DevGameS3", version = S1Game.Version, role = "client", protocol = "s1-v1";
            public long bytes;
            public bool inGameVerified, ownerAccepted;
        }
        [Serializable] sealed class IconEvidence
        {
            public string assetId;
            public Vector3 boundsCenter, boundsSize, cameraPosition, cameraEuler;
            public float orthographicSize, aspect;
            public float[] projectionMatrix;
            public Vector2 projectedPixelMin, projectedPixelMax;
            public int width = 512, height = 512;
        }

        public static void PrepareFinal()
        {
            Prepare();
            S3MeshyPoseFit.Run();
            S3MeshySceneContractAudit.Run();
        }

        public static void BuildFinalMac()
        {
            S3MeshyPoseFit.Run();
            S3MeshySceneContractAudit.Run();
            BuildMac();
        }

        public static void ReimportMedkitR4()
        {
            GuardCopy();
            var input = JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath)); Validate(input);
            var item = input.items.Single(i => i.templateName == "Medkit");
            string sourceHash = Hash(input.sourceScene);
            var preview = EditorSceneManager.NewPreviewScene(); ItemEvidence result;
            try
            {
                var materials = item.materials.ToDictionary(m => m.exportedMaterialName, m => Material(item, m), StringComparer.Ordinal);
                ConfigureModel(item, materials); result = BuildVisual(item, materials, preview); ReplaceRuntimeIcon(result);
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
            S3MeshyMedkitHeldBuilder.Run();
            S3MeshySceneContractAudit.Run();
            if (Hash(input.sourceScene) != sourceHash) throw new InvalidOperationException("MESHY_AUTHOR_SCENE_CHANGED");
            var report = new Evidence { createdUtc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion,
                manifestSHA256 = Hash(ManifestPath), sourceScene = input.sourceScene, sourceSceneSHA256 = sourceHash,
                scene = ScenePath, authorSceneUnchanged = true, items = new[] { result } };
            File.WriteAllText(input.evidencePath, JsonUtility.ToJson(report, true) + "\n");
            File.Copy("MeshyPreviewEvidence/MEDKIT_HELD_RESULT.json", "MeshyPreviewEvidence/MEDKIT_HELD_RESULT-r4.json", true);
            File.Copy("MeshyPreviewEvidence/SCENE_CONTRACT.json", "MeshyPreviewEvidence/SCENE_CONTRACT-r4.json", true);
            AssetDatabase.SaveAssets(); Debug.Log("MESHY_MEDKIT_R4_IMPORTED_ICON_REVIEW_BEFORE_BUILD");
        }

        public static void ImportS3BAndInspect(){ImportS3BStatic("MESHY_S3B_STATIC_IMPORT.json","STATIC_IMPORT.json",true);}
        public static void FinalizeLateSourcePacket(){ImportS3BStatic("MESHY_S3B_LATE_STATIC_IMPORT.json","LATE_FIELD_STATIC_IMPORT.json",false);S3BSubsetCompactor.Run();S3BPresentationBuilder.AddLateDisplay();S3BContacts.SceneCounterAndContract();}
        static void ImportS3BStatic(string inputPath,string reportName,bool inspect)
        {
            GuardCopy();
            var input = JsonUtility.FromJson<Manifest>(File.ReadAllText(inputPath));
            var preview = EditorSceneManager.NewPreviewScene(); var results = new List<ItemEvidence>();
            try { foreach (var item in input.items)
            {
                if (!item.assetId.StartsWith("S3B/", StringComparison.Ordinal) || !Owned(item.fbx) || Hash(item.fbx) != item.fbxSHA256) throw new InvalidDataException("S3B_INPUT_HASH");
                foreach (var material in item.materials)
                {
                    var paths = new[] { material.baseColor, material.normal, material.metallicSmoothness, material.ao };
                    var hashes = new[] { material.baseColorSHA256, material.normalSHA256, material.metallicSmoothnessSHA256, material.aoSHA256 };
                    for (int i=0;i<paths.Length;i++) if (!Owned(paths[i]) || Hash(paths[i]) != hashes[i]) throw new InvalidDataException("S3B_MAP_HASH");
                }
                Directory.CreateDirectory(Output(item)+"/Materials"); Directory.CreateDirectory(Output(item)+"/Prefabs"); Directory.CreateDirectory(Output(item)+"/Icons"); AssetDatabase.Refresh();
                var materials = item.materials.ToDictionary(m => m.exportedMaterialName, m => Material(item,m), StringComparer.Ordinal); ConfigureModel(item,materials);
                if (item.templateName == "Torso" || item.templateName == "Pants" || item.templateName == "Boots") { var importer=(ModelImporter)AssetImporter.GetAtPath(item.fbx); importer.isReadable=true; importer.SaveAndReimport(); }
                results.Add(BuildVisual(item,materials,preview));
            } } finally { EditorSceneManager.ClosePreviewScene(preview); }
            Directory.CreateDirectory("MeshyPreviewEvidence/S3B"); File.WriteAllText("MeshyPreviewEvidence/S3B/"+reportName, JsonUtility.ToJson(new Evidence { createdUtc=DateTime.UtcNow.ToString("O"), unityVersion=Application.unityVersion, items=results.ToArray() },true)+"\n");
            AssetDatabase.SaveAssets(); if(inspect){S3BPresentationBuilder.InspectBindSource(); S3BPresentationBuilder.BuildIcons();}
            Debug.Log("S3B_STATIC_IMPORT_AND_BIND_INSPECTION_DONE_NO_BUILD");
        }
        public static void ImportSafePMKAndContacts()
        {
            GuardCopy();var item=JsonUtility.FromJson<Manifest>(File.ReadAllText("MESHY_S3B_PMK4_STATIC.json")).items.Single();
            if(!Owned(item.fbx)||Hash(item.fbx)!=item.fbxSHA256||item.assetId!="S3B/pmk4-safe-v3")throw new InvalidDataException("S3B_PMK_SAFE_SOURCE");
            Directory.CreateDirectory(Output(item)+"/Materials");Directory.CreateDirectory(Output(item)+"/Prefabs");Directory.CreateDirectory(Output(item)+"/Icons");AssetDatabase.Refresh();
            var body=Material(item,item.materials.Single());var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/DevGame/S3/Content/Meshy/S3B/Shaders/S3BClearVisor.shader");if(shader==null)throw new InvalidOperationException("S3B_VISOR_SHADER");
            string glassPath=Output(item)+"/Materials/PMK4_ClearVisor_M1.mat";var glass=AssetDatabase.LoadAssetAtPath<Material>(glassPath);
            if(glass==null){glass=new Material(shader);AssetDatabase.CreateAsset(glass,glassPath);}glass.shader=shader;glass.color=new Color(.32f,.42f,.45f,.12f);glass.SetFloat("_Metallic",0);glass.SetFloat("_Glossiness",.925f);glass.SetFloat("_Mode",3);glass.SetInt("_SrcBlend",1);glass.SetInt("_DstBlend",10);glass.SetInt("_ZWrite",0);glass.renderQueue=3000;glass.EnableKeyword("_ALPHAPREMULTIPLY_ON");glass.DisableKeyword("_ALPHATEST_ON");glass.DisableKeyword("_ALPHABLEND_ON");EditorUtility.SetDirty(glass);
            var materials=new Dictionary<string,Material>{{"PMK4_RubberBody_M0",body},{"PMK4_ClearVisor_M1",glass}};ConfigureModel(item,materials);var preview=EditorSceneManager.NewPreviewScene();
            try
            {
                var root=new GameObject("PMK4 static display");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,preview);
                var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(item.fbx),root.transform);PrefabUtility.UnpackPrefabInstance(model,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
                foreach(var auto in model.GetComponentsInChildren<LODGroup>(true))UnityEngine.Object.DestroyImmediate(auto);var renderers=model.GetComponentsInChildren<Renderer>(true);
                if(renderers.Length!=1||renderers[0].sharedMaterials.Length!=2)throw new InvalidOperationException("S3B_PMK_SAFE_MESH_CONTRACT");var mesh=renderers[0].GetComponent<MeshFilter>().sharedMesh;long count=0;for(int sub=0;sub<mesh.subMeshCount;sub++)count+=(long)mesh.GetIndexCount(sub)/3;// Этот exactSHA Unity6000.3.27f1 триангулирует в17790; Blender round-trip сообщил17785. Оба числа сохраняем.
                if(count!=17790)throw new InvalidOperationException("S3B_PMK_SAFE_UNITY_TRIANGLES "+count);
                for(int sub=0;sub<mesh.subMeshCount;sub++)Debug.Log("S3B_PMK_SAFE_SUBMESH "+sub+" topology="+mesh.GetTopology(sub)+" triangles="+mesh.GetIndexCount(sub)/3);
                var bounds=BoundsOf(renderers);if((bounds.size-new Vector3(.2505866f,.2681613f,.3201976f)).magnitude>.005f)throw new InvalidOperationException("S3B_PMK_SAFE_UNITS "+bounds.size);
                var group=root.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(.025f,renderers)});group.RecalculateBounds();SavePrefab(root,Output(item)+"/Prefabs/Visual.prefab");
                RenderIcon(root,item,renderers.ToList(),group,preview,Output(item)+"/Icons/PMK4.png");
            }finally{EditorSceneManager.ClosePreviewScene(preview);}AssetDatabase.SaveAssets();S3BContacts.Run();Debug.Log("S3B_SAFE_PMK_SINGLE_LOD_AND_CONTACTS_DONE_NO_BUILD");
        }

        [MenuItem("DevGame/S3/Meshy/Build isolated Mac preview")]
        public static void BuildMac()
        {
            GuardCopy();
            string path = Environment.GetEnvironmentVariable("MESHY_BUILD_PATH");
            string outputRoot = "/Users/vokinsilok/DevGame/work/meshy-integration/Builds/";
            if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) || !Path.GetFullPath(path).StartsWith(outputRoot, StringComparison.Ordinal) || !path.EndsWith(".app", StringComparison.Ordinal)) throw new InvalidDataException("MESHY_BUILD_PATH must be an absolute .app path under " + outputRoot);
            if (!File.Exists(ScenePath)) throw new FileNotFoundException("MESHY_DERIVATIVE_REQUIRED", ScenePath);
            foreach (var scene in Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt))
                if (scene.isDirty) throw new InvalidOperationException("MESHY_UNSAVED_SCENE " + scene.path);
            S3Builder.EnsurePresentationSupport();
            S1Builder.ActiveScenePath = ScenePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            PlayerSettings.productName = "DevGameS3"; PlayerSettings.bundleVersion = S1Game.Version;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.devgame.s3.meshypreview");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { ScenePath }, target = BuildTarget.StandaloneOSX,
                subtarget = (int)StandaloneBuildSubtarget.Player, locationPathName = path, options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("MESHY_MAC_BUILD_FAILED " + report.summary.result);
            string executable = Path.Combine(path, "Contents/MacOS/DevGameS3");
            var evidence = new BuildEvidence { createdUtc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion, scene = ScenePath, sceneSHA256 = Hash(ScenePath), path = path, executableSHA256 = Hash(executable), bytes = checked((long)report.summary.totalSize) };
            Directory.CreateDirectory("MeshyPreviewEvidence"); File.WriteAllText("MeshyPreviewEvidence/MAC_BUILD-r4.json", JsonUtility.ToJson(evidence, true) + "\n");
            Debug.Log("MESHY_MAC_BUILD_SUCCEEDED " + path + "; executable_sha256=" + evidence.executableSHA256);
        }

        [MenuItem("DevGame/S3/Meshy/Build isolated presentation preview")]
        public static void Prepare()
        {
            GuardCopy();
            foreach (var scene in Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt))
                if (scene.isDirty) throw new InvalidOperationException("MESHY_UNSAVED_SCENE " + scene.path);
            if (File.Exists(ScenePath) && Environment.GetEnvironmentVariable("MESHY_REBUILD_DERIVATIVE") != "1") throw new InvalidOperationException("MESHY_DERIVATIVE_EXISTS; set MESHY_REBUILD_DERIVATIVE=1 only after isolated derivative evidence is preserved");
            var input = JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath));
            Validate(input);
            string sourceScene = !string.IsNullOrEmpty(input.sourceScene) ? input.sourceScene :
                File.Exists(VisualScene) ? VisualScene : EditorBuildSettings.scenes.FirstOrDefault(s => s.enabled && s.path.Contains("/S3/") && File.Exists(s.path))?.path;
            if (string.IsNullOrEmpty(sourceScene) || sourceScene == ScenePath || !File.Exists(sourceScene)) throw new InvalidDataException("MESHY_SOURCE_SCENE_MISSING");
            string sceneHash = Hash(sourceScene);
            var evidence = new List<ItemEvidence>();
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                foreach (var item in AllItems(input))
                {
                    string output = Output(item);
                    Directory.CreateDirectory(output + "/Materials");
                    Directory.CreateDirectory(output + "/Prefabs");
                    Directory.CreateDirectory(output + "/Icons");
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    var materials = item.materials.ToDictionary(m => m.exportedMaterialName, m => Material(item, m), StringComparer.Ordinal);
                    ConfigureModel(item, materials);
                    var result = BuildVisual(item, materials, preview);
                    if (item != input.stashVisual) ReplaceRuntimeIcon(result);
                    evidence.Add(result);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }

            // saveAsCopy не меняет исходную сцену и её GUID. Продолжаем редактирование только новой сцены.
            var author = EditorSceneManager.OpenScene(sourceScene, OpenSceneMode.Single);
            if (!EditorSceneManager.SaveScene(author, ScenePath, true)) throw new IOException("MESHY_SCENE_COPY_FAILED");
            var derivative = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var games = derivative.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<S1Game>(true)).ToArray();
            if (games.Length != 1) throw new InvalidOperationException("MESHY_EXPECT_ONE_S1GAME " + games.Length);
            var game = games[0];
            if (input.wireRifle)
            {
                var rifle = input.items.SingleOrDefault(i => i.templateName == "Rifle");
                if (rifle == null) throw new InvalidDataException("MESHY_RIFLE_REQUIRED");
                var entry = evidence.Single(e => e.templateName == "Rifle");
                var gun = BuildRifle(game.gunPrefab, rifle, out string blocker);
                entry.blocker = blocker;
                if (gun != null) { game.gunPrefab = gun; entry.heldPrefab = AssetDatabase.GetAssetPath(gun); EditorUtility.SetDirty(game); }
                else Debug.LogWarning("MESHY_RIFLE_NOT_WIRED " + blocker);
            }
            WirePresentationOverrides(game, input.items);
            if (input.stashVisual != null) WireStash(game, input.stashVisual);
            if (Hash(sourceScene) != sceneHash) throw new InvalidOperationException("MESHY_AUTHOR_SCENE_CHANGED");
            if (!EditorSceneManager.SaveScene(derivative, ScenePath)) throw new IOException("MESHY_SCENE_SAVE_FAILED");
            AssetDatabase.SaveAssets();
            var report = new Evidence {
                createdUtc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion,
                manifestSHA256 = Hash(ManifestPath), sourceScene = sourceScene, sourceSceneSHA256 = sceneHash,
                scene = ScenePath, authorSceneUnchanged = Hash(sourceScene) == sceneHash, items = evidence.ToArray()
            };
            Directory.CreateDirectory(Path.GetDirectoryName(input.evidencePath));
            File.WriteAllText(input.evidencePath, JsonUtility.ToJson(report, true) + "\n");
            Debug.Log("MESHY_PREVIEW_WRITTEN " + ScenePath + "; report=" + input.evidencePath + "; in-game/pose/owner acceptance remain explicit review");
        }

        static void GuardCopy()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..")).TrimEnd(Path.DirectorySeparatorChar);
            var marker = Path.Combine(project, "MESHY_ISOLATED_PREVIEW.json");
            if (project == ActiveProject || !File.Exists(marker)) throw new InvalidOperationException("MESHY_ISOLATED_COPY_REQUIRED");
            var isolation = JsonUtility.FromJson<Isolation>(File.ReadAllText(marker));
            if (isolation == null || !isolation.previewOnly || string.IsNullOrEmpty(isolation.projectPath) || Path.GetFullPath(isolation.projectPath).TrimEnd(Path.DirectorySeparatorChar) != project)
                throw new InvalidOperationException("MESHY_ISOLATION_PATH_MISMATCH");
        }
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
        static bool Owned(string path) => !string.IsNullOrEmpty(path) && path.StartsWith(Root, StringComparison.Ordinal) && !path.Contains("..") && !path.Contains("\\");
        static string Output(Item item) => Root + item.assetId + "/Generated";
        static IEnumerable<Item> AllItems(Manifest manifest) => manifest.stashVisual == null ? manifest.items : manifest.items.Concat(new[] { manifest.stashVisual });
        static void Validate(Manifest manifest)
        {
            if (manifest == null || manifest.schemaVersion != 1 || manifest.items == null || manifest.items.Length == 0) throw new InvalidDataException("MESHY_MANIFEST_SCHEMA");
            if (string.IsNullOrEmpty(manifest.evidencePath) || Path.IsPathRooted(manifest.evidencePath) || manifest.evidencePath.Contains("..") || !manifest.evidencePath.StartsWith("MeshyPreviewEvidence/", StringComparison.Ordinal)) throw new InvalidDataException("MESHY_EVIDENCE_PATH");
            var templates = new HashSet<string>(StringComparer.Ordinal); var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in AllItems(manifest))
            {
                bool isStash = item == manifest.stashVisual;
                if (string.IsNullOrEmpty(item.templateName) || !templates.Add(item.templateName) || (isStash ? item.templateName != "Stash" : !Enum.TryParse(item.templateName, false, out S1ItemTemplate _))) throw new InvalidDataException("MESHY_TEMPLATE " + item.templateName);
                if (string.IsNullOrEmpty(item.assetId) || item.assetId.Any(c => !(char.IsLetterOrDigit(c) || c == '-' || c == '_')) || !ids.Add(item.assetId)) throw new InvalidDataException("MESHY_ASSET_ID");
                if (!Owned(item.fbx) || !item.fbx.StartsWith(Root + item.assetId + "/", StringComparison.Ordinal) || !File.Exists(item.fbx) || Hash(item.fbx) != item.fbxSHA256) throw new InvalidDataException("MESHY_FBX_HASH " + item.assetId);
                if (!(item.importScale > 0) || !(item.expectedLengthMeters > 0) || !new[] { "X", "Y", "Z" }.Contains(item.sourceLengthAxis)) throw new InvalidDataException("MESHY_METRIC_INPUT");
                Vector(item.geometryPosition); Vector(item.geometryEuler); Scale(item.geometryScale); Vector(item.heldPosition); Vector(item.heldEuler); Scale(item.heldScale); Vector(item.iconViewEuler);
                if (item.materials == null || item.materials.Length == 0 || item.materials.Select(m => m.exportedMaterialName).Distinct().Count() != item.materials.Length) throw new InvalidDataException("MESHY_MATERIAL_BINDING");
                foreach (var material in item.materials)
                {
                    if (string.IsNullOrEmpty(material.exportedMaterialName) || material.exportedMaterialName.Any(c => !(char.IsLetterOrDigit(c) || c == '_' || c == '-'))) throw new InvalidDataException("MESHY_MATERIAL_NAME");
                    var maps = new[] { material.baseColor, material.normal, material.metallicSmoothness, material.ao };
                    var hashes = new[] { material.baseColorSHA256, material.normalSHA256, material.metallicSmoothnessSHA256, material.aoSHA256 };
                    for (int index = 0; index < maps.Length; index++)
                        if (!Owned(maps[index]) || !maps[index].StartsWith(Root + item.assetId + "/", StringComparison.Ordinal) || !File.Exists(maps[index]) || Hash(maps[index]) != hashes[index]) throw new InvalidDataException("MESHY_MAP_HASH " + maps[index]);
                    if (new[] { material.baseColorLimit, material.normalLimit, material.dataLimit }.Any(n => n < 32 || n > 8192 || !Mathf.IsPowerOfTwo(n))) throw new InvalidDataException("MESHY_TEXTURE_LIMIT");
                }
            }
        }
        static Vector3 Vector(float[] v)
        {
            if (v == null || v.Length != 3 || v.Any(f => float.IsNaN(f) || float.IsInfinity(f))) throw new InvalidDataException("MESHY_VECTOR");
            return new Vector3(v[0], v[1], v[2]);
        }
        static Vector3 Scale(float[] v) { var s = Vector(v); if (s.x <= 0 || s.y <= 0 || s.z <= 0) throw new InvalidDataException("MESHY_SCALE"); return s; }
        static Texture2D Texture(string path, bool srgb, bool normal, int limit)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter ?? throw new InvalidOperationException("MESHY_TEXTURE_IMPORTER " + path);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = srgb; importer.flipGreenChannel = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput; importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true; importer.isReadable = false; importer.maxTextureSize = limit;
            importer.textureCompression = TextureImporterCompression.Uncompressed; importer.crunchedCompression = false;
            importer.npotScale = TextureImporterNPOTScale.None; importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear; importer.anisoLevel = 4;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path) ?? throw new InvalidOperationException("MESHY_TEXTURE " + path);
        }
        static Material Material(Item item, MaterialSpec spec)
        {
            var shader = spec.doubleSided ? AssetDatabase.LoadAssetAtPath<Shader>(DoubleShader) : Shader.Find("Standard");
            if (shader == null) throw new InvalidOperationException("MESHY_SHADER_MISSING");
            string path = Output(item) + "/Materials/" + spec.exportedMaterialName + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); }
            material.shader = shader; material.color = Color.white;
            material.SetTexture("_MainTex", Texture(spec.baseColor, true, false, spec.baseColorLimit));
            material.SetTexture("_BumpMap", Texture(spec.normal, false, true, spec.normalLimit));
            material.SetTexture("_MetallicGlossMap", Texture(spec.metallicSmoothness, false, false, spec.dataLimit));
            material.SetTexture("_OcclusionMap", Texture(spec.ao, false, false, spec.dataLimit));
            material.SetFloat("_Metallic", 1); material.SetFloat("_GlossMapScale", 1); material.SetFloat("_Glossiness", 1);
            material.SetFloat("_BumpScale", 1); material.SetFloat("_OcclusionStrength", 1);
            material.SetFloat("_SmoothnessTextureChannel", 0);
            material.EnableKeyword("_NORMALMAP"); material.EnableKeyword("_METALLICGLOSSMAP"); material.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            EditorUtility.SetDirty(material); return material;
        }
        static void ConfigureModel(Item item, Dictionary<string, Material> materials)
        {
            var importer = AssetImporter.GetAtPath(item.fbx) as ModelImporter ?? throw new InvalidOperationException("MESHY_MODEL_IMPORTER");
            importer.globalScale = item.importScale; importer.useFileScale = true;
            importer.importCameras = false; importer.importLights = false; importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None; importer.addCollider = false; importer.isReadable = false;
            importer.importNormals = ModelImporterNormals.Import; importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(item.fbx);
            var names = model.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Select(m => m == null ? "<null>" : m.name).Distinct().ToArray();
            if (names.Any(n => !materials.ContainsKey(n))) throw new InvalidOperationException("MESHY_UNMAPPED_SOURCE_MATERIAL " + string.Join(",", names));
            foreach (var pair in materials) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
            importer.SaveAndReimport();
        }
        static int LodIndex(Transform node, Transform root)
        {
            for (var current = node; current != null && current != root; current = current.parent)
                for (int i = 0; i < 3; i++) if (current.name.EndsWith("_LOD" + i, StringComparison.Ordinal)) return i;
            throw new InvalidOperationException("MESHY_UNKNOWN_LOD " + node.name);
        }
        static ItemEvidence BuildVisual(Item item, Dictionary<string, Material> materials, Scene preview)
        {
            var root = new GameObject(item.templateName + "_Meshy_Visual"); SceneManager.MoveGameObjectToScene(root, preview);
            try
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(item.fbx);
                var geometryPose = new GameObject("GeometryPose").transform; geometryPose.SetParent(root.transform, false);
                // FBXroot содержит unit conversion/axis conversion импортера. Его TRS не перезаписываем.
                var model = (GameObject)PrefabUtility.InstantiatePrefab(source, geometryPose);
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                foreach (var auto in model.GetComponentsInChildren<LODGroup>(true)) UnityEngine.Object.DestroyImmediate(auto);
                var groups = new[] { new List<Renderer>(), new List<Renderer>(), new List<Renderer>() };
                var triangles = new int[3];
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    int lod = LodIndex(renderer.transform, root.transform); groups[lod].Add(renderer);
                    for (var node = renderer.transform; node != root.transform; node = node.parent) node.gameObject.SetActive(true);
                    renderer.enabled = true;
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(m => materials.Values.Contains(m) ? m : materials.TryGetValue(m.name, out var remap) ? remap : throw new InvalidOperationException("MESHY_MATERIAL_REMAP")).ToArray();
                    var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh ?? throw new InvalidOperationException("MESHY_STATIC_MESH_REQUIRED");
                    for (int sub = 0; sub < mesh.subMeshCount; sub++) triangles[lod] += checked((int)mesh.GetIndexCount(sub) / 3);
                }
                if (groups.Any(g => g.Count == 0)) throw new InvalidOperationException("MESHY_THREE_LODS_REQUIRED");
                var bounds = BoundsOf(groups[0]);
                float length = item.sourceLengthAxis == "X" ? bounds.size.x : item.sourceLengthAxis == "Y" ? bounds.size.y : bounds.size.z;
                if (Mathf.Abs(length - item.expectedLengthMeters) > item.expectedLengthMeters * .025f) throw new InvalidOperationException("MESHY_IMPORTED_LENGTH actual=" + length + " expected=" + item.expectedLengthMeters);
                geometryPose.localPosition = Vector(item.geometryPosition); geometryPose.localRotation = Quaternion.Euler(Vector(item.geometryEuler)); geometryPose.localScale = Scale(item.geometryScale);
                // Повторно измеряем реальные mesh corners после позы; source-axis остаётся frame GeometryPose.
                var posedBounds = MeshBoundsInFrame(groups[0], geometryPose);
                float posedLength = item.sourceLengthAxis == "X" ? posedBounds.size.x : item.sourceLengthAxis == "Y" ? posedBounds.size.y : posedBounds.size.z;
                Vector3 lengthAxis = item.sourceLengthAxis == "X" ? Vector3.right : item.sourceLengthAxis == "Y" ? Vector3.up : Vector3.forward;
                float afterPoseLength = geometryPose.TransformVector(lengthAxis * posedLength).magnitude;
                float expectedAfterPoseLength = item.expectedLengthMeters * geometryPose.TransformVector(lengthAxis).magnitude;
                if (Mathf.Abs(afterPoseLength - expectedAfterPoseLength) > expectedAfterPoseLength * .025f) throw new InvalidOperationException("MESHY_POST_POSE_LENGTH actual=" + afterPoseLength + " expected=" + expectedAfterPoseLength);
                var lodGroup = root.AddComponent<LODGroup>(); lodGroup.fadeMode = LODFadeMode.None;
                lodGroup.SetLODs(new[] { new LOD(.35f, groups[0].ToArray()), new LOD(.12f, groups[1].ToArray()), new LOD(.015f, groups[2].ToArray()) }); lodGroup.RecalculateBounds();
                string visual = Output(item) + "/Prefabs/Visual.prefab", world = Output(item) + "/Prefabs/World.prefab", icon = Output(item) + "/Icons/" + item.templateName + ".png";
                SavePrefab(root, visual);
                if (!item.visualOnly) { bounds = BoundsOf(groups[0]); var box = root.AddComponent<BoxCollider>(); box.center = root.transform.InverseTransformPoint(bounds.center); box.size = bounds.size;
                SavePrefab(root, world); UnityEngine.Object.DestroyImmediate(box); } else world = "";
                RenderIcon(root, item, groups[0], lodGroup, preview, icon);
                return new ItemEvidence { templateName = item.templateName, assetId = item.assetId, fbxSHA256 = Hash(item.fbx), actualLengthMeters = length, actualLengthAfterPoseMeters = afterPoseLength, triangles = triangles, visualPrefab = visual, worldPrefab = world, icon = icon, poseVerified = item.poseVerified, taskIdVerified = item.taskIdVerified, taskLicenseVerified = item.taskLicenseVerified };
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        static Bounds BoundsOf(IEnumerable<Renderer> renderers)
        {
            var list = renderers.ToArray(); if (list.Length == 0) throw new InvalidOperationException("MESHY_BOUNDS_EMPTY");
            var bounds = list[0].bounds; foreach (var renderer in list.Skip(1)) bounds.Encapsulate(renderer.bounds); return bounds;
        }
        static Bounds MeshBoundsInFrame(IEnumerable<Renderer> renderers, Transform frame)
        {
            var bounds = new Bounds(); bool first = true;
            foreach (var renderer in renderers)
            {
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                foreach (int x in new[] { -1, 1 }) foreach (int y in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                {
                    var local = mesh.bounds.center + Vector3.Scale(mesh.bounds.extents, new Vector3(x, y, z));
                    var point = frame.InverseTransformPoint(renderer.transform.TransformPoint(local));
                    if (first) { bounds = new Bounds(point, Vector3.zero); first = false; } else bounds.Encapsulate(point);
                }
            }
            if (first) throw new InvalidOperationException("MESHY_MESH_BOUNDS_EMPTY");
            return bounds;
        }
        static void SavePrefab(GameObject root, string path) { if (PrefabUtility.SaveAsPrefabAsset(root, path) == null) throw new IOException("MESHY_PREFAB_SAVE " + path); }

        static GameObject BuildRifle(GameObject original, Item item, out string blocker)
        {
            blocker = "";
            if (original == null || AssetDatabase.GetAssetPath(original) != "Assets/DevGame/S1/Content/Generated/CarbineVisual.prefab") { blocker = "Unreviewed gunPrefab; separate visual/world/icon built, no held replacement"; return null; }
            var clone = PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(original));
            try
            {
                var feedback = clone.GetComponentsInChildren<GunFeedback>(true);
                var renderers = clone.GetComponentsInChildren<Renderer>(true);
                bool known = feedback.Length == 1 && feedback[0].transform == clone.transform && renderers.Length > 0 && renderers.All(r => r is MeshRenderer && HasCarbineGeometryAncestor(r.transform, clone.transform));
                if (!known) { blocker = "Carbine render/script contract changed; no automatic held replacement"; return null; }
                // Старые объекты, MeshFilter, скрипты, сокеты, руки и serialized refs остаются на месте.
                foreach (var lod in clone.GetComponentsInChildren<LODGroup>(true)) lod.enabled = false;
                foreach (var renderer in renderers) renderer.enabled = false;
                var visual = AssetDatabase.LoadAssetAtPath<GameObject>(Output(item) + "/Prefabs/Visual.prefab");
                var replacement = (GameObject)PrefabUtility.InstantiatePrefab(visual, clone.transform);
                replacement.name = "Meshy weapon geometry";
                replacement.transform.localPosition = Vector(item.heldPosition); replacement.transform.localRotation = Quaternion.Euler(Vector(item.heldEuler)); replacement.transform.localScale = Scale(item.heldScale);
                foreach (var node in replacement.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = clone.layer;
                S3MeshyFpArmsBuilder.CreateForRifle(clone.transform, Vector(item.heldPosition), clone.layer);
                string path = Output(item) + "/Prefabs/RifleGameplay.prefab"; SavePrefab(clone, path);
                return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            finally { PrefabUtility.UnloadPrefabContents(clone); }
        }
        static bool HasCarbineGeometryAncestor(Transform node, Transform root)
        {
            for (var current = node; current != null && current != root; current = current.parent)
                if (current.name == "Carbine_LOD0" || current.name == "Carbine_LOD1") return true;
            return false;
        }
        static void WirePresentationOverrides(S1Game game, Item[] items)
        {
            var ready = items.Where(i => !string.IsNullOrEmpty(i.heldOverridePrefab)).ToArray();
            if (ready.Length == 0) return;
            if (ready.Any(i => i.templateName == "Rifle" || i.templateName == "M700" || i.templateName == "Detector")) throw new InvalidDataException("MESHY_HELD_ROUTING; Rifle/M700/Detector remain in S1Game");
            var presentation = game.GetComponent<S2PresentationController>() ?? throw new InvalidOperationException("MESHY_PRESENTATION_CONTROLLER_MISSING");
            var serialized = new SerializedObject(presentation);
            var overrides = serialized.FindProperty("HeldPrefabOverrides") ?? throw new InvalidOperationException("MESHY_HELD_CONTRACT_NOT_MERGED");
            foreach (var item in ready)
            {
                if (!Owned(item.heldOverridePrefab)) throw new InvalidDataException("MESHY_HELD_PREFAB_SCOPE " + item.heldOverridePrefab);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(item.heldOverridePrefab) ?? throw new InvalidOperationException("MESHY_HELD_PREFAB_MISSING " + item.heldOverridePrefab);
                int template = Convert.ToInt32(Enum.Parse(typeof(S1ItemTemplate), item.templateName)); int slot = -1;
                for (int index = 0; index < overrides.arraySize; index++)
                    if (overrides.GetArrayElementAtIndex(index).FindPropertyRelative("Template").intValue == template) { slot = index; break; }
                if (slot < 0) { slot = overrides.arraySize; overrides.arraySize++; }
                var entry = overrides.GetArrayElementAtIndex(slot); entry.FindPropertyRelative("Template").intValue = template; entry.FindPropertyRelative("Prefab").objectReferenceValue = prefab;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        static void WireStash(S1Game game, Item item)
        {
            if (game.stash == null) throw new InvalidOperationException("MESHY_STASH_MISSING");
            foreach (var lod in game.stash.GetComponentsInChildren<LODGroup>(true)) lod.enabled = false;
            foreach (var renderer in game.stash.GetComponentsInChildren<MeshRenderer>(true)) renderer.enabled = false;
            var visual = AssetDatabase.LoadAssetAtPath<GameObject>(Output(item) + "/Prefabs/Visual.prefab");
            var replacement = (GameObject)PrefabUtility.InstantiatePrefab(visual, game.stash);
            replacement.name = "Meshy stash visual";
            replacement.transform.localPosition = Vector(item.heldPosition); replacement.transform.localRotation = Quaternion.Euler(Vector(item.heldEuler)); replacement.transform.localScale = Scale(item.heldScale);
            // Существующие interaction Transform/коллайдеры/скрипты/идентификаторы тайника сохранены.
        }
        static void ReplaceRuntimeIcon(ItemEvidence result)
        {
            string path = "Assets/Resources/DevGameItems/" + result.templateName + ".png";
            string meta = path + ".meta"; string before = File.Exists(meta) ? Hash(meta) : "";
            Directory.CreateDirectory(Path.GetDirectoryName(path)); File.Copy(result.icon, path, true);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (before.Length == 0)
            {
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                importer.sRGBTexture = true; importer.alphaSource = TextureImporterAlphaSource.FromInput; importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false; importer.maxTextureSize = 512; importer.textureCompression = TextureImporterCompression.Uncompressed; importer.SaveAndReimport();
            }
            result.runtimeIcon = path; result.runtimeIconMetaSHA256 = Hash(meta); result.runtimeIconMetaUnchanged = before.Length == 0 || before == Hash(meta);
            if (!result.runtimeIconMetaUnchanged) throw new InvalidOperationException("MESHY_EXISTING_ICON_META_CHANGED " + path);
        }
        static void RenderIcon(GameObject model, Item item, List<Renderer> high, LODGroup group, Scene preview, string path)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) throw new InvalidOperationException("MESHY_ICON_REQUIRES_GRAPHICS; do not use -nographics");
            var cameraObject = new GameObject("Meshy icon camera"); SceneManager.MoveGameObjectToScene(cameraObject, preview);
            var lights = new List<GameObject>(); RenderTexture target = null; Texture2D pixels = null; var previous = RenderTexture.active;
            try
            {
                group.ForceLOD(0);
                var camera = cameraObject.AddComponent<Camera>(); camera.cameraType = CameraType.Preview; camera.scene = preview;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f, .095f, .11f, 0);
                camera.orthographic = true; camera.allowHDR = false; camera.allowMSAA = true; camera.nearClipPlane = .01f; camera.farClipPlane = 20;
                target = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
                target.Create(); camera.targetTexture = target; camera.rect = new Rect(0, 0, 1, 1); camera.aspect = 1;
                camera.transform.rotation = Quaternion.Euler(Vector(item.iconViewEuler));
                // Root preview identity; mesh-corner bounds не зависят от отложенного обновления Renderer.bounds.
                var bounds = MeshBoundsInFrame(high, model.transform); float extent = 0;
                bounds.center = model.transform.TransformPoint(bounds.center);
                foreach (int x in new[] { -1, 1 }) foreach (int y in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                {
                    var corner = camera.transform.InverseTransformVector(Vector3.Scale(bounds.extents, new Vector3(x, y, z)));
                    extent = Mathf.Max(extent, Mathf.Abs(corner.x), Mathf.Abs(corner.y));
                }
                camera.orthographicSize = Mathf.Max(.03f, extent * 1.13f); camera.transform.position = bounds.center - camera.transform.forward * 3;
                camera.ResetWorldToCameraMatrix();
                camera.projectionMatrix = Matrix4x4.Ortho(-camera.orthographicSize, camera.orthographicSize, -camera.orthographicSize, camera.orthographicSize, camera.nearClipPlane, camera.farClipPlane);
                for (int i = 0; i < 2; i++)
                {
                    var lightObject = new GameObject("Meshy icon light " + i); lights.Add(lightObject); SceneManager.MoveGameObjectToScene(lightObject, preview);
                    var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = i == 0 ? 1.25f : .55f;
                    light.color = i == 0 ? new Color(1, .96f, .9f) : new Color(.7f, .82f, 1); light.shadows = LightShadows.None;
                    light.transform.rotation = camera.transform.rotation * Quaternion.Euler(i == 0 ? new Vector3(35, -35, 0) : new Vector3(25, 145, 0));
                }
                camera.Render();
                RenderTexture.active = target; pixels = new Texture2D(512, 512, TextureFormat.RGBA32, false, false); pixels.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); pixels.Apply();
                File.WriteAllBytes(path, pixels.EncodeToPNG());
                var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity); var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
                foreach (int x in new[] { -1, 1 }) foreach (int y in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                {
                    var point = camera.WorldToViewportPoint(bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z)));
                    var pixel = new Vector2(point.x * 512, point.y * 512); min = Vector2.Min(min, pixel); max = Vector2.Max(max, pixel);
                }
                var diagnostics = new IconEvidence { assetId = item.assetId, boundsCenter = bounds.center, boundsSize = bounds.size, cameraPosition = camera.transform.position, cameraEuler = camera.transform.eulerAngles, orthographicSize = camera.orthographicSize, aspect = camera.aspect, projectionMatrix = Enumerable.Range(0, 16).Select(i => camera.projectionMatrix[i]).ToArray(), projectedPixelMin = min, projectedPixelMax = max };
                File.WriteAllText(path + ".camera.json", JsonUtility.ToJson(diagnostics, true) + "\n");
                Debug.Log("MESHY_ICON_CAMERA " + item.assetId + " bounds=" + bounds.size + " ortho=" + camera.orthographicSize + " aspect=" + camera.aspect + " projectedBoundsPx=" + (max - min));
            }
            finally
            {
                group.ForceLOD(-1); RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(cameraObject); foreach (var light in lights) UnityEngine.Object.DestroyImmediate(light);
                if (target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
                if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
            }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single; importer.spritePixelsPerUnit = 100;
            importer.sRGBTexture = true; importer.alphaSource = TextureImporterAlphaSource.FromInput; importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false; importer.maxTextureSize = 512; importer.isReadable = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed; importer.wrapMode = TextureWrapMode.Clamp; importer.SaveAndReimport();
        }
    }
}
