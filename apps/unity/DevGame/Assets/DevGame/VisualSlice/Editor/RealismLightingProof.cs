using System;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.VisualSlice.EditorTools
{
    public static class RealismLightingProof
    {
        private const string Root="Assets/DevGame/VisualSlice/Content/RealismV1/Lighting";
        private static string Output=>Path.GetFullPath("../../../work/visual-slice-unity/realism-lookdev/hdri-variant");
        public static void Prepare()
        {
            if(EditorApplication.isPlaying || UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=RealismLookdevBuilder.ScenePath)
                throw new InvalidOperationException("REALISM_LIGHTING_SCENE_REQUIRED");
            if(Directory.Exists(Output))throw new InvalidOperationException("REALISM_LIGHTING_PROOF_EXISTS");
            Directory.CreateDirectory(Output);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            File.Copy(RealismLookdevBuilder.ScenePath,Output+"/neutral-scene-before-hdri.unity");
            CaptureViews("neutral");
            AssetDatabase.Refresh();
            string hdr=Root+"/kloofendal_48d_partly_cloudy_2k.hdr";
            var importer=(TextureImporter)AssetImporter.GetAtPath(hdr);importer.sRGBTexture=false;
            importer.textureShape=TextureImporterShape.Texture2D;importer.maxTextureSize=2048;importer.SaveAndReimport();
            var sky=new Material(Shader.Find("Skybox/Panoramic")) {name="CC0_HDRI_IBL_Only"};
            sky.SetTexture("_MainTex",AssetDatabase.LoadAssetAtPath<Texture2D>(hdr));sky.SetFloat("_Exposure",1);sky.SetFloat("_Rotation",0);
            AssetDatabase.CreateAsset(sky,Root+"/CC0_HDRI_IBL_Only.mat");
            RenderSettings.skybox=sky;RenderSettings.ambientMode=AmbientMode.Skybox;RenderSettings.ambientIntensity=1;
            RenderSettings.defaultReflectionMode=DefaultReflectionMode.Skybox;
            DynamicGI.UpdateEnvironment();
            var probe=UnityEngine.Object.FindFirstObjectByType<ReflectionProbe>();probe.mode=ReflectionProbeMode.Baked;
            probe.clearFlags=ReflectionProbeClearFlags.Skybox;probe.resolution=256;
            bool async=ShaderUtil.allowAsyncCompilation;ShaderUtil.allowAsyncCompilation=false;
            try
            {
                if(!Lightmapping.BakeReflectionProbe(probe,Root+"/LookdevReflection.exr"))throw new InvalidOperationException("REALISM_PROBE_BAKE_FAILED");
            }
            finally {ShaderUtil.allowAsyncCompilation=async;}
            AssetDatabase.Refresh();
            var cube=AssetDatabase.LoadAssetAtPath<Cubemap>(Root+"/LookdevReflection.exr");
            if(cube==null)throw new InvalidOperationException("REALISM_PROBE_CUBEMAP_MISSING");
            RealismPersistentLighting.BindReflection(probe,cube);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());AssetDatabase.SaveAssets();
            File.WriteAllText(Output+"/prepare.json",JsonConvert.SerializeObject(new {bakedCube=AssetDatabase.GetAssetPath(cube),cube.width,cameraBackground="SolidColor; HDRI only light/reflections",exposure=1,rotation=0,ambientMode=RenderSettings.ambientMode.ToString(),ambientIntensity=RenderSettings.ambientIntensity},Formatting.Indented));
        }
        public static void CaptureReady()
        {
            var probe=UnityEngine.Object.FindFirstObjectByType<ReflectionProbe>();
            if(probe.texture==null || RenderSettings.ambientMode!=AmbientMode.Skybox)throw new InvalidOperationException("REALISM_IBL_NOT_PREPARED");
            var coefficients=new float[27];float magnitude=0;
            for(int c=0;c<3;c++)for(int n=0;n<9;n++){float value=RenderSettings.ambientProbe[c,n];coefficients[c*9+n]=value;magnitude+=Mathf.Abs(value);}
            if(magnitude<.001f)throw new InvalidOperationException("REALISM_AMBIENT_PROBE_EMPTY");
            float directionalMagnitude=0;for(int c=0;c<3;c++)for(int n=1;n<9;n++)directionalMagnitude+=Mathf.Abs(RenderSettings.ambientProbe[c,n]);
            if(RenderSettings.skybox.GetTexture("_MainTex")==null || directionalMagnitude<.0001f)throw new InvalidOperationException("REALISM_HDRI_AMBIENT_NOT_READY");
            CaptureViews("hdri-ready");
            File.WriteAllText(Output+"/ambient-ready-v2.json",JsonConvert.SerializeObject(new {coefficients,magnitude,probeMode=probe.mode.ToString(),reflection=AssetDatabase.GetAssetPath(probe.texture),cameraClearFlags=UnityEngine.Object.FindFirstObjectByType<Camera>().clearFlags.ToString()},Formatting.Indented));
        }
        private static void CaptureViews(string prefix)
        {
            var camera=UnityEngine.Object.FindFirstObjectByType<Camera>();var position=camera.transform.position;var rotation=camera.transform.rotation;
            float fov=camera.fieldOfView;bool msaa=camera.allowMSAA,hdr=camera.allowHDR,async=ShaderUtil.allowAsyncCompilation;
            var path=camera.renderingPath;var target=camera.targetTexture;var active=RenderTexture.active;
            try
            {
                camera.allowMSAA=true;camera.allowHDR=false;camera.renderingPath=RenderingPath.Forward;ShaderUtil.allowAsyncCompilation=false;
                var records=new[]{
                    RealismCaptureProof.Shot(camera,prefix+"-environment",new Vector3(3.8f,2.5f,6),new Vector3(0,1.3f,0),1600,1000,38,4,Output),
                    RealismCaptureProof.Shot(camera,prefix+"-facade",new Vector3(.8f,1.8f,2.8f),new Vector3(0,1.65f,0),1600,1000,38,4,Output),
                    RealismCaptureProof.Shot(camera,prefix+"-portrait",new Vector3(2.5f,1.65f,1.85f),new Vector3(2.5f,1.55f,.5f),1000,1400,30,4,Output)
                };
                File.WriteAllText(Output+"/"+prefix+"-render.json",JsonConvert.SerializeObject(records,Formatting.Indented));
            }
            finally
            {
                camera.transform.SetPositionAndRotation(position,rotation);camera.fieldOfView=fov;camera.allowMSAA=msaa;camera.allowHDR=hdr;
                camera.renderingPath=path;camera.targetTexture=target;RenderTexture.active=active;ShaderUtil.allowAsyncCompilation=async;
            }
        }
    }
}
