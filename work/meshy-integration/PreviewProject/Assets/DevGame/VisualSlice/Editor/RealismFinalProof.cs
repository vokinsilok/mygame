using System;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.VisualSlice.EditorTools
{
    public static class RealismFinalProof
    {
        private const string Lighting="Assets/DevGame/VisualSlice/Content/RealismV1/Lighting";
        private static string Output=>Path.GetFullPath("../../../work/visual-slice-unity/realism-lookdev/final-series");
        public static void NeutralThenPrepareHdri()
        {
            RequireScene();
            if(Directory.Exists(Output))throw new InvalidOperationException("REALISM_FINAL_SERIES_EXISTS");
            Directory.CreateDirectory(Output);
            RenderSettings.skybox=null;RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new Color(.38f,.43f,.5f);
            RenderSettings.ambientEquatorColor=new Color(.25f,.27f,.3f);
            RenderSettings.ambientGroundColor=new Color(.12f,.11f,.10f);RenderSettings.reflectionIntensity=.65f;
            var probe=UnityEngine.Object.FindFirstObjectByType<ReflectionProbe>();probe.clearFlags=ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor=new Color(.32f,.37f,.43f);
            Bake(probe,"FinalNeutral");
            Views("neutral");
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());File.Copy(RealismLookdevBuilder.ScenePath,Output+"/neutral-scene.unity");
            RenderSettings.skybox=AssetDatabase.LoadAssetAtPath<Material>(Lighting+"/CC0_HDRI_IBL_Only.mat");
            if(RenderSettings.skybox.GetTexture("_MainTex")==null)throw new InvalidOperationException("REALISM_FINAL_HDRI_TEXTURE_REQUIRED");
            RenderSettings.ambientMode=AmbientMode.Skybox;RenderSettings.ambientIntensity=1;
            RenderSettings.defaultReflectionMode=DefaultReflectionMode.Skybox;probe.clearFlags=ReflectionProbeClearFlags.Skybox;
            Bake(probe,"FinalHdri");DynamicGI.UpdateEnvironment();
        }
        public static void HdriReady()
        {
            RequireScene();
            if(File.Exists(Output+"/hdri-portrait.png"))throw new InvalidOperationException("REALISM_FINAL_HDRI_EXISTS");
            float directional=0;var sh=new float[27];
            for(int c=0;c<3;c++)for(int i=0;i<9;i++){sh[c*9+i]=RenderSettings.ambientProbe[c,i];if(i>0)directional+=Mathf.Abs(sh[c*9+i]);}
            if(RenderSettings.ambientMode!=AmbientMode.Skybox || directional<.0001f)throw new InvalidOperationException("REALISM_FINAL_AMBIENT_NOT_READY");
            Views("hdri");
            RealismLookdevBuilder.Verify();
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());AssetDatabase.SaveAssets();
            File.WriteAllText(Output+"/lighting.json",JsonConvert.SerializeObject(new {
                neutral="Trilight .38/.43/.50, .25/.27/.30, .12/.11/.10; SolidColor reflection background .32/.37/.43",
                hdri="CC0 kloofendal_48d_partly_cloudy 2k; Skybox/Panoramic _MainTex, exposure1, rotation0",
                key="Directional1.15 warm(1,.94,.86), Euler42/148/0",fill="Directional.35 cool(.73,.83,1), Euler30/-35/0",
                reflections="256 baked cubes FinalNeutral / FinalHdri; intensity.65",ambientSH=sh,directional,
                camera="SolidColor; MSAA4; Forward; no HDR tone mapping/postprocess; PNG unmodified",backend="N/A",server_id="N/A"
            },Formatting.Indented));
        }
        private static void RequireScene()
        {
            if(EditorApplication.isPlaying || UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=RealismLookdevBuilder.ScenePath)
                throw new InvalidOperationException("REALISM_FINAL_SCENE_REQUIRED");
            var material=GameObject.Find("Facade_Window_3m").GetComponentInChildren<Renderer>().sharedMaterials;
            if(!Array.Exists(material,m=>AssetDatabase.GetAssetPath(m).Contains("Materials/EnvironmentR5/Dusty_WindowGlass")))
                throw new InvalidOperationException("REALISM_FINAL_ENV_R5_REQUIRED");
            if(GameObject.Find("REALISM-CHAR-001-r2-short04")==null)throw new InvalidOperationException("REALISM_FINAL_CHAR_R2_REQUIRED");
        }
        private static void Bake(ReflectionProbe probe,string name)
        {
            probe.mode=ReflectionProbeMode.Baked;probe.resolution=256;
            string path=Lighting+"/"+name+".exr";bool async=ShaderUtil.allowAsyncCompilation;ShaderUtil.allowAsyncCompilation=false;
            try{if(!Lightmapping.BakeReflectionProbe(probe,path))throw new InvalidOperationException("REALISM_FINAL_PROBE_FAILED "+name);}
            finally{ShaderUtil.allowAsyncCompilation=async;}
            AssetDatabase.Refresh();var cube=AssetDatabase.LoadAssetAtPath<Cubemap>(path);
            if(cube==null)throw new InvalidOperationException("REALISM_FINAL_CUBE_MISSING "+name);
            RealismPersistentLighting.BindReflection(probe,cube);
        }
        private static void Views(string prefix)
        {
            var c=UnityEngine.Object.FindFirstObjectByType<Camera>();var position=c.transform.position;var rotation=c.transform.rotation;
            float fov=c.fieldOfView;bool msaa=c.allowMSAA,hdr=c.allowHDR,async=ShaderUtil.allowAsyncCompilation;
            var path=c.renderingPath;var target=c.targetTexture;var active=RenderTexture.active;
            try
            {
                c.allowMSAA=true;c.allowHDR=false;c.renderingPath=RenderingPath.Forward;ShaderUtil.allowAsyncCompilation=false;
                var records=new[]{
                    RealismCaptureProof.Shot(c,prefix+"-mid",new Vector3(3.8f,2.5f,6),new Vector3(0,1.3f,0),1600,1000,38,4,Output),
                    RealismCaptureProof.Shot(c,prefix+"-facade",new Vector3(.8f,1.8f,2.8f),new Vector3(0,1.65f,0),1600,1000,38,4,Output),
                    RealismCaptureProof.Shot(c,prefix+"-bucket",new Vector3(.35f,.65f,1.35f),new Vector3(.99f,.27f,.49f),1400,1000,35,4,Output),
                    RealismCaptureProof.Shot(c,prefix+"-portrait",new Vector3(2.5f,1.65f,1.85f),new Vector3(2.5f,1.55f,.5f),1000,1400,30,4,Output),
                    RealismCaptureProof.Shot(c,prefix+"-eyes",new Vector3(2.5f,1.72f,1.05f),new Vector3(2.5f,1.69f,.63f),1400,1000,28,4,Output),
                    RealismCaptureProof.Shot(c,prefix+"-profile",new Vector3(3.2f,1.70f,.65f),new Vector3(2.5f,1.65f,.55f),1200,1200,35,4,Output)
                };
                File.WriteAllText(Output+"/"+prefix+"-render.json",JsonConvert.SerializeObject(records,Formatting.Indented));
            }
            finally
            {
                c.transform.SetPositionAndRotation(position,rotation);c.fieldOfView=fov;c.allowMSAA=msaa;c.allowHDR=hdr;c.renderingPath=path;
                c.targetTexture=target;RenderTexture.active=active;ShaderUtil.allowAsyncCompilation=async;
            }
        }
    }
}
