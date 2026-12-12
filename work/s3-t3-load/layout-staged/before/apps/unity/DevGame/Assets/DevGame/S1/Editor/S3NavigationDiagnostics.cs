using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    // Только явный QA вызов: чтение сцены/physics bounds, без сохранения Unity assets.
    public static class S3NavigationDiagnostics
    {
        const string Repository = "/Users/vokinsilok/DevGame";
        const string Project = Repository + "/apps/unity/DevGame";
        static object V(Vector3 p) => new { x = p.x, y = p.y, z = p.z };
        static string Hierarchy(Transform t)
        {
            string path = t.name + "[" + t.GetSiblingIndex() + "]";
            while (t.parent != null) { t = t.parent; path = t.name + "[" + t.GetSiblingIndex() + "]/" + path; }
            return "/" + path;
        }
        static Dictionary<string, string> Hashes()
        {
            return new[] { S2Builder.ScenePath, S3Builder.ScenePath, S3ApprovedVisualBuilder.ScenePath }
                .ToDictionary(p => p, p => {
                    using (var sha = SHA256.Create())
                        return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Project, p))))
                            .Replace("-", "").ToLowerInvariant();
                }, StringComparer.Ordinal);
        }
        static void AssertHashes(Dictionary<string, string> before, Dictionary<string, string> after)
        {
            if (before.Any(p => !after.TryGetValue(p.Key, out var value) || value != p.Value))
                throw new InvalidOperationException("S3_NAV_PROTECTED_SCENE_CHANGED");
        }
        public static void Dump() => DumpTo("scene-colliders.json", -5);
        public static void DumpSouth() => DumpTo("scene-colliders-south.json", -20);
        static void DumpTo(string outputName, int minZ)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Path.GetFullPath(Application.dataPath) != Project + "/Assets")
                throw new InvalidOperationException("S3_NAV_EXACT_EDITOR_PROJECT_REQUIRED");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("S3_NAV_DIRTY_SCENE");
            string output = Path.Combine(Repository, "work/s3-t3-navigation", outputName);
            if (File.Exists(output) || Directory.Exists(output)) throw new IOException("S3_NAV_OUTPUT_EXISTS");
            var before = Hashes();
            var rows = new List<object>();
            try
            {
                var scene = EditorSceneManager.OpenScene(S3ApprovedVisualBuilder.ScenePath, OpenSceneMode.Single);
                if (!scene.IsValid() || !scene.isLoaded) throw new InvalidOperationException("S3_NAV_SCENE_NOT_LOADED");
                Physics.SyncTransforms();
                var colliders = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Collider>(true))
                    .Where(c => c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy && c.gameObject.scene == scene)
                    .OrderBy(c => Hierarchy(c.transform), StringComparer.Ordinal);
                foreach (var c in colliders)
                {
                    var b = c.bounds;
                    if (new[] { b.min.x, b.min.y, b.min.z, b.max.x, b.max.y, b.max.z }.Any(v => float.IsNaN(v) || float.IsInfinity(v)))
                        throw new InvalidOperationException("S3_NAV_NONFINITE_BOUNDS");
                    if (b.max.x < -18 || b.min.x > 18 || b.max.z < minZ || b.min.z > 22) continue;
                    var t = c.transform; var r = t.rotation; var box = c as BoxCollider;
                    rows.Add(new { path = Hierarchy(t), type = c.GetType().Name, layer = c.gameObject.layer,
                        layer_name = LayerMask.LayerToName(c.gameObject.layer),
                        component_index = Array.IndexOf(c.gameObject.GetComponents<Collider>(), c),
                        collision_type = c.attachedRigidbody == null ? "static" : c.attachedRigidbody.isKinematic ? "kinematic" : "dynamic",
                        min = V(b.min), max = V(b.max), center = V(b.center), size = V(b.size),
                        box = box == null ? null : new { center = V(box.center), size = V(box.size) },
                        transform = new { position = V(t.position), rotation = new { x = r.x, y = r.y, z = r.z, w = r.w }, lossyScale = V(t.lossyScale) } });
                }
                if (scene.isDirty) throw new InvalidOperationException("S3_NAV_SCENE_DIRTIED_DURING_READ");
                var after = Hashes(); AssertHashes(before, after);
                var payload = new { scene = scene.path, author_sha_before = before, author_sha_after = after,
                    selection = new { min_x = -18, max_x = 18, min_z = minZ, max_z = 22, y_unfiltered = true }, colliders = rows };
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                using (var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(file, new UTF8Encoding(false)))
                    writer.Write(JsonConvert.SerializeObject(payload, Formatting.Indented));
            }
            finally { AssertHashes(before, Hashes()); }
            Debug.Log("S3_NAV_COLLIDERS count=" + rows.Count + " path=" + output);
        }
    }
}
