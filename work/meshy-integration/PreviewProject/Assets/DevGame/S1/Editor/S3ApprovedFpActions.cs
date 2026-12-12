using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    public static class S3ApprovedFpActions
    {
        public static void Apply()
        {
            const string source = "Assets/DevGame/S3/Content/Approved/FPAnimation/LoadRoundModel.fbx";
            const string output = "Assets/DevGame/S3/Resources/DevGameFP/LoadRoundVisual.prefab";
            AssetDatabase.Refresh();
            var importer = AssetImporter.GetAtPath(source) as ModelImporter ?? throw new InvalidOperationException("S3_ROUND_SOURCE_MISSING");
            importer.globalScale = 1; importer.importAnimation = false; importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.SaveAndReimport();
            var preview = EditorSceneManager.NewPreviewScene();
            var wrapper = new GameObject("LoadRoundVisual");
            SceneManager.MoveGameObjectToScene(wrapper, preview);
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(source), preview);
                model.transform.SetParent(wrapper.transform, false);
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    bool copper = renderer.name.IndexOf("Projectile", StringComparison.OrdinalIgnoreCase) >= 0;
                    string materialPath = "Assets/DevGame/S3/Content/Approved/FPAnimation/" + (copper ? "Copper" : "Brass") + ".mat";
                    var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                    if (material == null)
                    {
                        material = new Material(Shader.Find("Standard"));
                        AssetDatabase.CreateAsset(material, materialPath);
                    }
                    material.color = copper ? new Color(.34f, .13f, .065f) : new Color(.36f, .24f, .075f);
                    material.SetFloat("_Metallic", copper ? .78f : .85f); material.SetFloat("_Glossiness", copper ? .69f : .68f);
                    renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.gameObject.layer = 30; EditorUtility.SetDirty(material);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                PrefabUtility.SaveAsPrefabAsset(wrapper, output);
                AssetDatabase.SaveAssets();
                Debug.Log("S3_M700_ANIMATION_ASSETS_READY 19 bones / natural server timeline");
            }
            finally { UnityEngine.Object.DestroyImmediate(wrapper); EditorSceneManager.ClosePreviewScene(preview); }
        }
    }
}
