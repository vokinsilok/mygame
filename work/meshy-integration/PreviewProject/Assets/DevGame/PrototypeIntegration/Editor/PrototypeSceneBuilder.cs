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

namespace DevGame.Integration.EditorTools
{
    public static class PrototypeSceneBuilder
    {
        private const string Root = "Assets/DevGame/PrototypeIntegration";
        private const string ScenePath = Root + "/Scenes/PrototypeBootstrap.unity";
        private const string DataPath = "Assets/Extensions/Zone/Blockout/Data/blockout-world.json";
        private const string ChunkRoot = "Assets/Extensions/Zone/Blockout/Generated/Scenes/";

        [MenuItem("DevGame/Prototype/Create prototype scene once")]
        public static void Generate()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("PROTO_BUILD_REQUIRES_EDIT_MODE");
            if (File.Exists(ScenePath)) throw new InvalidOperationException("PROTO_SCENE_ALREADY_EXISTS");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("PROTO_UNSAVED_SCENE");
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath);
            if (data == null) throw new FileNotFoundException("PROTO_CATALOG_MISSING");
            // Читаем и проверяем build list до создания сцены; terrain остаётся прежним.
            string[] scenes = BuildScenes(data);
            PrototypePrefabBuilder.EnsurePrefabs(Root + "/Prefabs", out GameObject avatar, out GameObject world);
            Directory.CreateDirectory(Root + "/Scenes");
            AssetDatabase.Refresh();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var lightObject = new GameObject("Дневной свет — технический прототип");
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            lightObject.transform.rotation = Quaternion.Euler(43, -35, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.53f, .58f, .63f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .00018f;
            RenderSettings.fogColor = new Color(.70f, .75f, .76f);
            var root = new GameObject("Композиция раннего прототипа");
            var bridge = root.AddComponent<PrototypeWorldBridge>();
            bridge.catalogAsset = data;
            var bootstrap = root.AddComponent<PrototypeBootstrap>();
            bootstrap.avatarPrefab = avatar;
            bootstrap.worldStatePrefab = world;
            bootstrap.streamingComponent = bridge;
            bootstrap.allowEditorDevelopment = true;
            QualitySettings.shadowDistance = 250;
            PlayerSettings.runInBackground = true;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("PROTO_SCENE_SAVE_FAILED");
            var settings = new EditorBuildSettingsScene[scenes.Length];
            for (int i = 0; i < scenes.Length; i++) settings[i] = new EditorBuildSettingsScene(scenes[i], true);
            EditorBuildSettings.scenes = settings;
            AssetDatabase.SaveAssets();
            Debug.Log("PROTO_SCENE_CREATED chunks=" + (scenes.Length - 1));
        }

        private static string[] BuildScenes(TextAsset data)
        {
            var catalog = JsonUtility.FromJson<ChunkCatalog>(data.text);
            if (catalog?.tiles == null || catalog.tiles.Length == 0) throw new InvalidDataException("PROTO_CATALOG_INVALID");
            var paths = new List<string> { ScenePath };
            foreach (ChunkTile tile in catalog.tiles)
            {
                string path = ChunkRoot + tile.SceneName + ".unity";
                if (!File.Exists(path)) throw new FileNotFoundException("PROTO_CHUNK_MISSING " + tile.id);
                paths.Add(path);
            }
            return paths.ToArray();
        }

        public static void BuildClient() => Build(false, "Builds/Prototype");
        public static void BuildFix1Client() => Build(false, "Builds/PrototypeFix1");
        public static void BuildServer() => Build(true, "Builds/Prototype");
        public static void BuildFix1Server() => Build(true, "Builds/PrototypeFix1");

        private static void Build(bool server, string outputRoot)
        {
            if (!File.Exists(ScenePath)) throw new FileNotFoundException("PROTO_SCENE_MISSING");
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath);
            string path = outputRoot + (server ? "/LinuxServer/DevGamePrototypeServer" : "/Client/DevGamePrototype.app");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var options = new BuildPlayerOptions {
                scenes = BuildScenes(data), locationPathName = path,
                target = server ? BuildTarget.StandaloneLinux64 : BuildTarget.StandaloneOSX,
                subtarget = (int)(server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player),
                options = BuildOptions.Development
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("PROTO_BUILD_FAILED " + report.summary.result);
            Debug.Log("PROTO_BUILD_SUCCEEDED role=" + (server ? "linux-server" : "mac-client"));
        }
    }
}
