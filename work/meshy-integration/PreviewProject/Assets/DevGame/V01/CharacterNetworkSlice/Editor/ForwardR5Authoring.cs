using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using DevGame.V01.Presentation;
using DevGame.V01.CharacterR5;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace DevGame.V01.CharacterNetworkSlice.EditorTools
{
    public static class ForwardR5Authoring
    {
        private const string Root = "Assets/DevGame/V01/CharacterNetworkSlice/R5/";
        private const string Output = "/Users/vokinsilok/DevGame/work/v01/character-presentation/r5/";
        private const string Art = "Assets/DevGame/VisualSlice/Content/ModelPorting/";
        public static void Prepare()
        {
            if (File.Exists(Root + "MaleR5.asset")) throw new InvalidOperationException("CHAR_R5_OUTPUT_EXISTS");
            var original = AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>("Assets/DevGame/V01/CharacterNetworkSlice/FirstServerMale.asset");
            var definition = ScriptableObject.CreateInstance<ForwardPoseDefinition>();
            definition.idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(Art + "OwnerKolyaGenericV1/Idle.anim");
            definition.jog = AssetDatabase.LoadAssetAtPath<AnimationClip>(Art + "OwnerKolyaJogV2/Jog.anim");
            definition.run = AssetDatabase.LoadAssetAtPath<AnimationClip>(Art + "OwnerKolyaRunV1/Run.anim");
            var model = UnityEngine.Object.Instantiate(original.modelPrefab); var animator = model.GetComponentInChildren<Animator>();
            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>(); var mesh = new Mesh(); skin.BakeMesh(mesh);
            var vertices = mesh.vertices;
            var world = vertices.Select(skin.transform.TransformPoint).ToArray(); var bones = animator.GetComponentsInChildren<Transform>();
            var defs = new ForwardLegDefinition[2];
            for (int side = 0; side < 2; side++)
            {
                string prefix = "jnt_" + (side == 0 ? "l" : "r");
                var foot = bones.Single(t => t.name == prefix + "_foot");
                var sole = new List<Vector3>();
                for (int i = 0; i < world.Length; i++)
                    if (world[i].y < .045f && (side == 0 ? world[i].x < -.08f : world[i].x > .08f)) sole.Add(foot.InverseTransformPoint(world[i]));
                defs[side] = new ForwardLegDefinition { hipPath = AnimationUtility.CalculateTransformPath(bones.Single(t => t.name == prefix + "_up_leg"), animator.transform), kneePath = AnimationUtility.CalculateTransformPath(bones.Single(t => t.name == prefix + "_leg"), animator.transform), footPath = AnimationUtility.CalculateTransformPath(foot, animator.transform), contactLocal = foot.InverseTransformPoint(world[side == 0 ? 27225 : 27386]), soleLocal = sole.ToArray() };
            }
            definition.left = defs[0]; definition.right = defs[1];
            UnityEngine.Object.DestroyImmediate(mesh); UnityEngine.Object.DestroyImmediate(model);
            AssetDatabase.CreateAsset(definition, Root + "RigContacts.asset");
            var profile = UnityEngine.Object.Instantiate(original); profile.name = "MaleR5"; profile.catalogId = "v01-zone/male-forward-r5"; profile.forwardPose = definition; profile.controller = null;
            AssetDatabase.CreateAsset(profile, Root + "MaleR5.asset");
            var avatar = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/V01/CharacterNetworkSlice/CharacterAvatar.prefab"));
            var adapter = avatar.GetComponent("NetworkVitalsAdapter"); if (adapter != null) UnityEngine.Object.DestroyImmediate(adapter);
            avatar.GetComponent<RemoteCharacterPresentation>().profile = profile;
            var prefab = PrefabUtility.SaveAsPrefabAsset(avatar, Root + "AvatarR5.prefab"); UnityEngine.Object.DestroyImmediate(avatar);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.name = "R5 translated ground"; floor.layer = 8; floor.transform.position = new Vector3(30, 2.5f, 60); floor.transform.localScale = new Vector3(180, 1, 180);
            floor.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/DevGame/V01/CharacterNetworkSlice/Ground.mat");
            var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube); ramp.name = "R5 slope"; ramp.layer = 8; ramp.transform.position = new Vector3(45, 3.05f, 80); ramp.transform.localScale = new Vector3(15, .2f, 20); ramp.transform.rotation = Quaternion.Euler(4, 65, 0);
            var light = new GameObject("R5 sun").AddComponent<Light>(); light.type = LightType.Directional; light.shadows = LightShadows.Soft; light.transform.rotation = Quaternion.Euler(45, -30, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.55f, .57f, .6f);
            var harness = new GameObject("Isolated R5 network harness").AddComponent<ForwardR5Harness>(); harness.avatarPrefab = prefab;
            EditorSceneManager.SaveScene(scene, Root + "NetworkR5.unity"); AssetDatabase.SaveAssets();
            File.WriteAllText(Output + "metadata.json", JsonConvert.SerializeObject(new { vertices = vertices.Length, leftSole = defs[0].soleLocal.Length, rightSole = defs[1].soleLocal.Length, authorBakeCount = 1, runtimeBakeCount = 0 }, Formatting.Indented));
            Probe();
        }
        public static void Probe()
        {
            string attempt = Environment.GetEnvironmentVariable("DEVGAME_R5_ATTEMPT") ?? "1";
            string resultPath = Output + "probe-" + attempt + ".json";
            if (File.Exists(resultPath)) throw new InvalidOperationException("CHAR_R5_PROBE_EXISTS");
            var profile = AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>(Root + "MaleR5.asset");
            var rows = new List<object>(); var summaries = new List<object>();
            foreach (float slope in new[] { 0f, 4f })
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.layer = 8; floor.transform.position = new Vector3(30, 2.5f, 60); floor.transform.localScale = new Vector3(300, 1, 300); floor.transform.rotation = Quaternion.Euler(slope, 65, 0);
                var actor = new GameObject("Probe actor"); actor.transform.SetPositionAndRotation(new Vector3(30, 3.08f, 60), Quaternion.Euler(0, 65, 0));
                var mount = new GameObject("Mount"); mount.transform.SetParent(actor.transform, false); mount.transform.localPosition = profile.mountOffset;
                var model = UnityEngine.Object.Instantiate(profile.modelPrefab, mount.transform, false);
                var animator = model.GetComponentInChildren<Animator>();
                Physics.SyncTransforms();
                using (var driver = new ForwardPoseDriver(animator, profile.forwardPose))
                {
                    var input = new ForwardPoseInput(); float minSole = float.PositiveInfinity, maxApplied = 0, maxRequested = 0, maxReach = 0, drift = 0;
                    var locks = new Vector3[2]; var had = new bool[2];
                    for (int n = 0; n < 1080; n++)
                    {
                        float t = n / 60f; float raw = t < 1 ? 0 : t < 3 ? 1.75f : t < 6 ? 3.5f : t < 9 ? 4.75f : t < 12 ? 6 : 0;
                        Vector3 p = actor.transform.position + actor.transform.forward * raw / 60f;
                        Vector3 planeNormal = floor.transform.up; Vector3 planePoint = floor.transform.position + planeNormal * .5f;
                        p.y = planePoint.y - (planeNormal.x * (p.x - planePoint.x) + planeNormal.z * (p.z - planePoint.z)) / planeNormal.y + .08f;
                        actor.transform.position = p;
                        bool valid = input.Step(p, actor.transform.forward, 1 / 60f, true); if (!valid) throw new Exception("CHAR_R5_INPUT_PROBE_FAILED");
                        if (input.ResetThisFrame) driver.Reset();
                        var before = actor.transform.position; driver.Evaluate(input.Speed, 1 / 60f);
                        if (before != actor.transform.position) throw new Exception("CHAR_R5_ROOT_CHANGED");
                        for (int side = 0; side < 2; side++)
                        {
                            float low = driver.SolePlaneDistance(side); if (float.IsFinite(low)) minSole = Mathf.Min(minSole, low);
                            float phase = Mathf.Repeat(driver.Frame.Phase + side * .5f, 1); float stance = driver.Frame.RunWeight > 0 ? 1f / 6 : .28f;
                            bool central = driver.IsLocked(side) && phase >= .025f && phase <= stance - .025f;
                            if (central && !had[side]) locks[side] = driver.WorldLock(side);
                            if (central) drift = Mathf.Max(drift, Vector3.ProjectOnPlane(driver.Contact(side) - locks[side], planeNormal).magnitude);
                            had[side] = central;
                        }
                        maxApplied = Mathf.Max(maxApplied, driver.MaximumAppliedCorrection); maxRequested = Mathf.Max(maxRequested, driver.MaximumRequestedCorrection); maxReach = Mathf.Max(maxReach, driver.MaximumReachError);
                        if (n % 6 == 0) rows.Add(new { slope, n, t, raw, filtered = input.Speed, phase = driver.Frame.Phase, idle = driver.Frame.IdleWeight, jog = driver.Frame.JogWeight, run = driver.Frame.RunWeight, requested = driver.MaximumRequestedCorrection, applied = driver.MaximumAppliedCorrection, reach = driver.MaximumReachError, leftSole = driver.SolePlaneDistance(0), rightSole = driver.SolePlaneDistance(1) });
                    }
                    long beforeAlloc = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
                    for (int n = 0; n < 2400; n++) driver.Evaluate(3.5f, 1 / 60f);
                    watch.Stop(); long allocated = GC.GetAllocatedBytesForCurrentThread() - beforeAlloc;
                    summaries.Add(new { slope, minSole, maxApplied, maxRequested, maxReach, centralDrift = drift, allocatedBytes2400 = allocated, milliseconds2400 = watch.Elapsed.TotalMilliseconds, stableAllocationProbe = true });
                }
                UnityEngine.Object.DestroyImmediate(actor); UnityEngine.Object.DestroyImmediate(floor);
            }
            File.WriteAllText(resultPath, JsonConvert.SerializeObject(new { unity = Application.unityVersion, origin = new[] { 30, 3, 60 }, yaw = 65, fps = 60, rows, summaries, limitation = "rigid prepared sole proxies; full skinned mesh not sampled" }, Formatting.Indented));
            Debug.Log("CHAR_R5_PROBE_COMPLETE");
        }
        public static void BuildMac() => Build(BuildTarget.StandaloneOSX, false, "Mac/CharacterR5.app");
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, false, "Windows/CharacterR5.exe");
        public static void BuildLinux() => Build(BuildTarget.StandaloneLinux64, true, "Linux/CharacterR5");
        private static void Build(BuildTarget target, bool server, string path)
        {
            string revision = Environment.GetEnvironmentVariable("DEVGAME_R5_BUILD_REVISION");
            string reportSuffix = string.IsNullOrEmpty(revision) ? "" : "-" + revision;
            if (!string.IsNullOrEmpty(revision)) path = "build-" + revision + "/" + path;
            if (File.Exists(Output + path) || Directory.Exists(Output + path)) throw new InvalidOperationException("CHAR_R5_BUILD_EXISTS");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { Root + "NetworkR5.unity" }, target = target, subtarget = (int)(server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player), locationPathName = Output + path, options = BuildOptions.Development });
            var s = report.summary; File.WriteAllText(Output + target + "-build" + reportSuffix + ".json", JsonConvert.SerializeObject(new { result = s.result.ToString(), s.totalErrors, s.totalWarnings, bytes = s.totalSize, seconds = s.totalTime.TotalSeconds, path, server }, Formatting.Indented));
            if (s.result != BuildResult.Succeeded) throw new Exception("CHAR_R5_BUILD_FAILED");
        }
    }
}
