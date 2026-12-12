using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.VisualSlice.EditorTools
{
    // Отдельный диагностический пакет: принятый исходник и сцена остаются неизменными.
    public static class OwnerKolyaRigValidation
    {
        public const string Root = "Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRigV1";
        public const string Model = Root + "/OwnerKolyaHumanoid.fbx";
        public const string Scene = "Assets/DevGame/VisualSlice/Scenes/OwnerKolyaRigValidation.unity";
        public static string Output => Path.GetFullPath("../../../work/model-porting/owner-kolya-rig-v1");

        public static void Create()
        {
            if (EditorApplication.isPlaying || EditorSceneManager.GetActiveScene().isDirty || File.Exists(Scene) || File.Exists(Model))
                throw new InvalidOperationException("RIG_CLEAN_NEW_TARGET_REQUIRED");
            Directory.CreateDirectory(Root);
            AssetDatabase.Refresh();
            if (!AssetDatabase.CopyAsset(OwnerKolyaBuilder.ModelPath, Model)) throw new InvalidOperationException("RIG_COPY_FAILED");
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            var auto = (ModelImporter)AssetImporter.GetAtPath(OwnerKolyaBuilder.Root + "/RigCompatibility/HumanoidCandidate.fbx");
            var description = auto.humanDescription;
            var before = description.human.Select(h => new { h.humanName, h.boneName }).ToArray();
            var human = description.human;
            for (int n = 0; n < human.Length; n++)
            {
                var h = human[n];
                if (h.humanName.Contains(" Thumb ")) continue;
                if (!new[] { " Index ", " Middle ", " Ring ", " Little " }.Any(h.humanName.Contains)) continue;
                string suffix = h.humanName.EndsWith("Proximal") ? "01" : h.humanName.EndsWith("Intermediate") ? "02" : "03";
                h.boneName = h.boneName.Substring(0, h.boneName.LastIndexOf('_') + 1) + suffix;
                h.limit.useDefaultValues = true;
                human[n] = h;
            }
            var names = AssetDatabase.LoadAssetAtPath<GameObject>(Model).GetComponentsInChildren<Transform>().Select(t => t.name).ToArray();
            if (human.Any(h => !names.Contains(h.boneName)) || human.Select(h => h.boneName).Distinct().Count() != human.Length)
                throw new InvalidOperationException("RIG_MAPPING_MISSING_OR_DUPLICATE");
            description.human = human;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.humanDescription = description;
            importer.optimizeGameObjects = false;
            importer.SaveAndReimport();
            var avatar = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<Avatar>().Single();
            if (!avatar.isValid || !avatar.isHuman) throw new InvalidOperationException("RIG_AVATAR_INVALID");
            var scene = EditorSceneManager.OpenScene(OwnerKolyaBuilder.ScenePath);
            if (!EditorSceneManager.SaveScene(scene, Scene)) throw new InvalidOperationException("RIG_SCENE_COPY_FAILED");
            var oldRenderer = UnityEngine.Object.FindFirstObjectByType<SkinnedMeshRenderer>();
            var oldInstance = PrefabUtility.GetOutermostPrefabInstanceRoot(oldRenderer.gameObject);
            var parent = oldInstance.transform.parent;
            var materials = oldRenderer.sharedMaterials;
            var position = oldInstance.transform.localPosition;
            var rotation = oldInstance.transform.localRotation;
            var scale = oldInstance.transform.localScale;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = position;
            instance.transform.localRotation = rotation;
            instance.transform.localScale = scale;
            instance.name = "OwnerKolyaRigV1 / диагностический Humanoid";
            instance.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterials = materials;
            UnityEngine.Object.DestroyImmediate(oldInstance);
            var animator = instance.GetComponent<Animator>();
            animator.enabled = false;
            PrefabUtility.SaveAsPrefabAsset(parent.gameObject, Root + "/OwnerKolyaRigV1.prefab");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(Output + "/mapping.json", JsonConvert.SerializeObject(new {
                before, after = importer.humanDescription.human.Select(h => new { h.humanName, h.boneName }),
                avatar.isValid, avatar.isHuman, importer.maxBonesPerVertex, importer.minBoneWeight,
                clips = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().Count(),
                materialPaths = materials.Select(AssetDatabase.GetAssetPath),
                note = "Копия, без изменения mesh/weights; Animator выключен, позы задаются только диагностическим инструментом."
            }, Formatting.Indented));
        }
    }
}
