using System;
using System.IO;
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
    public static class HudTechnicalBuilder
    {
        public const string ScenePath = VisualSliceBuilder.Root + "/Scenes/HudTechnicalBootstrap.unity";
        private const string CatalogPath = "Assets/Extensions/Zone/Blockout/Data/blockout-world.json";
        public static void Generate()
        {
            if (EditorApplication.isPlaying || File.Exists(ScenePath)) throw new InvalidOperationException("HUD_TECHNICAL_CREATE_GUARD");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("HUD_TECHNICAL_UNSAVED_SCENE");
            var catalog = AssetDatabase.LoadAssetAtPath<TextAsset>(CatalogPath);
            VisualSliceBuilder.BuildScenes(catalog, ScenePath);
            PrototypePrefabBuilder.EnsurePrefabs(VisualSliceBuilder.Root + "/Prefabs/HudTechnical", out GameObject avatar, out GameObject world);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Light light = new GameObject("Свет технического HUD-стенда").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.2f; light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(43, -35, 0);
            RenderSettings.skybox = null; RenderSettings.sun = light;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.53f, .58f, .63f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .00018f; RenderSettings.fogColor = new Color(.70f, .75f, .76f);
            var root = new GameObject("Технический стенд / HUD-v2 / без art acceptance");
            var bridge = root.AddComponent<PrototypeWorldBridge>(); bridge.catalogAsset = catalog;
            var bootstrap = root.AddComponent<PrototypeBootstrap>(); bootstrap.avatarPrefab = avatar;
            bootstrap.worldStatePrefab = world; bootstrap.streamingComponent = bridge;
            bootstrap.allowEditorDevelopment = true; bootstrap.presentationHud = true;
            root.AddComponent<VisualSliceHud>().bootstrap = bootstrap;
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("HUD_TECHNICAL_SCENE_SAVE_FAILED");
            AssetDatabase.SaveAssets(); Debug.Log("HUD_TECHNICAL_SCENE_CREATED");
        }
        public static void BuildClient() => Build(false);
        public static void BuildServer() => Build(true);
        private static void Build(bool server)
        {
            if (!File.Exists(ScenePath)) throw new FileNotFoundException("HUD_TECHNICAL_SCENE_MISSING");
            string path = "Builds/VisualSliceHud" + (server ? "/LinuxServer/DevGameHudTechnicalServer" : "/Client/DevGameHudTechnical.app");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var options = new BuildPlayerOptions { scenes = VisualSliceBuilder.BuildScenes(AssetDatabase.LoadAssetAtPath<TextAsset>(CatalogPath), ScenePath),
                locationPathName = path, target = server ? BuildTarget.StandaloneLinux64 : BuildTarget.StandaloneOSX,
                subtarget = (int)(server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player), options = BuildOptions.Development };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("HUD_TECHNICAL_BUILD_FAILED " + report.summary.result);
            Debug.Log("HUD_TECHNICAL_BUILD_SUCCEEDED role=" + (server ? "linux-server" : "mac-client"));
        }
    }
}
