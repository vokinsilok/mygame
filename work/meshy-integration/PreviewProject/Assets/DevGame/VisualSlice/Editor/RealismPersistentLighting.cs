using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.VisualSlice.EditorTools
{
    public static class RealismPersistentLighting
    {
        public const string DataPath="Assets/DevGame/VisualSlice/Content/RealismV1/Lighting/Control2/SelectedLighting.asset";

        public static void PersistSelected()
        {
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if(EditorApplication.isPlaying || scene.path!=RealismLookdevBuilder.ScenePath)
                throw new InvalidOperationException("REALISM_PERSISTENCE_SCENE_REQUIRED");
            if(File.Exists(DataPath))throw new InvalidOperationException("REALISM_PERSISTENCE_ALREADY_EXISTS");
            var cube=AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/DevGame/VisualSlice/Content/RealismV1/Lighting/FinalHdri.exr");
            if(cube==null)throw new InvalidOperationException("REALISM_PERSISTENCE_CUBE_REQUIRED");
            string selected=Path.GetFullPath("../../../work/visual-slice-unity/realism-lookdev/final-series/lighting.json");
            var coefficients=(JArray)JObject.Parse(File.ReadAllText(selected))["ambientSH"];
            if(coefficients==null || coefficients.Count!=27)throw new InvalidOperationException("REALISM_PERSISTENCE_SH_REQUIRED");
            var sh=new SphericalHarmonicsL2();
            for(int c=0;c<3;c++)for(int n=0;n<9;n++)
            {
                float value=(float)coefficients[c*9+n];
                if(float.IsNaN(value)||float.IsInfinity(value))throw new InvalidOperationException("REALISM_PERSISTENCE_SH_INVALID");
                sh[c,n]=value;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(DataPath));AssetDatabase.Refresh();
            // Сохраняем выбранный author ambient в штатном scene LightingDataAsset.
            // Unity загружает его при открытии; ExecuteAlways/InitializeOnLoad/runtime-подготовки нет.
            var data=new LightingDataAsset(scene);data.SetAmbientProbe(sh);data.SetDefaultReflectionCubemap(cube);
            AssetDatabase.CreateAsset(data,DataPath);EditorUtility.SetDirty(data);
            Lightmapping.lightingDataAsset=data;
            BindReflection(UnityEngine.Object.FindFirstObjectByType<ReflectionProbe>(),cube);
            RenderSettings.ambientMode=AmbientMode.Skybox;RenderSettings.ambientProbe=sh;
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        }

        public static void PersistControl3()
        {
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if(EditorApplication.isPlaying || scene.path!=RealismLookdevBuilder.ScenePath || GameObject.Find("REALISM-CHAR-001-r3-bust")==null)
                throw new InvalidOperationException("REALISM_CONTROL3_SCENE_REQUIRED");
            const string directory="Assets/DevGame/VisualSlice/Content/RealismV1/Lighting/Control3";
            if(Directory.Exists(directory))throw new InvalidOperationException("REALISM_CONTROL3_LIGHTING_EXISTS");
            Directory.CreateDirectory(directory);AssetDatabase.Refresh();
            var sh=Lightmapping.lightingDataAsset.GetAmbientProbe();
            var probe=UnityEngine.Object.FindFirstObjectByType<ReflectionProbe>();
            string cubePath=directory+"/GeometryReflection.exr";
            probe.mode=ReflectionProbeMode.Baked;probe.clearFlags=ReflectionProbeClearFlags.Skybox;
            bool async=ShaderUtil.allowAsyncCompilation;ShaderUtil.allowAsyncCompilation=false;
            try{if(!Lightmapping.BakeReflectionProbe(probe,cubePath))throw new InvalidOperationException("REALISM_CONTROL3_BAKE_FAILED");}
            finally{ShaderUtil.allowAsyncCompilation=async;}
            AssetDatabase.Refresh();var cube=AssetDatabase.LoadAssetAtPath<Cubemap>(cubePath);
            if(cube==null)throw new InvalidOperationException("REALISM_CONTROL3_CUBE_REQUIRED");
            var data=new LightingDataAsset(scene);data.SetAmbientProbe(sh);data.SetDefaultReflectionCubemap(cube);
            AssetDatabase.CreateAsset(data,directory+"/SelectedLighting.asset");EditorUtility.SetDirty(data);
            Lightmapping.lightingDataAsset=data;BindReflection(probe,cube);RenderSettings.ambientProbe=sh;
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        }

        public static void BindReflection(ReflectionProbe probe,Cubemap cube)
        {
            if(probe==null || cube==null)throw new InvalidOperationException("REALISM_PERSISTENCE_REFLECTION_REQUIRED");
            // bakedTexture — временный результат bake; customBakedTexture имеет сериализуемую ссылку.
            probe.mode=ReflectionProbeMode.Custom;probe.customBakedTexture=cube;
            RenderSettings.defaultReflectionMode=DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture=cube;
            EditorUtility.SetDirty(probe);
        }
    }
}
