using System;
using System.IO;
using DevGame.Prototype.Core;
using DevGame.V01.Presentation;
using DevGame.S1.Content.Editor;
using DevGame.S1.Content;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
namespace DevGame.S1.Editor
{
    public static class S1Builder
    {
        const string Root = "Assets/DevGame/S1";
        public const string ScenePath = Root + "/Scenes/Zastava.unity";
        public static string ActiveScenePath = ScenePath;
        [MenuItem("DevGame/S1/Create game once")]
        public static void Create()
        {
            if (File.Exists(ScenePath)) throw new InvalidOperationException("S1_AUTHOR_SCENE_EXISTS");
            for (int i = 0; i < SceneManager.sceneCount; i++) if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("S1_UNSAVED_SCENE");
            S1ContentBuilder.BuildPrefab();
            Directory.CreateDirectory(Root + "/Scenes"); Directory.CreateDirectory(Root + "/Prefabs");
            AssetDatabase.Refresh();
            var profile = AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>("Assets/DevGame/V01/CharacterNetworkSlice/FirstServerMaleR3.asset");
            if (profile == null || profile.modelPrefab == null) throw new InvalidOperationException("S1_CHARACTER_SOURCE_MISSING");
            GameObject player;
            var actor = new GameObject("S1Player");
            try {
                var cc = actor.AddComponent<CharacterController>(); cc.height = 1.8f; cc.radius = .35f;
                cc.center = Vector3.up * .9f; cc.skinWidth = .03f; cc.stepOffset = .35f;
                actor.AddComponent<NetworkObject>(); actor.AddComponent<PrototypeAvatar>(); actor.AddComponent<S1Player>();
                actor.AddComponent<RemoteCharacterPresentation>().profile = profile;
                player = PrefabUtility.SaveAsPrefabAsset(actor, Root + "/Prefabs/S1Player.prefab");
            } finally { UnityEngine.Object.DestroyImmediate(actor); }
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var section = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(S1ContentBuilder.PrefabPath));
            var root = new GameObject("S1 / authoritative expedition"); var game = root.AddComponent<S1Game>();
            game.playerPrefab = player;
            Transform anchors = section.transform.Find("Anchors");
            game.trader = anchors.Find("Trader"); game.stash = anchors.Find("Stash"); game.artifact = anchors.Find("Artifact");
            game.mutantSpawn = anchors.Find("MutantSpawn"); game.spawnA = anchors.Find("PlayerSpawnA"); game.spawnB = anchors.Find("PlayerSpawnB");
            game.mutantVisual = game.mutantSpawn.Find("Burrower").gameObject;
            var detector = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Content/Generated/DetectorFeedback.prefab"));
            detector.transform.SetParent(root.transform, false); game.detectorFeedback = detector.GetComponent<DetectorFeedback>();
            game.gunPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Content/Generated/CarbineVisual.prefab");
            var trader = (GameObject)PrefabUtility.InstantiatePrefab(profile.modelPrefab); trader.name = "Торговец / Егерь";
            trader.transform.SetParent(game.trader, false); trader.transform.localPosition = profile.mountOffset;
            var animator = trader.GetComponentInChildren<Animator>(); if (animator != null) { animator.runtimeAnimatorController = profile.controller; animator.applyRootMotion = false; }
            var sun = new GameObject("Пасмурное осеннее утро").AddComponent<Light>();
            sun.type = LightType.Directional; sun.color = new Color(1, .89f, .71f); sun.intensity = 1.25f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(28, -30, 0); RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight; RenderSettings.ambientSkyColor = new Color(.45f, .52f, .58f);
            RenderSettings.ambientEquatorColor = new Color(.33f, .36f, .34f); RenderSettings.ambientGroundColor = new Color(.18f, .20f, .18f);
            RenderSettings.fog = true; RenderSettings.fogColor = new Color(.52f, .57f, .56f); RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = .007f;
            var sky = new Material(Shader.Find("Skybox/Procedural")); sky.SetFloat("_AtmosphereThickness", 1.3f);
            AssetDatabase.CreateAsset(sky, Root + "/Prefabs/AutumnSky.mat"); RenderSettings.skybox = sky;
            var camera = new GameObject("Главное меню / вид на заставу").AddComponent<Camera>(); camera.tag = "MainCamera";
            camera.transform.position = new Vector3(13, 7, 16); camera.transform.LookAt(new Vector3(0, 1, -14)); camera.farClipPlane = 250;
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("S1_SCENE_SAVE_FAILED");
            AssetDatabase.SaveAssets(); Debug.Log("S1_SCENE_CREATED " + S1Game.Version);
        }
        public static void BuildMacClientWithDetector()
        {
            DevGame.S1.Content.Editor.S1ContentBuilder.BuildDetectorPrefab();
            BuildMacClient();
        }
        public static void BuildMacClient() => Build(BuildTarget.StandaloneOSX, false, "Builds/S1/macOS/DevGameS1.app");
        public static void BuildMacServer() => Build(BuildTarget.StandaloneOSX, true, "Builds/S1/macOS-server/DevGameS1Server.app");
        public static void BuildLinuxServer() => Build(BuildTarget.StandaloneLinux64, true, "Builds/S1/linux/DevGameS1Server");
        public static void BuildLinuxArm64Server()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneLinux64 || EditorUserBuildSettings.standaloneBuildSubtarget != StandaloneBuildSubtarget.Server) throw new InvalidOperationException("S1_ARM64_REQUIRES_CLI_Linux64_AND_standaloneBuildSubtarget_Server");
            var previous = PlayerSettings.GetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Server);
            var architecture = UnityEditor.LinuxStandalone.UserBuildSettings.architecture;
            try {
                UnityEditor.LinuxStandalone.UserBuildSettings.architecture = UnityEditor.Build.OSArchitecture.ARM64;
                PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Server, ScriptingImplementation.IL2CPP);
                Debug.Log("S1_BUILD_ARCH " + UnityEditor.LinuxStandalone.UserBuildSettings.architecture);
                Build(BuildTarget.StandaloneLinux64, true, "Builds/S1/linux-arm64/DevGameS1Server");
                byte[] elf = File.ReadAllBytes("Builds/S1/linux-arm64/DevGameS1Server");
                if (elf.Length < 20 || elf[18] != 183 || elf[19] != 0) throw new InvalidOperationException("S1_ARM64_OUTPUT_ARCH_MISMATCH");
                Debug.Log("S1_ARM64_OUTPUT_VERIFIED");
            } finally {
                PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Server, previous);
                UnityEditor.LinuxStandalone.UserBuildSettings.architecture = architecture;
            }
        }
        public static void BuildWindowsClient() => Build(BuildTarget.StandaloneWindows64, false, "Builds/S1/windows/DevGameS1.exe");
        static void Build(BuildTarget target, bool server, string path)
        {
            if (!File.Exists(ActiveScenePath)) throw new FileNotFoundException(ActiveScenePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            PlayerSettings.productName = ActiveScenePath == S2Builder.ScenePath ? "DevGameS2" : "DevGameS1";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, ActiveScenePath == S2Builder.ScenePath ? "com.devgame.s2" : "com.devgame.s1");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ActiveScenePath }, target = target,
                subtarget = (int)(server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player),
                locationPathName = path, options = BuildOptions.Development });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("S1_BUILD_FAILED " + report.summary.result);
            Debug.Log("S1_BUILD_SUCCEEDED " + S1Game.Version + " " + target + " server=" + server);
        }
    }
}
