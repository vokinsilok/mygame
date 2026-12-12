using System;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.VisualSlice.EditorTools
{
    public static class RealismCharacterProof
    {
        public static void CaptureR2()
        {
            if(EditorApplication.isPlaying || UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=RealismLookdevBuilder.ScenePath || GameObject.Find("REALISM-CHAR-001-r2-short04")==null)
                throw new InvalidOperationException("REALISM_R2_SCENE_REQUIRED");
            string output=Path.GetFullPath("../../../work/visual-slice-unity/realism-lookdev/character-r2-msaa4");
            if(Directory.Exists(output))throw new InvalidOperationException("REALISM_R2_PROOF_EXISTS");
            Directory.CreateDirectory(output);
            var camera=UnityEngine.Object.FindFirstObjectByType<Camera>();
            var position=camera.transform.position;var rotation=camera.transform.rotation;float fov=camera.fieldOfView;
            bool msaa=camera.allowMSAA,hdr=camera.allowHDR,async=ShaderUtil.allowAsyncCompilation;
            var path=camera.renderingPath;var target=camera.targetTexture;var active=RenderTexture.active;
            try
            {
                camera.allowMSAA=true;camera.allowHDR=false;camera.renderingPath=RenderingPath.Forward;ShaderUtil.allowAsyncCompilation=false;
                var records=new[] {
                    RealismCaptureProof.Shot(camera,"portrait",new Vector3(2.5f,1.65f,1.85f),new Vector3(2.5f,1.55f,.5f),1000,1400,30,4,output),
                    RealismCaptureProof.Shot(camera,"eyes",new Vector3(2.5f,1.72f,1.05f),new Vector3(2.5f,1.69f,.63f),1400,1000,28,4,output),
                    RealismCaptureProof.Shot(camera,"profile",new Vector3(3.2f,1.70f,.65f),new Vector3(2.5f,1.65f,.55f),1200,1200,35,4,output)
                };
                File.WriteAllText(output+"/render-proof.json",JsonConvert.SerializeObject(new {
                    source="REALISM-CHAR-001-r2",manifest="bac3ef9411d272d61034ff638d49e77f07a7903b2dc5f6ca2060a5cb4405f863",
                    device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString(),lighting="Тот же lookdev; без обработки PNG",
                    hair="partial/unresolved; не художественный final",records
                },Formatting.Indented));
            }
            finally
            {
                camera.transform.SetPositionAndRotation(position,rotation);camera.fieldOfView=fov;camera.allowMSAA=msaa;camera.allowHDR=hdr;
                camera.renderingPath=path;camera.targetTexture=target;RenderTexture.active=active;ShaderUtil.allowAsyncCompilation=async;
            }
        }
    }
}
