using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.VisualSlice.EditorTools
{
    public static class OwnerKolyaBuilder
    {
        public const string Root="Assets/DevGame/VisualSlice/Content/OwnerKolyaV1";
        public const string ScenePath="Assets/DevGame/VisualSlice/Scenes/OwnerKolyaLookdev.unity";
        public const string ModelPath=Root+"/source/VaranBan_KolyaGastroler/KolaGastroler.fbx";
        private static string Output=>Path.GetFullPath("../../../work/visual-slice-unity/owner-kolya-v1");
        public static void Create()
        {
            if(EditorApplication.isPlaying || EditorSceneManager.GetActiveScene().isDirty || File.Exists(ScenePath))throw new InvalidOperationException("OWNER_NEW_CLEAN_SCENE_REQUIRED");
            AssetDatabase.Refresh();Directory.CreateDirectory(Root+"/Materials");AssetDatabase.Refresh();
            var registry=(JArray)JObject.Parse(File.ReadAllText(Root+"/MATERIAL_BINDING.json"))["bindings"];
            var materials=new Dictionary<string,Material>();
            foreach(var binding in registry)
            {
                string name=(string)binding["material"];
                var material=new Material(Shader.Find("Standard")){name=name};material.color=Color.white;
                material.SetTexture("_MainTex",Texture((string)binding["base_color"]["file"],true,false,false));
                material.SetTexture("_BumpMap",Texture((string)binding["normal"]["file"],false,true,false));
                material.SetFloat("_BumpScale",(float)binding["normal_strength"]);material.EnableKeyword("_NORMALMAP");
                material.SetTexture("_MetallicGlossMap",Texture("Derived/"+name+"_MetallicSmoothness.png",false,false,true));
                material.EnableKeyword("_METALLICGLOSSMAP");material.SetFloat("_Metallic",1);material.SetFloat("_GlossMapScale",1);
                material.SetFloat("_SmoothnessTextureChannel",0);material.SetFloat("_Mode",0);material.SetFloat("_OcclusionStrength",1);
                AssetDatabase.CreateAsset(material,Root+"/Materials/"+name+".mat");materials.Add(name,material);
            }
            var importer=(ModelImporter)AssetImporter.GetAtPath(ModelPath);importer.globalScale=1;
            importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;
            importer.animationType=ModelImporterAnimationType.Generic;importer.importAnimation=true;
            importer.skinWeights=ModelImporterSkinWeights.Custom;importer.maxBonesPerVertex=8;importer.minBoneWeight=0;
            importer.optimizeGameObjects=false;importer.isReadable=true;importer.SaveAndReimport();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var placement=new GameObject("Owner Kolya / метрическое размещение");
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));instance.transform.SetParent(placement.transform,false);
            var skinned=instance.GetComponentsInChildren<SkinnedMeshRenderer>();
            foreach(var renderer in skinned)
            {
                renderer.sharedMaterials=renderer.sharedMaterials.Select(m=>materials.TryGetValue(m.name,out var value)?value:throw new InvalidOperationException("OWNER_UNKNOWN_SLOT "+m.name)).ToArray();
                renderer.quality=SkinQuality.Auto;
            }
            Bounds initial=Bounds(skinned);
            float factor=initial.size.y>20?.01f:1f;placement.transform.localScale=Vector3.one*factor;
            var bones=instance.GetComponentsInChildren<Transform>().ToDictionary(t=>t.name,t=>t);
            var forward=(bones["jnt_l_toe_base"].position-bones["jnt_l_foot"].position)+(bones["jnt_r_toe_base"].position-bones["jnt_r_foot"].position);
            forward.y=0;if(forward.sqrMagnitude<.000001f)throw new InvalidOperationException("OWNER_FORWARD_UNRESOLVED");
            placement.transform.rotation=Quaternion.FromToRotation(forward.normalized,Vector3.forward);
            var bounds=Bounds(skinned);placement.transform.position=new Vector3(-bounds.center.x,-bounds.min.y,-bounds.center.z);
            bounds=Bounds(skinned);if(bounds.size.y<1.7f || bounds.size.y>2.1f)throw new InvalidOperationException("OWNER_HEIGHT_OUT_OF_RANGE "+bounds.size.y);
            var camera=new GameObject("Owner Lookdev Camera").AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.13f,.15f,.17f);camera.nearClipPlane=.03f;camera.farClipPlane=30;camera.fieldOfView=35;
            camera.transform.position=new Vector3(2.6f,1.45f,4.3f);camera.transform.LookAt(new Vector3(0,.96f,0));
            var ground=GameObject.CreatePrimitive(PrimitiveType.Plane);ground.name="Нейтральный пол / масштаб и тень";ground.transform.localScale=Vector3.one*.4f;
            UnityEngine.Object.DestroyImmediate(ground.GetComponent<Collider>());var floor=new Material(Shader.Find("Standard")){name="NeutralFloor",color=new Color(.18f,.19f,.2f)};floor.SetFloat("_Glossiness",.15f);AssetDatabase.CreateAsset(floor,Root+"/Materials/NeutralFloor.mat");ground.GetComponent<Renderer>().sharedMaterial=floor;
            Light("Ключевой свет",1.15f,new Color(1,.94f,.86f),new Vector3(42,148,0),true);
            Light("Заполняющий свет",.35f,new Color(.73f,.83f,1),new Vector3(30,-35,0),false);
            var sky=new Material(Shader.Find("Skybox/Panoramic")){name="Owner IBL"};sky.SetTexture("_MainTex",Texture("Lighting/kloofendal_48d_partly_cloudy_2k.hdr",false,false,false));sky.SetFloat("_Exposure",1);sky.SetFloat("_Rotation",0);AssetDatabase.CreateAsset(sky,Root+"/Lighting/IBL.mat");
            RenderSettings.skybox=sky;RenderSettings.ambientMode=AmbientMode.Skybox;RenderSettings.ambientIntensity=1;RenderSettings.reflectionIntensity=.65f;
            var selected=AssetDatabase.LoadAssetAtPath<LightingDataAsset>("Assets/DevGame/VisualSlice/Content/RealismV1/Lighting/Control3/SelectedLighting.asset");var sh=selected.GetAmbientProbe();RenderSettings.ambientProbe=sh;
            var probe=new GameObject("Owner reflection").AddComponent<ReflectionProbe>();probe.transform.position=new Vector3(0,1,1.5f);probe.size=new Vector3(10,6,10);probe.resolution=256;probe.mode=ReflectionProbeMode.Baked;probe.clearFlags=ReflectionProbeClearFlags.Skybox;
            EditorSceneManager.SaveScene(scene,ScenePath);bool async=ShaderUtil.allowAsyncCompilation;ShaderUtil.allowAsyncCompilation=false;
            try{if(!Lightmapping.BakeReflectionProbe(probe,Root+"/Lighting/GeometryReflection.exr"))throw new InvalidOperationException("OWNER_REFLECTION_FAILED");}finally{ShaderUtil.allowAsyncCompilation=async;}
            AssetDatabase.Refresh();var cube=AssetDatabase.LoadAssetAtPath<Cubemap>(Root+"/Lighting/GeometryReflection.exr");probe.mode=ReflectionProbeMode.Custom;probe.customBakedTexture=cube;RenderSettings.defaultReflectionMode=DefaultReflectionMode.Custom;RenderSettings.customReflectionTexture=cube;
            var data=new LightingDataAsset(scene);data.SetAmbientProbe(sh);data.SetDefaultReflectionCubemap(cube);AssetDatabase.CreateAsset(data,Root+"/Lighting/SelectedLighting.asset");Lightmapping.lightingDataAsset=data;RenderSettings.ambientProbe=sh;EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            File.WriteAllText(Output+"/placement.json",JsonConvert.SerializeObject(new{initial=initial.ToString("F7"),factor,forwardBeforeRotation=forward.ToString("F7"),bounds=bounds.ToString("F7"),placementRotation=placement.transform.eulerAngles.ToString("F7"),placementPosition=placement.transform.position.ToString("F7"),skinWeights=importer.skinWeights.ToString(),importer.maxBonesPerVertex,quality=QualitySettings.skinWeights.ToString()},Formatting.Indented));
        }
        private static Texture2D Texture(string relative,bool srgb,bool normal,bool alpha)
        {
            string path=Root+"/"+relative;var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            if(importer==null)throw new InvalidOperationException("OWNER_TEXTURE_MISSING "+relative);
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;importer.sRGBTexture=srgb;
            importer.alphaSource=alpha?TextureImporterAlphaSource.FromInput:TextureImporterAlphaSource.None;importer.alphaIsTransparency=false;
            importer.convertToNormalmap=false;importer.flipGreenChannel=false;importer.wrapMode=TextureWrapMode.Repeat;
            importer.maxTextureSize=4096;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        private static Bounds Bounds(SkinnedMeshRenderer[] renderers)
        {
            var bounds=new Bounds();bool first=true;
            foreach(var renderer in renderers){var baked=new Mesh();try{renderer.BakeMesh(baked);foreach(var point in baked.vertices){var world=renderer.transform.TransformPoint(point);if(first){bounds=new Bounds(world,Vector3.zero);first=false;}else bounds.Encapsulate(world);}}finally{UnityEngine.Object.DestroyImmediate(baked);}}
            if(first)throw new InvalidOperationException("OWNER_EMPTY_SKIN");return bounds;
        }
        private static void Light(string name,float intensity,Color color,Vector3 angles,bool shadow)
        {
            var light=new GameObject(name).AddComponent<Light>();light.type=LightType.Directional;light.intensity=intensity;light.color=color;light.transform.rotation=Quaternion.Euler(angles);light.shadows=shadow?LightShadows.Soft:LightShadows.None;
        }
    }
}
