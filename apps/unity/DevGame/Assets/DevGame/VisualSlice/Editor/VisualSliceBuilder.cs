using System;
using System.Collections.Generic;
using System.IO;
using DevGame.Prototype;
using DevGame.Prototype.Composition;
using DevGame.Prototype.Editor;
using DevGame.Prototype.Integration;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DevGame.VisualSlice.EditorTools
{
    public static class VisualSliceBuilder
    {
        public const string Root = "Assets/DevGame/VisualSlice";
        public const string ScenePath = Root + "/Scenes/VisualSliceBootstrap.unity";
        private const string DataPath = "Assets/Extensions/Zone/Blockout/Data/blockout-world.json";
        private const string ChunkRoot = "Assets/Extensions/Zone/Blockout/Generated/Scenes/";

        [MenuItem("DevGame/Visual Slice/Create sample once")]
        public static void Generate()
        {
            if (EditorApplication.isPlaying || File.Exists(ScenePath)) throw new InvalidOperationException("VIS_SCENE_CREATE_GUARD");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("VIS_UNSAVED_SCENE");
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath);
            if (data == null) throw new FileNotFoundException("VIS_CATALOG_MISSING");
            BuildScenes(data);
            PrototypePrefabBuilder.EnsurePrefabs(Root + "/Prefabs", out GameObject avatar, out GameObject world);
            Directory.CreateDirectory(Root + "/Scenes");
            Directory.CreateDirectory(Root + "/Materials");
            AssetDatabase.Refresh();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var lightObject = new GameObject("Солнечный свет — образец поселения");
            Light light = lightObject.AddComponent<Light>(); light.type = LightType.Directional;
            light.intensity = 1.12f; light.color = new Color(1, .92f, .79f); light.shadows = LightShadows.Soft;
            lightObject.transform.rotation = Quaternion.Euler(34, -35, 0);
            RenderSettings.sun = light;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.48f, .56f, .64f);
            RenderSettings.ambientEquatorColor = new Color(.39f, .42f, .40f);
            RenderSettings.ambientGroundColor = new Color(.22f, .23f, .19f);
            RenderSettings.ambientIntensity = 1;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .00035f; RenderSettings.fogColor = new Color(.68f, .72f, .70f);
            var sky = new Material(Shader.Find("DevGame/VisualSlice/SettlementSky"));
            AssetDatabase.CreateAsset(sky, Root + "/Materials/SettlementSky.mat"); RenderSettings.skybox = sky;
            var root = new GameObject("Visual Slice / composition");
            var bridge = root.AddComponent<PrototypeWorldBridge>(); bridge.catalogAsset = data;
            var bootstrap = root.AddComponent<PrototypeBootstrap>();
            bootstrap.avatarPrefab = avatar; bootstrap.worldStatePrefab = world; bootstrap.streamingComponent = bridge;
            bootstrap.allowEditorDevelopment = true; bootstrap.presentationHud = true;
            var hud = root.AddComponent<VisualSliceHud>(); hud.bootstrap = bootstrap;
            root.AddComponent<VisualSliceSky>();
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("VIS_SCENE_SAVE_FAILED");
            AssetDatabase.SaveAssets();
            Debug.Log("VIS_SCENE_CREATED");
        }

        internal static string[] BuildScenes(TextAsset data, string bootstrapScene = ScenePath)
        {
            var catalog = JsonUtility.FromJson<ChunkCatalog>(data.text);
            if (catalog?.tiles == null || catalog.tiles.Length == 0) throw new InvalidDataException("VIS_CATALOG_INVALID");
            var paths = new List<string> { bootstrapScene };
            foreach (ChunkTile tile in catalog.tiles)
            {
                string path = ChunkRoot + tile.SceneName + ".unity";
                if (!File.Exists(path)) throw new FileNotFoundException("VIS_CHUNK_MISSING " + tile.id);
                paths.Add(path);
            }
            return paths.ToArray();
        }
        public static void BuildClient() => Build(false);
        public static void BuildServer() => Build(true);
        private static void Build(bool server)
        {
            if (!File.Exists(ScenePath)) throw new FileNotFoundException("VIS_SCENE_MISSING");
            string path = "Builds/VisualSlice" + (server ? "/LinuxServer/DevGameVisualSliceServer" : "/Client/DevGameVisualSlice.app");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var options = new BuildPlayerOptions {
                scenes = BuildScenes(AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath)), locationPathName = path,
                target = server ? BuildTarget.StandaloneLinux64 : BuildTarget.StandaloneOSX,
                subtarget = (int)(server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player), options = BuildOptions.Development };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("VIS_BUILD_FAILED " + report.summary.result);
            Debug.Log("VIS_BUILD_SUCCEEDED role=" + (server ? "linux-server" : "mac-client"));
        }
    }
}
