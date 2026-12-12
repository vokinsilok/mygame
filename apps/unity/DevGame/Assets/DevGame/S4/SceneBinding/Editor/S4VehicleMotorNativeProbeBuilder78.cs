using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S4.SceneAuthoring
{
    public static class S4VehicleMotorNativeProbeBuilder78
    {
        const string Folder = "Assets/DevGame/S4/Diagnostics/vehicle-motor-078-r3";
        const string ScenePath = Folder + "/VehicleMotorNativeProbe78.unity";
        const string Inputs = "Assets/DevGame/S4/SceneBinding/Editor/VehicleMotorNative78R3Inputs.json";
        const string InputsSha = "dbe1e582914e9efbade1d65f9962896492a87e68cd8ab768718b92b64414df08";
        static string Project => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string Full(string p) => Path.GetFullPath(Path.Combine(Project, p));
        static void Require(bool ok, string code) { if (!ok) throw new InvalidDataException("VEH78_" + code); }
        static string Hash(string p) { using var h = SHA256.Create(); using var f = File.OpenRead(p); return string.Concat(h.ComputeHash(f).Select(b => b.ToString("x2"))); }
        static void JsonNew(string p, JToken value) { using var f = new FileStream(p, FileMode.CreateNew, FileAccess.Write); using var w = new StreamWriter(f, new UTF8Encoding(false)); w.Write(value.ToString(Newtonsoft.Json.Formatting.Indented)); }
        static JObject Pins()
        {
            Require(Application.unityVersion == "6000.3.27f1" && Hash(Full(Inputs)) == InputsSha, "ENGINE_INPUTS_EXACT");
            var pins = JObject.Parse(File.ReadAllText(Full(Inputs)));
            foreach (var v in (JArray)pins["inputs"]) Require(File.Exists(Full((string)v["asset"])) && Hash(Full((string)v["asset"])) == (string)v["sha256"], "SOURCE_PIN");
            return pins;
        }
        static void CleanEditor()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "EDITOR_ONLY");
            for (int i = 0; i < SceneManager.sceneCount; i++) Require(!SceneManager.GetSceneAt(i).isDirty, "UNSAVED_SCENE");
        }
        static JArray DependencyPins(IEnumerable<string> paths)
        {
            var names = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string p in AssetDatabase.GetDependencies(paths.ToArray(), true)) {
                if (File.Exists(Full(p))) names.Add(p);
                if (File.Exists(Full(p + ".meta"))) names.Add(p + ".meta");
            }
            return new JArray(names.Select(p => new JObject { { "asset", p }, { "sha256", Hash(Full(p)) } }));
        }
        static void CheckDependencies(JArray pins)
        { foreach (var p in pins) Require(File.Exists(Full((string)p["asset"])) && Hash(Full((string)p["asset"])) == (string)p["sha256"], "DEPENDENCY_CHANGED"); }
        public static void CreateAndBuildLinuxArm64Server()
        {
            CleanEditor(); JObject pins = Pins();
            Require(EditorUserBuildSettings.activeBuildTarget == BuildTarget.StandaloneLinux64 && EditorUserBuildSettings.standaloneBuildSubtarget == StandaloneBuildSubtarget.Server, "EXPLICIT_SERVER_TARGET");
            Require(PlayerSettings.GetScriptingBackend(NamedBuildTarget.Server) == ScriptingImplementation.IL2CPP, "EXISTING_IL2CPP_REQUIRED");
            Require(!Directory.Exists(Full(Folder)) && !File.Exists(Full(Folder + ".meta")), "NEW_DIAGNOSTIC_FOLDER_REQUIRED");
            var args = Environment.GetCommandLineArgs(); var at = Enumerable.Range(0, args.Length).Where(i => args[i] == "-vehicle78Output").ToArray();
            Require(at.Length == 1 && at[0] + 1 < args.Length, "EXPLICIT_OUTPUT"); string output = Path.GetFullPath(args[at[0] + 1]);
            string allowed = Path.GetFullPath(Path.Combine(Project, "../../../work/s4-integration/vehicle-motor-native78/production")) + Path.DirectorySeparatorChar;
            Require(output.StartsWith(allowed, StringComparison.Ordinal) && !Directory.Exists(output) && !File.Exists(output), "CREATE_ONLY_OWN_OUTPUT");
            var settings = new Dictionary<string, byte[]>();
            foreach (string p in new[] { "ProjectSettings/ProjectSettings.asset", "ProjectSettings/EditorBuildSettings.asset", "ProjectSettings/EditorSettings.asset", "UserSettings/EditorUserSettings.asset" }) if (File.Exists(Full(p))) settings.Add(p, File.ReadAllBytes(Full(p)));
            var oldArchitecture = UnityEditor.LinuxStandalone.UserBuildSettings.architecture; var savedScenes = EditorBuildSettings.scenes;
            var receipt = new JObject { { "schema", "devgame-vehicle78-diagnostic-build-v1" }, { "inputPinsSha256", InputsSha }, { "server", true }, { "gamePass", false }, { "globalStrippingOrServerOptimizationFlagsChanged", false }, { "authorSceneLoadedOrSavedByBuilder", false }, { "nativeRunPerformed", false } };
            Directory.CreateDirectory(output);
            try {
                var entries = new List<S4VehicleMotorNativeProbe78.Entry>(); var rows = new JArray();
                var prefabs = (JArray)pins["prefabs"]; Require(prefabs.Count == 9, "NINE_AUTHORED_PREFABS");
                var dependencies = DependencyPins(prefabs.Select(p => (string)p["asset"])); receipt["dependencyPins"] = dependencies;
                foreach (var v in prefabs) {
                    string path = (string)v["asset"]; var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path); Require(prefab != null, "PREFAB_MISSING");
                    var snapshot = S4VehicleMotorNativeProbe78.AssetSnapshot(prefab);
                    Require((bool?)snapshot["profile"]?["actualValidateAccepted"] == true, "EDITOR_PROFILE_INVALID");
                    rows.Add(new JObject { { "asset", path }, { "sha256", Hash(Full(path)) }, { "snapshot", snapshot } });
                    entries.Add(new S4VehicleMotorNativeProbe78.Entry { Category = (string)v["category"], AssetPath = path, PrefabSha256 = Hash(Full(path)), Prefab = prefab,
                        ExpectedHulls = (int)v["hulls"], ExpectedWheels = (int)v["wheels"], ExpectedSeats = (int)v["seats"], ExpectedBuoyancy = (int)v["buoyancy"] });
                }
                Directory.CreateDirectory(Full(Folder));
                // Узкое reflection-preservation для прогона. Root обязан retire owned link.xml до продуктовой сборки; engine stripping не меняется.
                string linker = "<linker><assembly fullname=\"DevGame.S1\"><type fullname=\"DevGame.S1.Server.S4VehicleServerMotor\" preserve=\"all\"/><type fullname=\"DevGame.S1.S4VehicleMotorProfile\" preserve=\"all\"/></assembly></linker>";
                using (var f = new FileStream(Full(Folder + "/link.xml"), FileMode.CreateNew, FileAccess.Write)) using (var w = new StreamWriter(f, new UTF8Encoding(false))) w.Write(linker);
                AssetDatabase.ImportAsset(Folder + "/link.xml", ImportAssetOptions.ForceSynchronousImport);
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var root = new GameObject("S4 isolated vehicle motor native observation78"); var probe = root.AddComponent<S4VehicleMotorNativeProbe78>(); probe.Entries = entries.ToArray(); probe.InputPinsSha256 = InputsSha;
                Require(scene.GetRootGameObjects().Length == 1 && root.GetComponents<Component>().Length == 2, "ONLY_DIAGNOSTIC_ROOT");
                Require(EditorSceneManager.SaveScene(scene, ScenePath, false), "SAVE_OWN_SCENE");
                var census = new JObject { { "schema", "devgame-vehicle78-editor-census-v1" }, { "inputPinsSha256", InputsSha }, { "sceneSha256", Hash(Full(ScenePath)) }, { "prefabs", rows }, { "dependencyPins", dependencies }, { "authorSceneLoadedOrSavedByBuilder", false } };
                JsonNew(Full(Folder + "/EDITOR_CENSUS.json"), census);
                receipt["sceneSha256"] = census["sceneSha256"].DeepClone(); receipt["linkXmlSha256"] = Hash(Full(Folder + "/link.xml")); receipt["linkXmlMetaSha256"] = Hash(Full(Folder + "/link.xml.meta"));
                CheckDependencies(dependencies); Pins(); UnityEditor.LinuxStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
                string binary = Path.Combine(output, "VehicleMotorAPI78");
                var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ScenePath }, target = BuildTarget.StandaloneLinux64, subtarget = (int)StandaloneBuildSubtarget.Server, locationPathName = binary, options = BuildOptions.Development });
                receipt["result"] = result.summary.result.ToString(); receipt["seconds"] = result.summary.totalTime.TotalSeconds; receipt["errors"] = result.summary.totalErrors;
                Require(result.summary.result == BuildResult.Succeeded, "NATIVE_BUILD_FAILED");
                using (var f = File.OpenRead(binary)) { var head = new byte[20]; Require(f.Read(head, 0, 20) == 20 && head[0] == 127 && head[1] == 69 && head[2] == 76 && head[3] == 70 && head[18] == 183 && head[19] == 0, "ACTUAL_ARM64_ELF"); }
                receipt["entrypoint"] = binary; receipt["entrypointSha256"] = Hash(binary); CheckDependencies(dependencies); Pins();
            } catch (Exception e) { receipt["errorType"] = e.GetType().Name; throw; }
            finally {
                Exception restoreFailure = null;
                try {
                    UnityEditor.LinuxStandalone.UserBuildSettings.architecture = oldArchitecture;
                    if (!savedScenes.Select(s => s.path + "|" + s.enabled).SequenceEqual(EditorBuildSettings.scenes.Select(s => s.path + "|" + s.enabled))) EditorBuildSettings.scenes = savedScenes;
                    // Не восстанавливаем author scene setup: это загрузило бы авторскую сцену.
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    foreach (var pair in settings) if (!File.Exists(Full(pair.Key)) || !File.ReadAllBytes(Full(pair.Key)).SequenceEqual(pair.Value)) File.WriteAllBytes(Full(pair.Key), pair.Value);
                    receipt["settingsRestoredExact"] = settings.All(p => File.ReadAllBytes(Full(p.Key)).SequenceEqual(p.Value)); Require((bool)receipt["settingsRestoredExact"], "SETTINGS_RESTORE"); Pins();
                } catch (Exception e) { receipt["restoreErrorType"] = e.GetType().Name; restoreFailure = e; }
                JsonNew(Path.Combine(output, "BUILD.json"), receipt); if (restoreFailure != null) throw restoreFailure;
            }
        }
    }
}
