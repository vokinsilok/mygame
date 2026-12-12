using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DevGame.S2.Content;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    // Один Medkit, только представление в руках. Сервер/action timers/use phase не меняются.
    public static class S3MeshyMedkitHeldBuilder
    {
        const string IsolatedProject = "/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject";
        const string ScenePath = "Assets/DevGame/S3/Scenes/S3_Meshy.unity";
        const string LegacyPrefab = "Assets/DevGame/S2/Content/Generated/HeldMedkit.prefab";
        public const string VisualPath = "Assets/DevGame/S3/Content/Meshy/medical_pouch-v1/Generated/Prefabs/Visual.prefab";
        public const string HeldPath = "Assets/DevGame/S3/Content/Meshy/medical_pouch-v1/Generated/Prefabs/HeldMedkitGameplay.prefab";
        const string SettingsPath = "MESHY_MEDKIT_HELD.json";

        [Serializable] sealed class Settings
        {
            public float[] visualLocalPosition = { 0, 0, 0 };
            public float[] visualLocalEuler = { 0, 0, 0 };
            public float[] visualLocalScale = { 1, 1, 1 };
        }
        [Serializable] sealed class Report
        {
            public string createdUtc, unityVersion, scene, sceneBeforeSHA256, sourcePrefab, sourceBeforeSHA256, visual, visualSHA256, held, heldSHA256;
            public string itemRoot, leftArm, rightArm, pose;
            public Vector3 itemRootPosition, itemRootEuler, itemRootScale, visualPosition, visualEuler, visualScale;
            public Vector3 lod0SizeInHeldFrame;
            public int disabledLegacyRenderers;
            public bool sourceUnchanged, fallbackMedkitUnchanged, otherOverridesUnchanged;
            public bool legacyStaticArms = true, inGameVerified, ownerAccepted;
        }

        public static void PrepareAndBuildR3()
        {
            S3MeshyPreviewBuilder.Prepare();
            S3MeshyPoseFit.Run();
            Run();
            S3MeshySceneContractAudit.Run();
            S3MeshyPreviewBuilder.BuildMac();
        }

        [MenuItem("DevGame/S3/Meshy/Build Medkit held override in isolated copy")]
        public static void Run()
        {
            if (Path.GetFullPath(Path.Combine(Application.dataPath, "..")).TrimEnd(Path.DirectorySeparatorChar) != IsolatedProject)
                throw new InvalidOperationException("MESHY_MEDKIT_ISOLATED_PROJECT_REQUIRED");
            foreach (var scene in Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt))
                if (scene.isDirty) throw new InvalidOperationException("MESHY_MEDKIT_UNSAVED_SCENE " + scene.path);
            var settings = File.Exists(SettingsPath) ? JsonUtility.FromJson<Settings>(File.ReadAllText(SettingsPath)) : new Settings();
            var visualPosition = Vector(settings.visualLocalPosition); var visualEuler = Vector(settings.visualLocalEuler); var visualScale = Vector(settings.visualLocalScale);
            if (visualScale.x <= 0 || visualScale.y <= 0 || visualScale.z <= 0) throw new InvalidDataException("MESHY_MEDKIT_SCALE");
            var visual = AssetDatabase.LoadAssetAtPath<GameObject>(VisualPath) ?? throw new InvalidOperationException("MESHY_MEDKIT_IMPORT_VISUAL_FIRST " + VisualPath);
            string sceneBefore = Hash(ScenePath), visualHash = Hash(VisualPath);
            var sceneCopy = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var games = sceneCopy.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<S1Game>(true)).ToArray();
            if (games.Length != 1) throw new InvalidOperationException("MESHY_MEDKIT_EXPECT_ONE_GAME");
            var presentation = games[0].GetComponent<S2PresentationController>() ?? throw new InvalidOperationException("MESHY_MEDKIT_PRESENTATION_MISSING");
            var fallback = presentation.Medkit;
            string sourcePath = AssetDatabase.GetAssetPath(fallback);
            if (sourcePath != LegacyPrefab) throw new InvalidOperationException("MESHY_MEDKIT_UNREVIEWED_SOURCE " + sourcePath);
            string sourceHash = Hash(sourcePath);
            var otherEntries = (presentation.HeldPrefabOverrides ?? Array.Empty<S2PresentationController.HeldPrefabOverride>()).Where(e => e == null || e.Template != S1ItemTemplate.Medkit).ToArray();
            var instance = PrefabUtility.LoadPrefabContents(sourcePath);
            var report = new Report { createdUtc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion, scene = ScenePath, sceneBeforeSHA256 = sceneBefore, sourcePrefab = sourcePath, sourceBeforeSHA256 = sourceHash, visual = VisualPath, visualSHA256 = visualHash, held = HeldPath };
            try
            {
                var motion = instance.GetComponent<S2UsePresentation>() ?? throw new InvalidOperationException("MESHY_MEDKIT_USE_COMPONENT");
                if (motion.ItemRoot == null || motion.ItemRoot.parent != instance.transform || motion.ItemRoot.name != "Medkit" ||
                    motion.LeftArm == null || motion.LeftArm.parent != instance.transform || motion.LeftArm.name != "LeftArm_LOD0" ||
                    motion.RightArm == null || motion.RightArm.parent != instance.transform || motion.RightArm.name != "RightArm_LOD0" || motion.Pose != S2UsePresentation.UsePose.Treat)
                    throw new InvalidOperationException("MESHY_MEDKIT_LEGACY_CONTRACT_CHANGED");
                // Ссылки и базовые TRS motion остаются прежними: SetProgress/ResetPose продолжает двигать эти узлы.
                report.itemRoot = motion.ItemRoot.name; report.leftArm = motion.LeftArm.name; report.rightArm = motion.RightArm.name; report.pose = motion.Pose.ToString();
                report.itemRootPosition = motion.ItemRoot.localPosition; report.itemRootEuler = motion.ItemRoot.localEulerAngles; report.itemRootScale = motion.ItemRoot.localScale;
                var oldRenderers = motion.ItemRoot.GetComponentsInChildren<MeshRenderer>(true);
                if (oldRenderers.Length == 0) throw new InvalidOperationException("MESHY_MEDKIT_LEGACY_GEOMETRY_MISSING");
                foreach (var group in motion.ItemRoot.GetComponentsInChildren<LODGroup>(true)) group.enabled = false;
                foreach (var renderer in oldRenderers) renderer.enabled = false;
                report.disabledLegacyRenderers = oldRenderers.Length;

                // Импортированный Visual/GeometryPose/FBXroot100 не переписывается: поза добавляется отдельным узлом.
                var pose = new GameObject("Meshy Medkit held pose").transform; pose.SetParent(motion.ItemRoot, false);
                pose.localPosition = visualPosition; pose.localRotation = Quaternion.Euler(visualEuler); pose.localScale = visualScale;
                var replacement = (GameObject)PrefabUtility.InstantiatePrefab(visual, pose);
                replacement.name = "Meshy Medkit visual";
                foreach (var node in replacement.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = motion.ItemRoot.gameObject.layer;
                report.visualPosition = pose.localPosition; report.visualEuler = pose.localEulerAngles; report.visualScale = pose.localScale;
                var lod = replacement.GetComponent<LODGroup>() ?? throw new InvalidOperationException("MESHY_MEDKIT_LOD_REQUIRED");
                var high = lod.GetLODs().FirstOrDefault().renderers;
                if (high == null || high.Length == 0) throw new InvalidOperationException("MESHY_MEDKIT_LOD0_REQUIRED");
                var bounds = MeshBoundsInFrame(high, instance.transform); report.lod0SizeInHeldFrame = bounds.size;
                float longest = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                if (longest < .18f || longest > .28f) throw new InvalidOperationException("MESHY_MEDKIT_HELD_METERS actual=" + bounds.size + "; expected longest around .22m");
                if (PrefabUtility.SaveAsPrefabAsset(instance, HeldPath) == null) throw new IOException("MESHY_MEDKIT_PREFAB_SAVE");
            }
            finally { PrefabUtility.UnloadPrefabContents(instance); }
            var held = AssetDatabase.LoadAssetAtPath<GameObject>(HeldPath) ?? throw new InvalidOperationException("MESHY_MEDKIT_HELD_MISSING");
            presentation.HeldPrefabOverrides = otherEntries.Concat(new[] { new S2PresentationController.HeldPrefabOverride { Template = S1ItemTemplate.Medkit, Prefab = held } }).ToArray();
            report.fallbackMedkitUnchanged = presentation.Medkit == fallback;
            report.otherOverridesUnchanged = presentation.HeldPrefabOverrides.Where(e => e == null || e.Template != S1ItemTemplate.Medkit).SequenceEqual(otherEntries);
            report.sourceUnchanged = Hash(sourcePath) == sourceHash && Hash(VisualPath) == visualHash;
            if (!report.sourceUnchanged || !report.fallbackMedkitUnchanged || !report.otherOverridesUnchanged) throw new InvalidOperationException("MESHY_MEDKIT_PRESERVATION_FAILED");
            EditorUtility.SetDirty(presentation);
            if (!EditorSceneManager.SaveScene(sceneCopy, ScenePath)) throw new IOException("MESHY_MEDKIT_SCENE_SAVE");
            AssetDatabase.SaveAssets(); report.heldSHA256 = Hash(HeldPath);
            Directory.CreateDirectory("MeshyPreviewEvidence"); File.WriteAllText("MeshyPreviewEvidence/MEDKIT_HELD_RESULT.json", JsonUtility.ToJson(report, true) + "\n");
            Debug.Log("MESHY_MEDKIT_HELD_WRITTEN " + HeldPath + "; only Medkit override; legacy static arms retained; native use/phase/pose review pending");
        }

        static Vector3 Vector(float[] values)
        {
            if (values == null || values.Length != 3 || values.Any(v => float.IsNaN(v) || float.IsInfinity(v))) throw new InvalidDataException("MESHY_MEDKIT_VECTOR");
            return new Vector3(values[0], values[1], values[2]);
        }
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
        static Bounds MeshBoundsInFrame(Renderer[] renderers, Transform frame)
        {
            var bounds = new Bounds(); bool first = true;
            foreach (var renderer in renderers)
            {
                var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh ?? throw new InvalidOperationException("MESHY_MEDKIT_STATIC_MESH");
                foreach (int x in new[] { -1, 1 }) foreach (int y in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                {
                    var point = frame.InverseTransformPoint(renderer.transform.TransformPoint(mesh.bounds.center + Vector3.Scale(mesh.bounds.extents, new Vector3(x, y, z))));
                    if (first) { bounds = new Bounds(point, Vector3.zero); first = false; } else bounds.Encapsulate(point);
                }
            }
            return bounds;
        }
    }
}
