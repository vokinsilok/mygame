using System;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.VisualSlice.EditorTools
{
    public static class ScanReferenceBuilder
    {
        public const string Root="Assets/DevGame/VisualSlice/Content/ScanReferenceV1";
        public const string ScenePath="Assets/DevGame/VisualSlice/Scenes/ScanReferenceLookdev.unity";
        public static void Create()
        {
            if(EditorApplication.isPlaying || EditorSceneManager.GetActiveScene().isDirty || File.Exists(ScenePath))
                throw new InvalidOperationException("SCAN_NEW_CLEAN_SCENE_REQUIRED");
            AssetDatabase.Refresh();
            ConfigureTexture("upstream/Textures/lambertian.jpg",true,false);
            ConfigureTexture("maps/ScanReference_Normal_OpenGL.png",false,true);
            ConfigureTexture("maps/ScanReference_MetallicSmoothness.png",false,false,true);
            var material=new Material(Shader.Find("Standard")){name="ScanReference_Skin"};
            material.color=Color.white;material.SetFloat("_Mode",0);material.SetFloat("_Metallic",0);
            material.SetFloat("_Glossiness",.38f);material.SetFloat("_GlossMapScale",1);material.SetFloat("_SmoothnessTextureChannel",0);
            material.SetTexture("_MainTex",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/upstream/Textures/lambertian.jpg"));
            material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/maps/ScanReference_Normal_OpenGL.png"));
            material.SetFloat("_BumpScale",1);material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/maps/ScanReference_MetallicSmoothness.png"));
            material.EnableKeyword("_METALLICGLOSSMAP");AssetDatabase.CreateAsset(material,Root+"/ScanReference_Skin.mat");
            string model=Root+"/SCAN-REFERENCE-001-head.fbx";
            var importer=(ModelImporter)AssetImporter.GetAtPath(model);importer.globalScale=1;importer.importAnimation=false;
            importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;importer.SaveAndReimport();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var head=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(model));head.name="Лицензированный анатомический скан / reference";
            var renderers=head.GetComponentsInChildren<Renderer>();
            foreach(var renderer in renderers)renderer.sharedMaterial=material;
            var bounds=renderers[0].bounds;foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
            var camera=new GameObject("Scan Reference Camera").AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.16f,.18f,.2f);camera.nearClipPlane=.01f;camera.farClipPlane=20;
            camera.fieldOfView=30;camera.transform.position=bounds.center+new Vector3(0,.04f,.95f);camera.transform.LookAt(bounds.center+Vector3.up*.04f);
            var key=new GameObject("Ключевой свет").AddComponent<Light>();key.type=LightType.Directional;key.intensity=1.15f;
            key.color=new Color(1,.94f,.86f);key.shadows=LightShadows.Soft;key.transform.rotation=Quaternion.Euler(42,148,0);
            var fill=new GameObject("Заполняющий свет").AddComponent<Light>();fill.type=LightType.Directional;fill.intensity=.35f;
            fill.color=new Color(.73f,.83f,1);fill.transform.rotation=Quaternion.Euler(30,-35,0);
            ConfigureTexture("Lighting/kloofendal_48d_partly_cloudy_2k.hdr",false,false);
            var sky=new Material(Shader.Find("Skybox/Panoramic")){name="CC0_HDRI_IBL_Only"};
            sky.SetTexture("_MainTex",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Lighting/kloofendal_48d_partly_cloudy_2k.hdr"));sky.SetFloat("_Exposure",1);sky.SetFloat("_Rotation",0);
            AssetDatabase.CreateAsset(sky,Root+"/Lighting/IBL.mat");RenderSettings.skybox=sky;RenderSettings.ambientMode=AmbientMode.Skybox;
            RenderSettings.ambientIntensity=1;RenderSettings.reflectionIntensity=.65f;
            var selected=AssetDatabase.LoadAssetAtPath<LightingDataAsset>("Assets/DevGame/VisualSlice/Content/RealismV1/Lighting/Control3/SelectedLighting.asset");
            if(selected==null)throw new InvalidOperationException("SCAN_SELECTED_AMBIENT_REQUIRED");
            var sh=selected.GetAmbientProbe();RenderSettings.ambientProbe=sh;
            var probe=new GameObject("Scan reflection").AddComponent<ReflectionProbe>();probe.transform.position=bounds.center;
            probe.size=Vector3.one*4;probe.resolution=256;probe.mode=ReflectionProbeMode.Baked;probe.clearFlags=ReflectionProbeClearFlags.Skybox;
            EditorSceneManager.SaveScene(scene,ScenePath);
            bool async=ShaderUtil.allowAsyncCompilation;ShaderUtil.allowAsyncCompilation=false;
            try{if(!Lightmapping.BakeReflectionProbe(probe,Root+"/Lighting/GeometryReflection.exr"))throw new InvalidOperationException("SCAN_REFLECTION_BAKE_FAILED");}
            finally{ShaderUtil.allowAsyncCompilation=async;}
            AssetDatabase.Refresh();var cube=AssetDatabase.LoadAssetAtPath<Cubemap>(Root+"/Lighting/GeometryReflection.exr");
            if(cube==null)throw new InvalidOperationException("SCAN_REFLECTION_CUBE_REQUIRED");
            probe.mode=ReflectionProbeMode.Custom;probe.customBakedTexture=cube;RenderSettings.defaultReflectionMode=DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture=cube;
            var data=new LightingDataAsset(scene);data.SetAmbientProbe(sh);data.SetDefaultReflectionCubemap(cube);
            AssetDatabase.CreateAsset(data,Root+"/Lighting/SelectedLighting.asset");Lightmapping.lightingDataAsset=data;EditorUtility.SetDirty(data);
            RenderSettings.ambientProbe=sh;AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            string output=Path.GetFullPath("../../../work/visual-slice-unity/scan-reference-v1/author-setup.json");
            File.WriteAllText(output,JsonConvert.SerializeObject(new{bounds=bounds.ToString("F8"),rootScale=head.transform.localScale.ToString("F8"),rootPosition=head.transform.position.ToString("F8"),rootRotation=head.transform.eulerAngles.ToString("F8"),eyes="closed scan surface; alpha/cornea N/A",ambient="Read-only selected27SH from control3; stored in scan's own native LDA",lighting="Same HDRI/key/fill; camera SolidColor; geometry reflection baked once"},Formatting.Indented));
        }
        private static void ConfigureTexture(string relative,bool srgb,bool normal,bool preserveAlpha = false)
        {
            var importer=(TextureImporter)AssetImporter.GetAtPath(Root+"/"+relative);
            if(importer==null)throw new InvalidOperationException("SCAN_TEXTURE_REQUIRED "+relative);
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;importer.sRGBTexture=srgb;
            importer.convertToNormalmap=false;importer.flipGreenChannel=false;importer.alphaSource=preserveAlpha?TextureImporterAlphaSource.FromInput:TextureImporterAlphaSource.None;importer.alphaIsTransparency=false;
            importer.textureCompression=TextureImporterCompression.Uncompressed;importer.maxTextureSize=2048;importer.SaveAndReimport();
        }
    }
}
