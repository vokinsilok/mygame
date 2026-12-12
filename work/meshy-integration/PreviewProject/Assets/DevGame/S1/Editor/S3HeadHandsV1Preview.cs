using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DevGame.S2.Content;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DevGame.S1.Editor
{
    /// <summary>Производственная примерка готовых prefab. Не игровой прогон и не доказательство T-гейта.</summary>
    public static class S3HeadHandsV1Preview
    {
        const string Project = "/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject";
        const string Root = "Assets/DevGame/S3/Content/HeadsHandsV1";
        const string Evidence = "/Users/vokinsilok/DevGame/work/meshy-integration/head-hands-v1/integration";
        const int Width = 960, Height = 640, Columns = 3, Rows = 5;
        [Serializable] sealed class Frame
        {
            public string file, kind;
            public float phase = -1;
            public Vector3 boundsCenter, boundsSize;
        }
        [Serializable] sealed class Report
        {
            public string createdUtc, unityVersion, graphicsDevice, scene, output;
            public string status = "editor-production-contact-sheet; not game verification";
            public bool completed, inGameVerified, ownerAccepted;
            public Vector3 templateBoundsCenter, templateBoundsSize, templateHeadBonePosition;
            public string helmetTemplate;
            public Vector3 helmetBoundsCenter, helmetBoundsSize;
            public int legacyHeadThreadTrianglesRemoved;
            public List<Frame> frames = new List<Frame>();
            public List<string> errors = new List<string>();
        }

        [MenuItem("DevGame/S3/Heads and hands V1/Render generated prefabs for fitting")]
        public static void Run()
        {
            if (Path.GetFullPath(Path.Combine(Application.dataPath, "..")).TrimEnd(Path.DirectorySeparatorChar) != Project)
                throw new InvalidOperationException("HEAD_HANDS_PREVIEW_ISOLATED_PROJECT_REQUIRED");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) throw new InvalidOperationException("HEAD_HANDS_PREVIEW_GRAPHICS_REQUIRED");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("HEAD_HANDS_PREVIEW_UNSAVED_SCENE");
            string[] args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-headHandsConfig");
            if (index >= 0 && index + 1 >= args.Length) throw new InvalidDataException("HEAD_HANDS_CONFIG_ARGUMENT");
            string configPath = index >= 0 ? args[index + 1] : Path.Combine(Project, "HEAD_HANDS_V1.json");
            if (!Path.IsPathRooted(configPath)) configPath = Path.Combine(Project, configPath);
            var config = JsonUtility.FromJson<S3HeadHandsV1Builder.Settings>(File.ReadAllText(configPath));
            if (config == null || string.IsNullOrEmpty(config.outputScene) || !config.outputScene.StartsWith(Root + "/", StringComparison.Ordinal) || !config.outputScene.EndsWith(".unity", StringComparison.Ordinal) || config.outputScene.Contains("..") || config.outputScene.Contains('\\'))
                throw new InvalidDataException("HEAD_HANDS_PREVIEW_GENERATED_SCENE_PATH");
            string output = Path.Combine(Evidence, "editor-review-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")); Directory.CreateDirectory(output);
            var report = new Report { createdUtc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion, graphicsDevice = SystemInfo.graphicsDeviceName, scene = config.outputScene, output = output };
            GameObject characterTemplate = null, helmetTemplate = null;
            Scene preview = default; RenderTexture target = null; Texture2D sheet = null;
            RenderTexture previous = RenderTexture.active; var meshes = new List<Mesh>();
            Application.LogCallback log = (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) report.errors.Add(message); };
            Application.logMessageReceived += log;
            try
            {
                // Открытие только для asset references; оригинальная сцена не изменяется и не сохраняется.
                Scene bound = SceneManager.GetSceneByPath(config.outputScene); bool closeBound = !bound.IsValid() || !bound.isLoaded;
                if (closeBound) bound = EditorSceneManager.OpenScene(config.outputScene, OpenSceneMode.Additive);
                try
                {
                    var presentations = bound.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<S2PresentationController>(true)).ToArray();
                    if (presentations.Length != 1) throw new InvalidOperationException("HEAD_HANDS_PREVIEW_EXPECT_ONE_PRESENTATION");
                    characterTemplate = presentations[0].CharacterTemplate; helmetTemplate = presentations[0].Helmet;
                }
                finally { if (closeBound) EditorSceneManager.CloseScene(bound, true); }
                if (characterTemplate == null || helmetTemplate == null) throw new InvalidOperationException("HEAD_HANDS_PREVIEW_TEMPLATE_MISSING");
                preview = EditorSceneManager.NewPreviewScene();
                var stage = new GameObject("Head and hands production inspection"); SceneManager.MoveGameObjectToScene(stage, preview);
                var cameraObject = new GameObject("Inspection camera"); cameraObject.transform.SetParent(stage.transform, false);
                var camera = cameraObject.AddComponent<Camera>(); camera.scene = preview;
                camera.nearClipPlane = .01f; camera.farClipPlane = 20; camera.fieldOfView = 40;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.16f, .18f, .20f);
                camera.allowHDR = false; camera.allowMSAA = true; camera.aspect = (float)Width / Height;
                for (int i = 0; i < 3; i++)
                {
                    var node = new GameObject("Inspection light " + i); node.transform.SetParent(stage.transform, false);
                    var light = node.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = i == 0 ? 1.2f : .55f; light.shadows = LightShadows.None;
                    node.transform.rotation = Quaternion.Euler(i == 0 ? new Vector3(35, -25, 0) : i == 1 ? new Vector3(10, 120, 0) : new Vector3(0, 180, 0));
                }
                target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; target.Create(); camera.targetTexture = target;
                sheet = new Texture2D(Width * Columns, Height * Rows, TextureFormat.RGBA32, false);
                var background = new Color32[Width * Columns * Height * Rows];
                for (int i = 0; i < background.Length; i++) background[i] = new Color32(35, 39, 43, 255);
                sheet.SetPixels32(background);
                // Geometry-only copy: ни S2AvatarCosmetics, ни его runtime OnDestroy здесь не создаются.
                var body = S2RenderClone.Create(characterTemplate, stage.transform);
                S2RenderClone.RestoreBindPose(body);
                var templateBounds = S2RenderClone.Bounds(body); report.templateBoundsCenter = templateBounds.center; report.templateBoundsSize = templateBounds.size;
                var bone = S2RenderClone.FindBone(body.transform, "jnt_head") ?? throw new InvalidOperationException("HEAD_HANDS_PREVIEW_HEAD_BONE_MISSING");
                report.templateHeadBonePosition = bone.position;
                // Статический resolver не добавляет косметический Mono; cleanup остаётся Editor-safe.
                Vector3 forward = S2AvatarCosmetics.FaceForward(body), up = body.transform.up;
                report.legacyHeadThreadTrianglesRemoved=RemoveOldHead(body, meshes);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Resources/DevGame/HeadsV1/Male.prefab") ?? throw new InvalidOperationException("HEAD_HANDS_PREVIEW_RESOURCE_MISSING");
                var head = (GameObject)PrefabUtility.InstantiatePrefab(prefab, bone);
                head.transform.localPosition = Vector3.zero; head.transform.rotation = Quaternion.LookRotation(forward, up); head.transform.localScale = CounterScale(bone.lossyScale);
                var visual = head.GetComponent<TexturedAvatarHead>();
                if (visual == null || !visual.IsReady) throw new InvalidOperationException("HEAD_HANDS_PREVIEW_RESOURCE_NOT_READY");
                visual.Configure(Color.white, 0, false); ForceLod0(head);
                Bounds bounds = S2RenderClone.Bounds(head);
                FrameHead(camera, bounds, forward, up); Capture(camera, sheet, report, output, "head-front.png", "head front", -1, bounds);
                FrameHead(camera, bounds, Vector3.Cross(up, forward).normalized, up); Capture(camera, sheet, report, output, "head-side.png", "head side", -1, bounds);
                var helmet = S2RenderClone.Create(helmetTemplate, bone);
                helmet.transform.position = bone.position + up * .065f; helmet.transform.rotation = Quaternion.LookRotation(-forward, up); helmet.transform.localScale = CounterScale(bone.lossyScale);
                HideLowerTemplateLods(helmet); visual.SetHairCovered(true);
                var helmetBounds = S2RenderClone.Bounds(helmet);
                report.helmetTemplate = AssetDatabase.GetAssetPath(helmetTemplate);
                report.helmetBoundsCenter = helmetBounds.center; report.helmetBoundsSize = helmetBounds.size;
                bounds.Encapsulate(helmetBounds);
                FrameHead(camera, bounds, forward, up); Capture(camera, sheet, report, output, "head-helmet-front.png", "helmet base hair front", -1, bounds);
                FrameHead(camera, bounds, Vector3.Cross(up, forward).normalized, up); Capture(camera, sheet, report, output, "head-helmet-side.png", "helmet base hair side", -1, bounds);
                Object.DestroyImmediate(body);
                camera.transform.localPosition = Vector3.zero; camera.transform.localRotation = Quaternion.identity; camera.fieldOfView = 60; camera.nearClipPlane = .1f;
                foreach (string template in new[] { "Food", "Water", "Medkit" })
                {
                    var heldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Generated/Held/Held" + template + ".prefab") ?? throw new InvalidOperationException("HEAD_HANDS_PREVIEW_HELD_MISSING " + template);
                    var held = (GameObject)PrefabUtility.InstantiatePrefab(heldPrefab, camera.transform);
                    try
                    {
                        var motion = held.GetComponent<S2UsePresentation>() ?? throw new InvalidOperationException("HEAD_HANDS_PREVIEW_MOTION_MISSING");
                        // ForceLOD только в несохранённой сцене: весь production-показ использует действительные LOD0 mesh.
                        foreach (var lod in held.GetComponentsInChildren<LODGroup>(true)) if (lod.enabled) lod.ForceLOD(0);
                        foreach (float phase in new[] { 0f, .5f, 1f })
                        {
                            motion.SetProgress(phase); bounds = S2RenderClone.Bounds(held);
                            Capture(camera, sheet, report, output, template.ToLowerInvariant() + "-t" + (phase * 100).ToString("000") + ".png", template, phase, bounds);
                        }
                    }
                    finally { Object.DestroyImmediate(held); }
                }
                sheet.Apply(); File.WriteAllBytes(Path.Combine(output, "contact-sheet.png"), sheet.EncodeToPNG());
                report.completed = report.errors.Count == 0;
                Debug.Log("HEAD_HANDS_V1_EDITOR_REVIEW " + output + "; editor-only, game verification pending");
            }
            catch (Exception error) { report.errors.Add(error.ToString()); throw; }
            finally
            {
                Application.logMessageReceived -= log; RenderTexture.active = previous;
                if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
                foreach (var mesh in meshes) if (mesh != null) Object.DestroyImmediate(mesh);
                if (target != null) { target.Release(); Object.DestroyImmediate(target); }
                if (sheet != null) Object.DestroyImmediate(sheet);
                File.WriteAllText(Path.Combine(output, "REVIEW.json"), JsonUtility.ToJson(report, true) + "\n");
            }
        }
        static Vector3 CounterScale(Vector3 scale) => new Vector3(1 / Mathf.Max(.0001f, Mathf.Abs(scale.x)), 1 / Mathf.Max(.0001f, Mathf.Abs(scale.y)), 1 / Mathf.Max(.0001f, Mathf.Abs(scale.z)));
        static void ForceLod0(GameObject root) { foreach (var lod in root.GetComponentsInChildren<LODGroup>(true)) lod.ForceLOD(0); }
        static int RemoveOldHead(GameObject body, List<Mesh> owned)
        {
            int removed=0;var head=S2RenderClone.FindBone(body.transform,"jnt_head");
            foreach (var renderer in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var source = renderer.sharedMesh;
                if (source == null || !source.isReadable) throw new InvalidOperationException("HEAD_HANDS_PREVIEW_BODY_MESH_READABLE");
                var materials = renderer.sharedMaterials; var mesh = Object.Instantiate(source); owned.Add(mesh);
                for (int slot = 0; slot < Mathf.Min(materials.Length, mesh.subMeshCount); slot++)
                {
                    string name = materials[slot] == null ? "" : materials[slot].name;
                    if (name.StartsWith("MI_fac_20_00_a", StringComparison.Ordinal) || name.StartsWith("MI_hea_sta_17_b_04", StringComparison.Ordinal) || name.StartsWith("MI_fac_20_00_mas_01_a_02", StringComparison.Ordinal)) mesh.SetTriangles(Array.Empty<int>(), slot, false);
                }
                removed+=S2AvatarCosmetics.RemoveLegacyHeadThreads(source,mesh,renderer,head);
                mesh.RecalculateBounds(); renderer.sharedMesh = mesh;
            }
            return removed;
        }
        static void HideLowerTemplateLods(GameObject root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                for (var node = renderer.transform; node != null && node != root.transform; node = node.parent)
                    if (node.name.EndsWith("_LOD1", StringComparison.Ordinal) || node.name.EndsWith("_LOD2", StringComparison.Ordinal)) { renderer.enabled = false; break; }
        }
        static void FrameHead(Camera camera, Bounds bounds, Vector3 direction, Vector3 up)
        {
            camera.fieldOfView = 40; camera.nearClipPlane = .01f;
            float distance = Mathf.Max(.35f, bounds.size.magnitude * .56f / Mathf.Sin(camera.fieldOfView * .5f * Mathf.Deg2Rad));
            camera.transform.position = bounds.center + direction * distance; camera.transform.rotation = Quaternion.LookRotation(bounds.center - camera.transform.position, up);
        }
        static void Capture(Camera camera, Texture2D sheet, Report report, string output, string file, string kind, float phase, Bounds bounds)
        {
            var pixels = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            try
            {
                camera.Render(); RenderTexture.active = camera.targetTexture;
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, file), pixels.EncodeToPNG());
                int index = report.frames.Count;
                if (index >= Columns * Rows) throw new InvalidOperationException("HEAD_HANDS_PREVIEW_CONTACT_SHEET_CAPACITY");
                sheet.SetPixels32(index % Columns * Width, (Rows - 1 - index / Columns) * Height, Width, Height, pixels.GetPixels32());
                report.frames.Add(new Frame { file = file, kind = kind, phase = phase, boundsCenter = bounds.center, boundsSize = bounds.size });
            }
            finally { Object.DestroyImmediate(pixels); }
        }
    }
}
