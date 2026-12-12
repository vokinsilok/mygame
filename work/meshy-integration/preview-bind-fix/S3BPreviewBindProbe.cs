using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using DevGame.S2.Content;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    // Адресный T3 retest: реальный S2CharacterPreview, без серверов/аккаунтов.
    [InitializeOnLoad]
    public static class S3BPreviewBindProbe
    {
        const string Project = "/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject";
        const string OutputRoot = "/Users/vokinsilok/DevGame/work/meshy-integration/preview-bind-fix";
        static readonly List<LogRow> logs = new List<LogRow>();
        static readonly List<FrameRow> frames = new List<FrameRow>();
        static readonly List<SkinRow> skins = new List<SkinRow>();
        static string output, phase;
        static S2CharacterPreview preview;
        static int frame, lastFrame = -1;
        static double started, playDetectedAt;
        [Serializable] sealed class LogRow { public string phase, type, condition, stack; }
        [Serializable] sealed class SkinRow
        {
            public string phase, path, mesh, rootBone;
            public int vertices, bindposes, bones, nullBones, outsideBones, animatorCount;
            public bool readable, enabled, active;
            public string[] bonePaths;
        }
        [Serializable] sealed class FrameRow { public int index, unityFrame, flags; public string pngSHA; public bool applySucceeded, created; }
        [Serializable] sealed class Report
        {
            public string result, error, project, unity, graphics, template, route;
            public int frameCount, sourceBones, sourceAnimatorCount, cloneAnimatorCount;
            public SkinRow[] skins; public LogRow[] logs; public FrameRow[] frames;
        }
        static S3BPreviewBindProbe()
        {
            EditorApplication.update += WaitForPlay;
        }
        static void WaitForPlay()
        {
            if (!EditorApplication.isPlaying || !SessionState.GetBool("S3BPreviewBindProbe", false) || EditorApplication.isCompiling) return;
            if (playDetectedAt == 0) playDetectedAt = EditorApplication.timeSinceStartup;
            // Startup Editor Search delayCall выполняется до адресного игрового маршрута.
            // Его исключения остаются в полном Editor.log, а route boundary указан явно.
            if (EditorApplication.timeSinceStartup - playDetectedAt < 2) return;
            EditorApplication.update -= WaitForPlay;
            Run();
        }
        public static void Begin()
        {
            if (Path.GetFullPath(Application.dataPath + "/..") != Project) throw new InvalidOperationException("ISOLATED_ONLY");
            output = Environment.GetEnvironmentVariable("S3B_PREVIEW_BIND_OUTPUT");
            if (output != OutputRoot + "/before" && output != OutputRoot + "/after") throw new InvalidOperationException("OUTPUT_GUARD");
            SessionState.SetString("S3BPreviewBindProbeOutput", output);
            SessionState.SetBool("S3BPreviewBindProbe", true);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        static void Capture(string condition, string stack, LogType type)
        {
            if (condition.StartsWith("PREVIEW_BIND_PHASE ", StringComparison.Ordinal)) phase = condition;
            if (condition.StartsWith("PREVIEW_BIND_PHASE ", StringComparison.Ordinal) || type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                logs.Add(new LogRow { phase = phase, condition = condition, stack = stack, type = type.ToString() });
        }
        static string PathOf(Transform t, Transform root)
        {
            if (t == null) return "<null>";
            var names = new List<string>();
            for (var n = t; n != null; n = n.parent) { names.Add(n.name); if (n == root) { names.Reverse(); return string.Join("/", names); } }
            names.Reverse(); return "<outside>/" + string.Join("/", names);
        }
        static void Inspect(GameObject model, string label)
        {
            foreach (var s in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var paths = s.bones.Select(b => PathOf(b, model.transform)).ToArray();
                skins.Add(new SkinRow { phase = label, path = PathOf(s.transform, model.transform), mesh = AssetDatabase.GetAssetPath(s.sharedMesh), vertices = s.sharedMesh.vertexCount,
                    bindposes = s.sharedMesh.bindposes.Length, bones = paths.Length, nullBones = paths.Count(p => p == "<null>"), outsideBones = paths.Count(p => p.StartsWith("<outside>", StringComparison.Ordinal)),
                    rootBone = PathOf(s.rootBone, model.transform), readable = s.sharedMesh.isReadable, enabled = s.enabled, active = s.gameObject.activeInHierarchy,
                    animatorCount = model.GetComponentsInChildren<Animator>(true).Length, bonePaths = paths });
            }
        }
        static GameObject Model() => (GameObject)typeof(S2CharacterPreview).GetField("model", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(preview);
        static void Run()
        {
            output = SessionState.GetString("S3BPreviewBindProbeOutput", "");
            started = EditorApplication.timeSinceStartup;
            Debug.Log("S3B_PREVIEW_BIND_ROUTE_BEGIN");
            Application.SetStackTraceLogType(LogType.Error, StackTraceLogType.Full);
            Application.logMessageReceived += Capture;
            try
            {
                var c = JsonUtility.FromJson<S3BPresentationBuilder.Config>(File.ReadAllText("MESHY_S3B_BUILD.json"));
                var template = AssetDatabase.LoadAssetAtPath<GameObject>(c.bodyPrefab);
                phase = "source-template"; Inspect(template, phase);
                var anchor = new GameObject("T3 actual inventory preview probe");
                preview = anchor.AddComponent<S2CharacterPreview>(); preview.FrameWholeBody = true;
                preview.Configure(template);
                preview.ConfigureEquipment(AssetDatabase.LoadAssetAtPath<GameObject>(c.equipment.Single(e => e.templateName == "ArmorVest").equippedPrefab), AssetDatabase.LoadAssetAtPath<GameObject>(c.equipment.Single(e => e.templateName == "Helmet").equippedPrefab), 28);
                phase = "S2CharacterPreview.ShowPreview(0,0,0) flags28";
                preview.ShowPreview(0, 0, 0);
                phase = "after-first-ShowPreview"; Inspect(Model(), phase);
                EditorApplication.update += Tick;
            }
            catch (Exception e) { Finish(e); }
        }
        static void Tick()
        {
            if (EditorApplication.timeSinceStartup - started > 45) { Finish(new TimeoutException("12 frame preview deadline")); return; }
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            try
            {
                // После первого warmup кадра восемь подряд одинаковых RT; затем gear/fallback.
                int flags = frame < 9 ? 28 : frame == 9 ? 31 : frame == 10 ? 0 : 28;
                var c = JsonUtility.FromJson<S3BPresentationBuilder.Config>(File.ReadAllText("MESHY_S3B_BUILD.json"));
                preview.ConfigureEquipment(AssetDatabase.LoadAssetAtPath<GameObject>(c.equipment.Single(e => e.templateName == "ArmorVest").equippedPrefab), AssetDatabase.LoadAssetAtPath<GameObject>(c.equipment.Single(e => e.templateName == "Helmet").equippedPrefab), flags);
                phase = "frame-" + frame + " flags" + flags;
                preview.ShowPreview(0, 0, 0);
                var camera = (Camera)typeof(S2CharacterPreview).GetField("previewCamera", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(preview);
                camera.Render();
                var old = RenderTexture.active; RenderTexture.active = preview.Texture;
                var pixels = new Texture2D(preview.Texture.width, preview.Texture.height, TextureFormat.RGBA32, false);
                pixels.ReadPixels(new Rect(0, 0, pixels.width, pixels.height), 0, 0); pixels.Apply();
                byte[] bytes = pixels.EncodeToPNG();
                RenderTexture.active = old; UnityEngine.Object.Destroy(pixels);
                using var hash = SHA256.Create();
                frames.Add(new FrameRow { index = frame, unityFrame = Time.frameCount, flags = flags, pngSHA = BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(), created = preview.Texture.IsCreated(), applySucceeded = preview.LastApplySucceeded });
                if (frame == 2 || frame == 8 || frame == 9 || frame == 10 || frame == 11) File.WriteAllBytes(output + "/frame-" + frame.ToString("00") + "-flags" + flags + ".png", bytes);
                if (++frame == 12) Finish(null);
            }
            catch (Exception e) { Finish(e); }
        }
        static void Finish(Exception exception)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= Capture;
            var errors = logs.Count(l => l.type == "Error" || l.type == "Exception" || l.type == "Assert");
            var report = new Report { result = exception == null && errors == 0 && frames.Count == 12 && frames.All(f => f.created && f.applySucceeded) ? "PASS_EDITOR_ACTUAL_PREVIEW_ROUTE" : "FAIL_PRESERVED", error = exception?.ToString(), project = Project, unity = Application.unityVersion, graphics = SystemInfo.graphicsDeviceType.ToString(), template = "Assets/DevGame/S3/Content/Meshy/S3B/Characters/DerivedRunSampleMeshyS3B.prefab", route = "PlayMode S2CharacterPreview.Configure/ConfigureEquipment -> ShowPreview -> S2RenderClone.Create/RestoreBindPose/MakeRestPose -> actual RT; no network/server/player build", frameCount = frames.Count, skins = skins.ToArray(), logs = logs.ToArray(), frames = frames.ToArray(), sourceBones = skins.FirstOrDefault()?.bones ?? 0, sourceAnimatorCount = skins.FirstOrDefault()?.animatorCount ?? 0, cloneAnimatorCount = skins.LastOrDefault()?.animatorCount ?? -1 };
            File.WriteAllText(output + "/diagnostic.json", JsonUtility.ToJson(report, true) + "\n");
            SessionState.SetBool("S3BPreviewBindProbe", false);
            // Exit сначала штатно завершает PlayMode и его обычный OnDestroy.
            Debug.Log("S3B_PREVIEW_BIND_FINISHED " + report.result + " errors=" + errors + " frames=" + frames.Count);
            EditorApplication.Exit(exception == null ? 0 : 1);
        }
    }
}
