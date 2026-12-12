using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.VisualSlice.EditorTools
{
    public static class RealismGlassCalibration
    {
        private const string Assets = "Assets/DevGame/VisualSlice/Content/RealismV1/GlassCalibration";
        public static void Capture()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != RealismLookdevBuilder.ScenePath || EditorApplication.isPlaying)
                throw new InvalidOperationException("REALISM_GLASS_SCENE_REQUIRED");
            string output=Path.GetFullPath("../../../work/visual-slice-unity/realism-lookdev/glass-rough012");
            if(Directory.Exists(output) || Directory.Exists(Assets))throw new InvalidOperationException("REALISM_GLASS_CALIBRATION_EXISTS");
            Directory.CreateDirectory(output);Directory.CreateDirectory(Assets);AssetDatabase.Refresh();
            var packed=new Texture2D(2,2,TextureFormat.RGBA32,false,true) {name="Diagnostic_Metal0_Smooth088_Linear",wrapMode=TextureWrapMode.Repeat};
            packed.SetPixels(new[]{new Color(0,0,0,.88f),new Color(0,0,0,.88f),new Color(0,0,0,.88f),new Color(0,0,0,.88f)});packed.Apply();
            AssetDatabase.CreateAsset(packed,Assets+"/Diagnostic_Metal0_Smooth088_Linear.asset");
            var facade=GameObject.Find("Facade_Window_3m").GetComponentInChildren<Renderer>();
            var original=facade.sharedMaterials;int index=Array.FindIndex(original,m=>m.name=="Dusty_WindowGlass");
            if(index<0)throw new InvalidOperationException("REALISM_GLASS_MATERIAL_REQUIRED");
            var camera=UnityEngine.Object.FindFirstObjectByType<Camera>();
            Vector3 position=camera.transform.position;Quaternion rotation=camera.transform.rotation;float fov=camera.fieldOfView;
            bool msaa=camera.allowMSAA,hdr=camera.allowHDR,async=ShaderUtil.allowAsyncCompilation;
            var renderingPath=camera.renderingPath;var target=camera.targetTexture;var active=RenderTexture.active;
            var records=new List<object>();
            try
            {
                camera.allowMSAA=true;camera.allowHDR=false;camera.renderingPath=RenderingPath.Forward;ShaderUtil.allowAsyncCompilation=false;
                foreach(float alpha in new[]{0f,.03f,.10f,.24f})
                {
                    string suffix=alpha.ToString("F2",System.Globalization.CultureInfo.InvariantCulture).Replace(".","");
                    var material=new Material(original[index]) {name="SceneOverride_Glass_Rough012_Alpha"+suffix};
                    material.SetTexture("_MetallicGlossMap",packed);material.SetFloat("_GlossMapScale",1);material.SetFloat("_SmoothnessTextureChannel",0);
                    material.EnableKeyword("_METALLICGLOSSMAP");var color=material.color;color.a=alpha;material.color=color;
                    AssetDatabase.CreateAsset(material,Assets+"/"+material.name+".mat");
                    var replacement=(Material[])original.Clone();replacement[index]=material;facade.sharedMaterials=replacement;
                    records.Add(new {alpha,roughness=.12f,packedSmoothness=224f/255f,material=AssetDatabase.GetAssetPath(material),
                        capture=RealismCaptureProof.Shot(camera,"glass-alpha"+suffix,new Vector3(.8f,1.8f,2.8f),new Vector3(0,1.65f,0),1600,1000,38,4,output,alpha!=.03f)});
                }
                AssetDatabase.SaveAssets();
                File.WriteAllText(output+"/parameters.json",JsonConvert.SerializeObject(new {
                    source="ENV-r4 frozen; диагностический scene override, не исправление producer registry",
                    device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString(),
                    packedMap="linear RGBA32: R0/A224; old packedA.25 не используется",lighting="Не изменено",
                    alpha003="Рендер выполнен и контрольный пиксель сохранён; PNG оставлены для 0/.10/.24 (три сопоставимых кадра)",
                    physicalRefraction=false,records
                },Formatting.Indented));
            }
            finally
            {
                facade.sharedMaterials=original;camera.transform.SetPositionAndRotation(position,rotation);camera.fieldOfView=fov;
                camera.allowMSAA=msaa;camera.allowHDR=hdr;camera.renderingPath=renderingPath;
                camera.targetTexture=target;RenderTexture.active=active;ShaderUtil.allowAsyncCompilation=async;
            }
        }
    }
}
