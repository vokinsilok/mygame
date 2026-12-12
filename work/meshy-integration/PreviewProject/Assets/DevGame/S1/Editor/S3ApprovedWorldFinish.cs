using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.S1.Editor
{
    public static class S3ApprovedWorldFinish
    {
        const string Environment = "Assets/DevGame/S3/Content/Approved/EnvironmentV5/";
        const string Materials = "Packages/com.devgame.realism-sample/Ready/Materials/";
        [Serializable] sealed class Fields { public float[] groundMacroMeanLinearRGB; }
        static string Hash(string path)
        { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }

        public static void BuildMac()
        {
            foreach (var scene in Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount).Select(UnityEngine.SceneManagement.SceneManager.GetSceneAt))
                if (scene.isDirty) throw new InvalidOperationException("S3_FINISH_UNSAVED_SCENE");
            string author = Hash(S3Builder.ScenePath), s2 = Hash(S2Builder.ScenePath);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var sceneCopy = EditorSceneManager.OpenScene(S3ApprovedVisualBuilder.ScenePath, OpenSceneMode.Single);
            var game = UnityEngine.Object.FindFirstObjectByType<S1Game>() ?? throw new InvalidOperationException("S3_FINISH_GAME_MISSING");
            var parameters = JsonUtility.FromJson<Fields>(File.ReadAllText(Environment + "SourceContract/FIELD_PARAMETERS.json"));
            var ground = AssetDatabase.LoadAssetAtPath<Material>(Environment + "Materials/Yard_GravelWet_V5.mat");
            if (ground == null || parameters?.groundMacroMeanLinearRGB?.Length != 3) throw new InvalidOperationException("S3_FINISH_GROUND_BINDING_MISSING");
            ground.SetVector("_MacroMean", new Vector4(parameters.groundMacroMeanLinearRGB[0], parameters.groundMacroMeanLinearRGB[1], parameters.groundMacroMeanLinearRGB[2], 1));
            EditorUtility.SetDirty(ground); AssetDatabase.SaveAssetIfDirty(ground);

            if (!sceneCopy.GetRootGameObjects().Any(o => o.name == "VIS · finished service presentation"))
            {
                var timber = AssetDatabase.LoadAssetAtPath<Material>(Materials + "Prop_WeatheredTimber.mat");
                var steel = AssetDatabase.LoadAssetAtPath<Material>(Materials + "Prop_BareSteel.mat");
                var paint = AssetDatabase.LoadAssetAtPath<Material>(Materials + "Prop_FadedTealPaint.mat");
                if (timber == null || steel == null || paint == null) throw new InvalidOperationException("S3_FINISH_PROP_MATERIAL_MISSING");
                var services = sceneCopy.GetRootGameObjects().FirstOrDefault(o => o.name.StartsWith("S3 — хозяйственный", StringComparison.Ordinal));
                if (services == null) throw new InvalidOperationException("S3_FINISH_SERVICES_MISSING");
                foreach (Transform station in services.transform)
                {
                    if (station.position.z > 24) continue;
                    foreach (var renderer in station.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var filter = renderer.GetComponent<MeshFilter>();
                        if (filter == null) continue;
                        var mesh = filter.sharedMesh;
                        if (mesh == null || mesh.name != "Cube") continue;
                        string name = renderer.name;
                        renderer.sharedMaterial = name.Contains("Козырёк") || name.Contains("Тумба") || name.Contains("шкаф") ? paint : name.Contains("Прилавок") || name.Contains("Настил") ? timber : steel;
                    }
                    foreach (var board in station.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Основа таблички").ToArray())
                    {
                        var parent = board.parent;
                        Vector3 original = board.localPosition;
                        var labels = parent.GetComponentsInChildren<TextMesh>(true).Where(t => t.transform.parent == parent && Mathf.Abs(t.transform.localPosition.y - original.y) < .02f).ToArray();
                        var group = new GameObject("VIS · табличка услуги").transform;
                        group.SetParent(parent, false); group.localPosition = original;
                        board.SetParent(group, true);
                        foreach (var label in labels) label.transform.SetParent(group, true);
                        group.localScale = Vector3.one * .35f;
                        group.localPosition = new Vector3(original.x, 1.28f, original.z);
                        // Two short mounts tie the plate to the counter instead
                        // of leaving a large label floating above the NPC.
                        foreach (float side in new[] { -.38f, .38f })
                        {
                            var mount = GameObject.CreatePrimitive(PrimitiveType.Cube); mount.name = "Крепление таблички";
                            mount.transform.SetParent(parent, false); mount.transform.localPosition = new Vector3(original.x + side, 1.10f, original.z);
                            mount.transform.localScale = new Vector3(.025f, .22f, .025f); mount.GetComponent<Renderer>().sharedMaterial = steel;
                            UnityEngine.Object.DestroyImmediate(mount.GetComponent<Collider>());
                        }
                    }
                }
                foreach (var text in game.spawnA.root.GetComponentsInChildren<TextMesh>(true))
                    if (Mathf.Abs(text.transform.position.x) < 24 && text.transform.position.z > -20 && text.transform.position.z < 24)
                        text.gameObject.SetActive(false);
                new GameObject("VIS · finished service presentation");
                EditorSceneManager.MarkSceneDirty(sceneCopy);
                if (!EditorSceneManager.SaveScene(sceneCopy, S3ApprovedVisualBuilder.ScenePath)) throw new IOException("S3_FINISH_VIS_SAVE_FAILED");
            }
            if (Hash(S3Builder.ScenePath) != author || Hash(S2Builder.ScenePath) != s2) throw new InvalidOperationException("S3_FINISH_PROTECTED_SCENE_CHANGED");
            Debug.Log("S3_VIS_FINISHED environment=5.1 physical_service_plates=true author_sha256=" + author);
            S3Builder.BuildMacClient();
        }
    }
}
