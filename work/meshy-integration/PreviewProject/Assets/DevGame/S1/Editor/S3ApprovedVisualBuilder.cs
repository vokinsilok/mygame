using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DevGame.S1.Content;
using DevGame.S2.Content;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.S1.Editor
{
    public static class S3ApprovedVisualBuilder
    {
        public const string ScenePath = "Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity";
        const string Package = "Packages/com.devgame.realism-sample/";
        const string Output = "Assets/DevGame/S3/Content/Approved/";
        [Serializable] sealed class Lighting
        {
            public float[] sunEuler, sunColour, ambientSky, ambientEquator, ambientGround, fogColour;
            public float sunIntensity, fogDensity, exposure;
            public string skyMaterial;
        }
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
        static Color Colour(float[] rgb) => new Color(rgb[0], rgb[1], rgb[2], 1);

        [MenuItem("DevGame/S3/Create approved visual derivative once")]
        public static void Prepare()
        {
            if (File.Exists(ScenePath)) { Debug.Log("S3_APPROVED_AUTHOR_SCENE_PRESERVED " + ScenePath); return; }
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
            string approval = Path.Combine(project, "assets-source/design-approval/VIS-2026-10-30-v1/APPROVAL.json");
            string delivery = Path.Combine(project, "packages/com.devgame.realism-sample/Ready/ART001_V4_DELIVERY.json");
            if (!File.Exists(approval) || !File.ReadAllText(approval).Contains("\"implementationAuthorized\": true") || !File.Exists(delivery)) throw new InvalidOperationException("S3_APPROVED_DELIVERY_REQUIRED");
            foreach (var scene in Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount).Select(UnityEngine.SceneManagement.SceneManager.GetSceneAt))
                if (scene.isDirty) throw new InvalidOperationException("S3_UNSAVED_SCENE");
            string authorHash = Hash(S3Builder.ScenePath);
            var sceneCopy = EditorSceneManager.OpenScene(S3Builder.ScenePath, OpenSceneMode.Single);
            var game = UnityEngine.Object.FindFirstObjectByType<S1Game>() ?? throw new InvalidOperationException("S3_GAME_MISSING");
            Directory.CreateDirectory(Output); AssetDatabase.Refresh();
            var section = game.spawnA.root;
            var ground = section.Find("Ground");
            if (ground != null) foreach (var renderer in ground.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            var shelter = section.Find("TraderShelter"); if (shelter != null) shelter.gameObject.SetActive(false);
            var oldVegetation = section.Find("Берёзовые полосы и обочины");
            if (oldVegetation != null) foreach (Transform plant in oldVegetation)
                if (plant.position.z > -40 && plant.position.z < 40) plant.gameObject.SetActive(false);

            var yard = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Package + "Ready/Prefabs/Yard.prefab"));
            if (yard == null) throw new InvalidOperationException("S3_APPROVED_YARD_MISSING");
            yard.name = "S3 · одобренный участок VIS-v1"; yard.transform.position = Vector3.zero;
            // Авторская S2 гидрология/пол сохраняются. Новый вид грунта не перекрывает резервуар коллайдером.
            foreach (var collider in yard.GetComponentsInChildren<Collider>(true))
                if (collider.bounds.size.x > 30 && collider.bounds.size.z > 30 && collider.bounds.size.y < 2) collider.enabled = false;
            var cutShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/DevGame/S3/Content/Shaders/S3ApprovedGround.shader");
            foreach (var renderer in yard.GetComponentsInChildren<Renderer>(true))
            {
                var b = renderer.bounds;
                if (renderer.name.StartsWith("VEG_Grass", StringComparison.Ordinal) && b.min.x < 1 && b.max.x > -11 && b.min.z < 40 && b.max.z > 27) { renderer.gameObject.SetActive(false); continue; }
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || materials[i].shader == null || materials[i].shader.name != "DevGame/RealismSample/GroundDetail") continue;
                    if (cutShader == null) throw new InvalidOperationException("S3_APPROVED_GROUND_SHADER_MISSING");
                    string path = Output + materials[i].name + "_S2WaterCut.mat";
                    var copy = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (copy == null) { copy = new Material(materials[i]) { shader = cutShader }; copy.SetVector("_WaterCut", new Vector4(-10, 0, 28, 39)); AssetDatabase.CreateAsset(copy, path); }
                    materials[i] = copy; changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
            var services = sceneCopy.GetRootGameObjects().FirstOrDefault(r => r.name.StartsWith("S3 — хозяйственный", StringComparison.Ordinal));
            if (services != null) foreach (Transform station in services.transform)
            {
                if (station.name.StartsWith("Доступный переход", StringComparison.Ordinal)) { station.gameObject.SetActive(false); continue; }
                if (station.position.z < 23 && station.localPosition.y > .9f) station.localPosition = new Vector3(station.localPosition.x, .03f, station.localPosition.z);
            }
            // Сотрудники используют существующую законную модель персонажа, без network/AI компонентов.
            var character = game.GetComponent<S2PresentationController>()?.CharacterTemplate;
            if (character != null && services != null)
                foreach (var person in services.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Служащий", StringComparison.Ordinal)).ToArray())
                {
                    foreach (var renderer in person.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                    var model = S2RenderClone.Create(character, person); model.name = "Сотрудник · render-only";
                    S2RenderClone.RestoreBindPose(model); S2RenderClone.MakeRestPose(model, person);
                }
            var lighting = JsonUtility.FromJson<Lighting>(File.ReadAllText(Path.Combine(project, "packages/com.devgame.realism-sample/Ready/LIGHTING_PROFILE.json")));
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (light.type == LightType.Directional) light.gameObject.SetActive(false);
            var lightingRoot = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Package + "Ready/Prefabs/YardLighting.prefab"));
            var sun = lightingRoot.GetComponentsInChildren<Light>().FirstOrDefault(l => l.type == LightType.Directional) ?? throw new InvalidOperationException("S3_APPROVED_SUN_MISSING");
            sun.transform.rotation = Quaternion.Euler(lighting.sunEuler[0], lighting.sunEuler[1], lighting.sunEuler[2]); sun.color = Colour(lighting.sunColour); sun.intensity = lighting.sunIntensity;
            RenderSettings.sun = sun; RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>(lighting.skyMaterial);
            RenderSettings.ambientMode = AmbientMode.Trilight; RenderSettings.ambientSkyColor = Colour(lighting.ambientSky); RenderSettings.ambientEquatorColor = Colour(lighting.ambientEquator); RenderSettings.ambientGroundColor = Colour(lighting.ambientGround);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = lighting.fogDensity; RenderSettings.fogColor = Colour(lighting.fogColour);
            var style = game.gameObject.AddComponent<S3ApprovedCameraStyle>(); style.Exposure = lighting.exposure;
            style.ToneShader = AssetDatabase.LoadAssetAtPath<Shader>(Package + "Runtime/NeutralGrade.shader");
            style.WorldTextShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/DevGame/S3/Content/Shaders/S3WorldText.shader");
            if (style.ToneShader == null || style.WorldTextShader == null) throw new InvalidOperationException("S3_APPROVED_STYLE_SHADER_MISSING");
            foreach (var text in UnityEngine.Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var label = text.gameObject.AddComponent<S3WorldText3D>();
                var board = text.transform.parent?.Find("Основа таблички");
                if (board != null) { label.Width = Mathf.Max(.1f, board.localScale.x - .12f); label.Height = Mathf.Max(.1f, board.localScale.y - .12f); }
                label.Configure(text, style.WorldTextShader);
            }
            var fp = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Package + "Ready/Prefabs/FirstPerson.prefab"));
            var feedback = fp.AddComponent<GunFeedback>(); feedback.Muzzle = fp.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Muzzle");
            feedback.ShotClip = game.gunPrefab.GetComponentInChildren<GunFeedback>()?.ShotClip;
            foreach (var node in fp.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
            var gun = PrefabUtility.SaveAsPrefabAsset(fp, Output + "M700Gameplay.prefab"); UnityEngine.Object.DestroyImmediate(fp);
            var serial = new SerializedObject(game); var property = serial.FindProperty("m700Prefab") ?? throw new InvalidOperationException("S3_M700_GAMEPLAY_NOT_INTEGRATED"); property.objectReferenceValue = gun; serial.ApplyModifiedPropertiesWithoutUndo();
            if (Hash(S3Builder.ScenePath) != authorHash) throw new InvalidOperationException("S3_AUTHOR_SCENE_CHANGED");
            if (!EditorSceneManager.SaveScene(sceneCopy, ScenePath)) throw new IOException("S3_APPROVED_SCENE_SAVE_FAILED");
            AssetDatabase.SaveAssets(); Debug.Log("S3_APPROVED_SCENE_CREATED " + ScenePath + " author_sha256=" + authorHash);
        }
    }
}
