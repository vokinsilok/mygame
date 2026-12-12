using System;
using System.IO;
using System.Linq;
using DevGame.S4.WorldContent.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.S4.Editor
{
    public static class S4GenerateWorld
    {
        const string Inputs = "Assets/DevGame/S4/AuthoringInputs/world-v4";
        public static void GenerateRevision002()
        {
            EditorSceneManager.OpenScene("Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity", OpenSceneMode.Single);
            string next = Inputs + "/WorldInputs002.asset";
            if (File.Exists(next)) throw new InvalidOperationException("S4_NEXT_INPUT_REFUSE_OVERWRITE");
            var source = AssetDatabase.LoadAssetAtPath<S4WorldAuthoringSettings>(Inputs + "/WorldInputs.asset");
            if (source == null || source.Revision != "original-001") throw new InvalidOperationException("S4_SOURCE_INPUT_BINDING_REQUIRED");
            var settings = UnityEngine.Object.Instantiate(source); settings.Revision = "original-002";
            AssetDatabase.CreateAsset(settings, next); AssetDatabase.SaveAssets();
            S4OriginalWorldAuthoring.Generate(settings);
        }
        public static void GeneratePrepared()
        {
            EditorSceneManager.OpenScene("Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity", OpenSceneMode.Single);
            var settings = AssetDatabase.LoadAssetAtPath<S4WorldAuthoringSettings>(Inputs + "/WorldInputs.asset");
            var blend = AssetDatabase.LoadAssetAtPath<Material>(Inputs + "/Materials/biome-render.mat");
            if (settings == null || blend == null || blend.shader == null || blend.shader.name != "DevGame/S4/Biome surface" ||
                settings.Materials.Where(m => m.Role == "terrain" || m.Role == "rock" || m.Role == "forest").Count(m => m.Material == blend) != 3)
                throw new InvalidOperationException("S4_PREPARED_BIOME_BINDINGS_REQUIRED");
            S4OriginalWorldAuthoring.Generate(settings);
        }
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity", OpenSceneMode.Single);
            var settings = AssetDatabase.LoadAssetAtPath<S4WorldAuthoringSettings>(Inputs + "/WorldInputs.asset");
            if (settings == null || settings.Revision != "original-001" || Directory.Exists("Assets/DevGame/S4/OriginalWorld/original-001")) throw new InvalidOperationException("S4_GENERATE_NEW_REVISION_REQUIRED");
            var shader = Shader.Find("DevGame/S4/Biome surface");
            if (shader == null || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("S4_BIOME_SHADER_INVALID");
            var earth = settings.Materials.Single(m => m.Role == "terrain").Material;
            var forest = settings.Materials.Single(m => m.Role == "forest").Material;
            var rock = settings.Materials.Single(m => m.Role == "rock").Material;
            string path = Inputs + "/Materials/biome-render.mat";
            if (File.Exists(path)) throw new InvalidOperationException("S4_BIOME_REFUSE_OVERWRITE");
            var blended = new Material(shader) { name = "Continuous earth rock forest", enableInstancing = true };
            foreach (string property in new[] { "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" }) blended.SetTexture(property, earth.GetTexture(property));
            string[] targetNames = { "Base", "Normal", "Surface", "AO" }, sourceNames = { "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" };
            for (int i = 0; i < targetNames.Length; i++) { blended.SetTexture("_Forest" + targetNames[i], forest.GetTexture(sourceNames[i])); blended.SetTexture("_Rock" + targetNames[i], rock.GetTexture(sourceNames[i])); }
            blended.SetColor("_ForestTint", forest.GetColor("_Color")); blended.SetFloat("_TextureMeters", 2);
            AssetDatabase.CreateAsset(blended, path);
            foreach (var role in settings.Materials.Where(m => m.Role == "terrain" || m.Role == "rock" || m.Role == "forest")) role.Material = blended;
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
            S4OriginalWorldAuthoring.Generate(settings);
        }
    }
}
