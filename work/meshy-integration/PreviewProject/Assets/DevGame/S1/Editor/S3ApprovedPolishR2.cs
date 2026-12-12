using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.S1.Editor
{
    /// <summary>Повторяемая отделка только VIS-производной; авторские сцены защищены SHA.</summary>
    public static class S3ApprovedPolishR2
    {
        const string Environment = "Assets/DevGame/S3/Content/Approved/EnvironmentV5/";
        [Serializable] sealed class Fields
        {
            public float[] groundMacroMeanLinearRGB, groundDetailMeanLinearRGB, wallColorMeanLinearRGB;
            public float detailTile_m;
        }
        static string Hash(string path)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }
        static Vector4 Mean(float[] value)
        {
            if (value == null || value.Length != 3) throw new InvalidOperationException("S3_POLISH_R2_INVALID_MEAN");
            return new Vector4(value[0], value[1], value[2], 1);
        }
        public static void Apply()
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("S3_POLISH_R2_UNSAVED_SCENE");
            string author = Hash(S3Builder.ScenePath), s2 = Hash(S2Builder.ScenePath);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var scene = EditorSceneManager.OpenScene(S3ApprovedVisualBuilder.ScenePath, OpenSceneMode.Single);
            var game = UnityEngine.Object.FindFirstObjectByType<S1Game>() ?? throw new InvalidOperationException("S3_POLISH_R2_GAME_MISSING");
            if (game.GetComponent<S3ApprovedCameraStyle>() == null) throw new InvalidOperationException("S3_POLISH_R2_NOT_VIS_SCENE");
            if (game.GetComponent<S3ApprovedRenderProfile>() == null) game.gameObject.AddComponent<S3ApprovedRenderProfile>();

            var fields = JsonUtility.FromJson<Fields>(File.ReadAllText(Environment + "SourceContract/FIELD_PARAMETERS.json"));
            if (fields == null || fields.detailTile_m < 1 || fields.detailTile_m > 10)
                throw new InvalidOperationException("S3_POLISH_R2_INVALID_PHYSICAL_TILE");
            var ground = AssetDatabase.LoadAssetAtPath<Material>(Environment + "Materials/Yard_GravelWet_V5.mat");
            var wall = AssetDatabase.LoadAssetAtPath<Material>(Environment + "Materials/Building_WeatheredPlaster_V5.mat");
            if (ground == null || wall == null) throw new InvalidOperationException("S3_POLISH_R2_MATERIAL_MISSING");
            ground.SetVector("_MacroMean", Mean(fields.groundMacroMeanLinearRGB));
            ground.SetVector("_DetailMean", Mean(fields.groundDetailMeanLinearRGB));
            ground.SetFloat("_TileMeters", fields.detailTile_m);
            ground.SetFloat("_BumpScale", .85f);
            wall.SetVector("_WeatheringMean", Mean(fields.wallColorMeanLinearRGB));
            EditorUtility.SetDirty(ground); EditorUtility.SetDirty(wall);
            AssetDatabase.SaveAssetIfDirty(ground); AssetDatabase.SaveAssetIfDirty(wall);

            var yard = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .Single(t => t.name == "S3 · одобренный участок VIS-v1");
            string[] scatterNames = { "GEO_Ground_GravelScatter_0", "GEO_Ground_GravelScatter_1", "GEO_Ground_GravelScatter_2" };
            var scatter = yard.GetComponentsInChildren<MeshRenderer>(true).Where(r => scatterNames.Contains(r.name)).ToArray();
            // Ready Yard содержит LOD0 и LOD1: отключаем один и тот же
            // именованный слой в обоих LOD, иначе он возвращается вдали.
            int copies = scatter.Count(r => r.name == scatterNames[0]);
            if (copies < 1 || copies > 2 || scatterNames.Any(n => scatter.Count(r => r.name == n) != copies))
                throw new InvalidOperationException("S3_POLISH_R2_SCATTER_LOD_SET " + scatter.Length);
            int buriedScatter = 0;
            foreach (var renderer in scatter)
                {
                    // Старые камешки почти скрыты новым рельефом; их остатки
                    // выглядели плоскими чёрными многоугольниками. Коллизии не меняем.
                    renderer.enabled = false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    buriedScatter++;
                }

            var sun = RenderSettings.sun;
            if (sun == null || sun.type != LightType.Directional) throw new InvalidOperationException("S3_POLISH_R2_SUN_MISSING");
            sun.intensity = .72f;
            sun.color = new Color(1, .98f, .95f);
            sun.transform.rotation = Quaternion.Euler(48, -48, 0);
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = .02f; sun.shadowNormalBias = .12f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.40f, .45f, .52f);
            RenderSettings.ambientEquatorColor = new Color(.27f, .30f, .33f);
            RenderSettings.ambientGroundColor = new Color(.14f, .135f, .12f);
            RenderSettings.reflectionIntensity = .7f;
            foreach (var light in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Light>(true)))
                if (light.name == "Door daylight bounce") light.intensity = 1.15f;

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, S3ApprovedVisualBuilder.ScenePath)) throw new IOException("S3_POLISH_R2_SAVE_FAILED");
            if (Hash(S3Builder.ScenePath) != author || Hash(S2Builder.ScenePath) != s2)
                throw new InvalidOperationException("S3_POLISH_R2_PROTECTED_SCENE_CHANGED");
            Debug.Log("S3_VIS_POLISH_R2 surface_tile=" + fields.detailTile_m + " legacy_scatter_hidden=" + buriedScatter + " author_sha256=" + author);
        }
        public static void BuildMac()
        {
            S3LegacyItemPreviews.Apply();
            Apply();
            S3Builder.BuildMacClient();
        }
    }
}
