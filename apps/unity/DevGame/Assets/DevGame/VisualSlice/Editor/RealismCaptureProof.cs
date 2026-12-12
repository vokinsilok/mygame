using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.VisualSlice.EditorTools
{
    public static class RealismCaptureProof
    {
        private static string Output => Path.GetFullPath("../../../work/visual-slice-unity/realism-lookdev/environment-msaa4-v2");

        public static void Capture()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != RealismLookdevBuilder.ScenePath || EditorApplication.isPlaying)
                throw new InvalidOperationException("REALISM_PROOF_SCENE_REQUIRED");
            if (Directory.Exists(Output)) throw new InvalidOperationException("REALISM_PROOF_ALREADY_EXISTS");
            Directory.CreateDirectory(Output);
            var camera = UnityEngine.Object.FindFirstObjectByType<Camera>();
            Vector3 position = camera.transform.position; Quaternion rotation = camera.transform.rotation;
            float fov = camera.fieldOfView; bool msaa = camera.allowMSAA; bool hdr = camera.allowHDR;
            RenderingPath path = camera.renderingPath; var target = camera.targetTexture; var active = RenderTexture.active;
            bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
            var character = GameObject.Find("REALISM-CHAR-001-static");
            bool characterActive = character != null && character.activeSelf;
            var records = new List<object>();
            try
            {
                camera.allowMSAA = true; camera.allowHDR = false; camera.renderingPath = RenderingPath.Forward;
                ShaderUtil.allowAsyncCompilation = false;
                if (character != null) character.SetActive(false);
                records.Add(Shot(camera,"mid-1x",new Vector3(3.8f,2.5f,6),new Vector3(0,1.3f,0),1600,1000,38,1));
                records.Add(Shot(camera,"mid-4x",new Vector3(3.8f,2.5f,6),new Vector3(0,1.3f,0),1600,1000,38,4));
                records.Add(Shot(camera,"facade-4x",new Vector3(.8f,1.8f,2.8f),new Vector3(0,1.65f,0),1600,1000,38,4));
                records.Add(Shot(camera,"bucket-4x",new Vector3(.35f,.65f,1.35f),new Vector3(.99f,.27f,.49f),1400,1000,35,4));
                // Контроль материала выполняется на копии: asset и scene bindings не изменяются.
                var facade = GameObject.Find("Facade_Window_3m").GetComponentInChildren<Renderer>();
                Material[] original = facade.sharedMaterials;
                var replacement = (Material[])original.Clone();
                int glassIndex = Array.FindIndex(original, m => m.name == "Dusty_WindowGlass");
                if (glassIndex < 0) throw new InvalidOperationException("REALISM_GLASS_SLOT_MISSING");
                var glass = new Material(original[glassIndex]);
                try
                {
                    replacement[glassIndex] = glass; facade.sharedMaterials = replacement;
                    var color = glass.color; color.a=0;glass.color=color;
                    records.Add(Shot(camera,"glass-alpha0-diagnostic",new Vector3(.8f,1.8f,2.8f),new Vector3(0,1.65f,0),1600,1000,38,4));
                    color.a=1;glass.color=color;
                    records.Add(Shot(camera,"glass-alpha1-diagnostic",new Vector3(.8f,1.8f,2.8f),new Vector3(0,1.65f,0),1600,1000,38,4));
                }
                finally {facade.sharedMaterials=original;UnityEngine.Object.DestroyImmediate(glass);}
                File.WriteAllText(Output+"/render-proof.json",JsonConvert.SerializeObject(new {
                    device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString(),
                    colorSpace=QualitySettings.activeColorSpace.ToString(),globalAntiAliasing=QualitySettings.antiAliasing,
                    shaderCompilationForcedSynchronous=true,postProcessing=false,records
                },Formatting.Indented));
            }
            finally
            {
                camera.targetTexture=target;RenderTexture.active=active;camera.allowMSAA=msaa;camera.allowHDR=hdr;
                camera.renderingPath=path;camera.transform.SetPositionAndRotation(position,rotation);camera.fieldOfView=fov;
                ShaderUtil.allowAsyncCompilation=asyncCompilation;
                if(character!=null)character.SetActive(characterActive);
            }
        }

        internal static object Shot(Camera camera,string name,Vector3 position,Vector3 target,int width,int height,float fov,int samples,string output = null,bool saveImage = true)
        {
            camera.transform.position=position;camera.transform.LookAt(target);camera.fieldOfView=fov;
            var descriptor = new RenderTextureDescriptor(width,height,RenderTextureFormat.ARGB32,24) {msaaSamples=samples, sRGB=QualitySettings.activeColorSpace==ColorSpace.Linear};
            int supported = SystemInfo.GetRenderTextureSupportedMSAASampleCount(descriptor);
            if (supported < samples) throw new InvalidOperationException("REALISM_MSAA_UNSUPPORTED requested="+samples+" supported="+supported);
            var render = new RenderTexture(descriptor);
            var resolvedDescriptor=descriptor;resolvedDescriptor.msaaSamples=1;resolvedDescriptor.depthBufferBits=0;
            var resolved = new RenderTexture(resolvedDescriptor);
            var image = new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                if(!render.Create() || !resolved.Create())throw new InvalidOperationException("REALISM_RENDER_TARGET_FAILED");
                camera.targetTexture=render;camera.Render();
                // Явное разрешение multisampled target перед чтением; это часть рендера, не обработка PNG.
                if(samples>1)render.ResolveAntiAliasedSurface(resolved);else Graphics.Blit(render,resolved);
                RenderTexture.active=resolved;image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();
                if(saveImage) File.WriteAllBytes((output ?? Output)+"/"+name+".png",image.EncodeToPNG());
                return new {name,width,height,savedPNG=saveImage,glassControlPixel=image.GetPixel(700,400).ToString("F5"),requestedSamples=samples,supportedSamples=supported,actualSamples=render.antiAliasing,renderSRGB=render.sRGB,resolvedSRGB=resolved.sRGB,
                    cameraAllowsMSAA=camera.allowMSAA,renderingPath=camera.actualRenderingPath.ToString(),
                    position=position.ToString("F5"),lookAt=target.ToString("F5"),fov};
            }
            finally
            {
                camera.targetTexture=null;RenderTexture.active=null;
                UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(render);UnityEngine.Object.DestroyImmediate(resolved);
            }
        }
    }
}
