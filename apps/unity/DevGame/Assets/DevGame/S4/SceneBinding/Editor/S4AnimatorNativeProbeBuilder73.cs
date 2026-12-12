using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using DevGame.S1;
using DevGame.S1.Zone;
using DevGame.S4.ContentAuthoring;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S4.SceneAuthoring
{
    public static class S4AnimatorNativeProbeBuilder73
    {
        const string Folder = "Assets/DevGame/S4/Diagnostics/animation-073";
        const string ScenePath = Folder + "/AnimatorNativeProbe73.unity";
        const string PinsPath = "Assets/DevGame/S4/SceneBinding/Editor/AnimationNative73Inputs.json";
        const string PinsSha = "10a5223ba35b396ccb8a286b8e44dfe0636f41534f26deab8f680022e646059a";
        static string Project => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
        static string Full(string asset) => Path.GetFullPath(Path.Combine(Project, asset));
        static void Require(bool value, string code) { if (!value) throw new InvalidDataException("ANIM73_" + code); }
        static string Hash(string path) { using var h = SHA256.Create(); using var f = File.OpenRead(path); return string.Concat(h.ComputeHash(f).Select(b => b.ToString("x2"))); }
        static void JsonNew(string path, JToken value) { using var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write); using var w = new StreamWriter(f, new UTF8Encoding(false)); w.Write(value.ToString(Newtonsoft.Json.Formatting.Indented)); }
        static JObject Pins()
        {
            Require(Hash(Full(PinsPath)) == PinsSha && Application.unityVersion == "6000.3.27f1", "EXACT_ENGINE_INPUTS"); var pins = JObject.Parse(File.ReadAllText(Full(PinsPath)));
            foreach (var input in (JArray)pins["inputs"]) Require(File.Exists(Full((string)input["asset"])) && Hash(Full((string)input["asset"])) == (string)input["sha256"], "PIN:" + (string)input["asset"]);
            return pins;
        }
        static JArray Parameters(AnimatorControllerParameter[] p) => new JArray(p.Select(v => new JObject { { "name", v.name }, { "type", v.type.ToString() }, { "hash", v.nameHash } }));
        static void CleanEditor() { Require(!EditorApplication.isPlayingOrWillChangePlaymode, "EDITOR_ONLY"); for (int i = 0; i < SceneManager.sceneCount; i++) Require(!SceneManager.GetSceneAt(i).isDirty, "UNSAVED_SCENE"); }
        public static void CreateDiagnosticScene()
        {
            CleanEditor(); var pins = Pins(); Require(!Directory.Exists(Full(Folder)), "NEW_SCENE_FOLDER_REQUIRED"); var setup = EditorSceneManager.GetSceneManagerSetup(); Directory.CreateDirectory(Full(Folder));
            var census = new JObject { { "schema", "devgame-anim73-editor-census-v1" }, { "inputPinsSha256", PinsSha }, { "baseSource72", pins["baseSource72"].DeepClone() }, { "roles", new JArray() } };
            try
            {
                var bindings = S4ActorVehicleCreateNew.ReadPopulationBindings(); var profiles = ZonePopulationProfiles.Create(); Require(bindings.Length == 16 && bindings.Select(b => b.Profile).Distinct().Count() == 16, "ACTUAL16_BINDINGS");
                var entries = new List<S4AnimatorNativeProbe73.Entry>();
                foreach (var binding in bindings)
                {
                    var replica = binding.Prefab.GetComponent<S4PopulationReplica>(); Require(replica != null && replica.Animation != null, "ACTUAL_REPLICA_ANIMATOR"); replica.ValidateContent(profiles[binding.Profile]);
                    var controller = replica.Animation.runtimeAnimatorController as AnimatorController; Require(controller != null, "AUTHORED_CONTROLLER_TYPE");
                    var p = controller.parameters; Require(p.Length == 5 && p.Any(v => v.name == replica.BehaviourParameter && v.type == AnimatorControllerParameterType.Int) && p.Any(v => v.name == replica.StageParameter && v.type == AnimatorControllerParameterType.Int) && p.Any(v => v.name == replica.AttackKindParameter && v.type == AnimatorControllerParameterType.Int) && p.Any(v => v.name == replica.HealthParameter && v.type == AnimatorControllerParameterType.Float) && p.Any(v => v.name == replica.CarcassParameter && v.type == AnimatorControllerParameterType.Bool), "EDITOR_AUTHORED_FIVE_PARAMETERS");
                    string path = AssetDatabase.GetAssetPath(controller);
                    ((JArray)census["roles"]).Add(new JObject { { "profile", binding.Profile }, { "prefab", AssetDatabase.GetAssetPath(binding.Prefab) }, { "prefabSha256", Hash(Full(AssetDatabase.GetAssetPath(binding.Prefab))) }, { "controller", path }, { "controllerSha256", Hash(Full(path)) }, { "editorControllerParameters", Parameters(p) }, { "editorPrefabAnimatorParameters", Parameters(replica.Animation.parameters) }, { "editorIsInitialized", replica.Animation.isInitialized }, { "unboundPlayable", S4AnimatorNativeProbe73.UnboundControllerMetadata(replica) }, { "clips", new JArray(controller.animationClips.Select(c => new JObject { { "name", c.name }, { "seconds", c.length }, { "frameRate", c.frameRate } })) } });
                    entries.Add(new S4AnimatorNativeProbe73.Entry { Profile = binding.Profile, Prefab = binding.Prefab, ControllerAssetPath = path });
                }
                // Single new scene: only the diagnostic behaviour and references. No S1Game/network/world headers.
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); var root = new GameObject("S4 isolated native Animator API observation73"); var probe = root.AddComponent<S4AnimatorNativeProbe73>(); probe.Entries = entries.ToArray(); probe.InputPinsSha256 = PinsSha;
                Require(scene.GetRootGameObjects().Length == 1 && root.GetComponents<Component>().Length == 2, "ONLY_PROBE_SCENE"); Require(EditorSceneManager.SaveScene(scene, ScenePath), "SAVE_NEW_DIAGNOSTIC_SCENE");
                census["scene"] = ScenePath; census["sceneSha256"] = Hash(Full(ScenePath)); census["sceneGuid"] = AssetDatabase.AssetPathToGUID(ScenePath); census["gamePass"] = false; Pins(); JsonNew(Full(Folder + "/EDITOR_CENSUS.json"), census);
            }
            catch (Exception e) { census["error"] = e.ToString(); JsonNew(Full(Folder + "/FAIL.json"), census); throw; }
            finally { if (setup.Length > 0 && setup.All(s => !string.IsNullOrEmpty(s.path))) EditorSceneManager.RestoreSceneManagerSetup(setup); else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); }
        }
        static string OutputDirectory()
        {
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "-anim73Output"); Require(at >= 0 && at + 1 < args.Length, "EXPLICIT_NEW_OUTPUT_REQUIRED"); string path = Path.GetFullPath(args[at + 1]);
            string scope = Path.Combine(Repo, "work/s4-integration/animation-native73/production") + Path.DirectorySeparatorChar; Require(path.StartsWith(scope, StringComparison.Ordinal) && !Directory.Exists(path), "OUTPUT_CREATE_ONLY_SCOPE"); return path;
        }
        public static void BuildLinuxArm64Server() => Build(BuildTarget.StandaloneLinux64, true);
        public static void BuildMacPlayer() => Build(BuildTarget.StandaloneOSX, false);
        static void Build(BuildTarget target, bool server)
        {
            CleanEditor(); Pins(); Require(File.Exists(Full(Folder + "/EDITOR_CENSUS.json")) && !File.Exists(Full(Folder + "/FAIL.json")), "DIAGNOSTIC_SCENE_NOT_CREATED"); var census = JObject.Parse(File.ReadAllText(Full(Folder + "/EDITOR_CENSUS.json"))); Require(Hash(Full(ScenePath)) == (string)census["sceneSha256"], "SCENE_PIN");
            Require(EditorUserBuildSettings.activeBuildTarget == target && EditorUserBuildSettings.standaloneBuildSubtarget == (server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player), "EXPLICIT_BUILD_TARGET");
            var named = server ? NamedBuildTarget.Server : NamedBuildTarget.Standalone; Require(PlayerSettings.GetScriptingBackend(named) == ScriptingImplementation.IL2CPP, "USE_EXISTING_IL2CPP_NO_BACKEND_DOWNGRADE");
            string output = OutputDirectory(); Directory.CreateDirectory(output); var savedScenes = EditorBuildSettings.scenes; var beforeScenes = savedScenes.Select(s => s.path + "|" + s.enabled).ToArray(); var setup = EditorSceneManager.GetSceneManagerSetup();
            var settings = new Dictionary<string, byte[]>(); foreach (string p in new[] { "ProjectSettings/ProjectSettings.asset", "ProjectSettings/EditorBuildSettings.asset", "UserSettings/EditorUserSettings.asset" }) if (File.Exists(Full(p))) settings.Add(p, File.ReadAllBytes(Full(p)));
            var architecture = UnityEditor.LinuxStandalone.UserBuildSettings.architecture; var receipt = new JObject { { "schema", "devgame-anim73-build-v1" }, { "inputPinsSha256", PinsSha }, { "target", target.ToString() }, { "server", server }, { "sceneSha256", (string)census["sceneSha256"] }, { "globalStrippingOrServerOptimizationFlagsChanged", false } };
            try
            {
                if (server) UnityEditor.LinuxStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
                string binary = Path.Combine(output, server ? "AnimatorAPI73" : "AnimatorAPI73.app");
                var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ScenePath }, target = target, subtarget = (int)(server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player), locationPathName = binary, options = BuildOptions.Development });
                receipt["result"] = result.summary.result.ToString(); receipt["seconds"] = result.summary.totalTime.TotalSeconds; receipt["errors"] = result.summary.totalErrors;
                Require(result.summary.result == BuildResult.Succeeded, "MINIMAL_BUILD_FAILED");
                string entry = server ? binary : Directory.GetFiles(Path.Combine(binary, "Contents/MacOS")).Single(p => Path.GetFileName(p) != "UnityCrashHandler64");
                if (server) { using var file = File.OpenRead(entry); var head = new byte[20]; Require(file.Read(head, 0, head.Length) == 20 && head[18] == 183 && head[19] == 0, "ACTUAL_ARM64_ELF"); }
                receipt["entrypoint"] = entry; receipt["entrypointSha256"] = Hash(entry); receipt["runProofPath"] = Path.Combine(output, "PROOF.json"); receipt["nativeRunPerformed"] = false;
            }
            catch (Exception e) { receipt["error"] = e.ToString(); throw; }
            finally
            {
                Exception restoreFailure = null;
                try
                {
                    UnityEditor.LinuxStandalone.UserBuildSettings.architecture = architecture;
                    if (!beforeScenes.SequenceEqual(EditorBuildSettings.scenes.Select(s => s.path + "|" + s.enabled))) EditorBuildSettings.scenes = savedScenes;
                    foreach (var item in settings) if (!File.Exists(Full(item.Key)) || !File.ReadAllBytes(Full(item.Key)).SequenceEqual(item.Value)) File.WriteAllBytes(Full(item.Key), item.Value);
                    if (setup.Length > 0 && setup.All(v => !string.IsNullOrEmpty(v.path))) EditorSceneManager.RestoreSceneManagerSetup(setup); else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    Require(beforeScenes.SequenceEqual(EditorBuildSettings.scenes.Select(s => s.path + "|" + s.enabled)), "BUILD_SCENE_LIST_CHANGED"); Pins(); receipt["settingsRestoredExact"] = settings.All(p => File.ReadAllBytes(Full(p.Key)).SequenceEqual(p.Value));
                }
                catch (Exception e) { receipt["restoreValidationError"] = e.ToString(); restoreFailure = e; }
                JsonNew(Path.Combine(output, "BUILD.json"), receipt); if (restoreFailure != null) throw restoreFailure;
            }
        }
    }
}
