using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;
using DevGame.S1;
using Object = UnityEngine.Object;

namespace DevGame.S4.WorldContent.Editor
{
    // Явное копирование выбранной статической геометрии в НОВЫЙ input prefab. Авторская S3 не сохраняется.
    public static class S4LegacyCapture
    {
        const string InputFolder = "Assets/DevGame/S4/AuthoringInputs/";
        [MenuItem("DevGame/S4/Original world/Capture selected S3 GROUND into NEW input")]
        static void CaptureGround() => ChooseAndCapture("ground-only");
        [MenuItem("DevGame/S4/Original world/Capture selected S3 STRUCTURES into NEW input")]
        static void CaptureStructures() => ChooseAndCapture("static-structures");
        static void ChooseAndCapture(string role)
        {
            string path = EditorUtility.SaveFilePanelInProject("Новый неизменяемый статический input S4", "S3-" + role + "-001", "prefab", "Выберите новое имя в " + InputFolder, InputFolder.TrimEnd('/'));
            if (!string.IsNullOrEmpty(path)) CaptureStaticRoots(Selection.gameObjects, path, role);
        }
        public static void CaptureStaticRoots(GameObject[] selected, string prefabPath, string role)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                (role != "ground-only" && role != "static-structures") || selected == null || selected.Length == 0 ||
                !prefabPath.StartsWith(InputFolder, StringComparison.Ordinal) || !prefabPath.EndsWith(".prefab", StringComparison.Ordinal) ||
                prefabPath.Split('/', '\\').Contains("..")) throw new InvalidOperationException("S4_CAPTURE_EXPLICIT_STATIC_SELECTION_REQUIRED");
            for (int i = 0; i < SceneManager.sceneCount; i++) if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("S4_CAPTURE_UNSAVED_AUTHOR_SCENE");
            if (File.Exists(S4OriginalWorldAuthoring.ResolveAsset(prefabPath)) || File.Exists(S4OriginalWorldAuthoring.ResolveAsset(prefabPath + ".capture.json")))
                throw new InvalidOperationException("S4_CAPTURE_REFUSE_OVERWRITE " + prefabPath);
            var roots = selected.Distinct().Where(go => !selected.Any(other => other != go && go.transform.IsChildOf(other.transform))).ToArray();
            var sources = new List<CaptureSource>();
            foreach (var original in roots)
            {
                if (EditorUtility.IsPersistent(original) || string.IsNullOrWhiteSpace(original.scene.path) ||
                    original.GetComponentInParent<NetworkObject>() != null || original.GetComponentsInChildren<NetworkObject>(true).Length > 0 ||
                    original.GetComponentsInChildren<Rigidbody>(true).Length > 0 || original.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length > 0 ||
                    original.GetComponentsInChildren<Collider>(true).Any(c => !(c is BoxCollider) && !(c is MeshCollider)))
                    throw new InvalidOperationException("S4_CAPTURE_STATIC_SCENE_GEOMETRY_ONLY " + original.name);
                sources.Add(new CaptureSource { ScenePath = original.scene.path, SceneSha256 = S4OriginalWorldAuthoring.HashFile(S4OriginalWorldAuthoring.ResolveAsset(original.scene.path)),
                    GlobalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(original).ToString(), Hierarchy = PathOf(original.transform), WorldMatrix = original.transform.localToWorldMatrix });
            }
            Scene previous = SceneManager.GetActiveScene(), scratch = default;
            try
            {
                scratch = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive); SceneManager.SetActiveScene(scratch);
                var root = new GameObject("S3-static-" + role);
                for (int i = 0; i < roots.Length; i++)
                {
                    var source = roots[i]; var clone = Object.Instantiate(source); clone.name = i + "-" + source.name;
                    clone.transform.SetParent(root.transform, false);
                    Matrix4x4 world = source.transform.localToWorldMatrix;
                    Vector3 x = world.GetColumn(0), y = world.GetColumn(1), z = world.GetColumn(2);
                    if (Vector3.Dot(x, Vector3.Cross(y, z)) <= 0 || Mathf.Abs(Vector3.Dot(x.normalized, y.normalized)) > .00001f ||
                        Mathf.Abs(Vector3.Dot(x.normalized, z.normalized)) > .00001f || Mathf.Abs(Vector3.Dot(y.normalized, z.normalized)) > .00001f)
                        throw new InvalidOperationException("S4_CAPTURE_SHEARED_OR_MIRRORED_ROOT_REQUIRES_AUTHORED_NORMALIZATION " + source.name);
                    clone.transform.localPosition = world.GetColumn(3); clone.transform.localRotation = Quaternion.LookRotation(z, y);
                    clone.transform.localScale = new Vector3(x.magnitude, y.magnitude, z.magnitude);
                    // Из runtime объектов не переносится поведение, authority, секреты или сохранения.
                    foreach (var behaviour in clone.GetComponentsInChildren<MonoBehaviour>(true))
                        if (behaviour == null) throw new InvalidOperationException("S4_CAPTURE_SOURCE_MISSING_SCRIPT " + source.name);
                        else if (!(behaviour is S4ShelterStructure) && !(behaviour is S2BallisticSurface)) Object.DestroyImmediate(behaviour);
                    foreach (var component in clone.GetComponentsInChildren<Component>(true))
                        if (component != null && !(component is Transform) && !(component is MeshFilter) && !(component is MeshRenderer) &&
                            !(component is BoxCollider) && !(component is MeshCollider) && !(component is LODGroup) && !(component is S4ShelterStructure) && !(component is S2BallisticSurface)) Object.DestroyImmediate(component);
                    var inheritedSurface = source.GetComponentInParent<S2BallisticSurface>();
                    if (clone.GetComponent<S2BallisticSurface>() == null && inheritedSurface != null)
                    {
                        var surface = clone.AddComponent<S2BallisticSurface>(); surface.Kind = inheritedSurface.Kind; surface.ThicknessMetres = inheritedSurface.ThicknessMetres;
                    }
                    if (role == "static-structures" && clone.GetComponentsInChildren<S4ShelterStructure>(true).Length == 0)
                        clone.AddComponent<S4ShelterStructure>().StructureId = "legacy-s3/" + sources[i].GlobalObjectId;
                }
                string folder = Path.GetDirectoryName(S4OriginalWorldAuthoring.ResolveAsset(prefabPath)); Directory.CreateDirectory(folder); AssetDatabase.Refresh();
                if (PrefabUtility.SaveAsPrefabAsset(root, prefabPath) == null) throw new IOException("S4_CAPTURE_PREFAB_SAVE_FAILED");
                var receipt = new CaptureReceipt { Role = role, CreatedUtc = DateTime.UtcNow.ToString("O"), PrefabPath = prefabPath,
                    PrefabSha256 = S4OriginalWorldAuthoring.HashFile(S4OriginalWorldAuthoring.ResolveAsset(prefabPath)), Sources = sources.ToArray() };
                using var file = new FileStream(S4OriginalWorldAuthoring.ResolveAsset(prefabPath + ".capture.json"), FileMode.CreateNew);
                using var writer = new StreamWriter(file); writer.Write(JsonUtility.ToJson(receipt, true));
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (scratch.IsValid() && scratch.isLoaded) EditorSceneManager.CloseScene(scratch, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
            AssetDatabase.Refresh();
            Debug.Log("S4_STATIC_INPUT_CAPTURED " + prefabPath + "; authored source scene was not saved or moved");
        }
        static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;
        [Serializable] sealed class CaptureReceipt
        {
            public string Schema = "devgame-s4-legacy-static-capture-v1", Role, CreatedUtc, PrefabPath, PrefabSha256;
            public CaptureSource[] Sources;
            public string Note = "Snapshot of explicit static selection. For static-structures each selected root must represent one physical structure. Does not prove gap-free S3 ground apron, licenses or in-game verification";
        }
        [Serializable] sealed class CaptureSource
        {
            public string ScenePath, SceneSha256, GlobalObjectId, Hierarchy;
            public Matrix4x4 WorldMatrix;
        }
    }
}
