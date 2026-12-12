using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DevGame.V01.Presentation;
using DevGame.V01.Presentation.R4;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.V01.CharacterNetworkSlice.EditorTools
{
    /// <summary>Короткий настоящий camera render новой изолированной r4 сцены; не gameplay QA.</summary>
    public static class NaturalForwardAttempt2Render
    {
        private const string Output="/Users/vokinsilok/DevGame/work/v01/character-presentation/r4/attempt2/";
        private static float[] V(Vector3 p)=>new[]{p.x,p.y,p.z};
        private static float Speed(float t)
        {if(t<.5f)return 0;if(t<2)return (t-.5f)/1.5f*3.5f;if(t<3)return 3.5f;if(t<4)return 3.5f+(t-3)*2.5f;if(t<5)return 6;if(t<6.5f)return (6.5f-t)/1.5f*6;return 0;}
        public static void Run()
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)throw new InvalidOperationException("CHAR_R4_RENDER_DEVICE_REQUIRED");
            var gate=JObject.Parse(File.ReadAllText(Output+"analysis.json"));if((string)gate["status"]!="kinematics-gate-passed-render-pending")throw new InvalidOperationException("CHAR_R4_KINEMATICS_REQUIRED");
            if(Directory.Exists(Output+"frames"))throw new InvalidOperationException("CHAR_R4_RENDER_EXISTS");Directory.CreateDirectory(Output+"frames");
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            var profile=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>("Assets/DevGame/V01/CharacterNetworkSlice/FirstServerMale.asset");
            var model=UnityEngine.Object.Instantiate(profile.modelPrefab);SceneManager.MoveGameObjectToScene(model,scene);
            var animator=model.GetComponentInChildren<Animator>();var skin=model.GetComponentInChildren<SkinnedMeshRenderer>();var bones=model.GetComponentsInChildren<Transform>();
            var clips=new[]{"OwnerKolyaGenericV1/Idle.anim","OwnerKolyaGenericV1/Walk.anim","OwnerKolyaJogV2/Jog.anim","OwnerKolyaRunV1/Run.anim"}.Select(p=>AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/DevGame/VisualSlice/Content/ModelPorting/"+p)).ToArray();
            var camera=new GameObject("R4 render camera").AddComponent<Camera>();SceneManager.MoveGameObjectToScene(camera.gameObject,scene);camera.scene=scene;camera.fieldOfView=36;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.16f,.18f,.2f);camera.nearClipPlane=.1f;camera.farClipPlane=100;
            var light=new GameObject("R4 key").AddComponent<Light>();SceneManager.MoveGameObjectToScene(light.gameObject,scene);light.type=LightType.Directional;light.intensity=1.5f;light.transform.rotation=Quaternion.Euler(45,-30,0);
            var material=new Material(Shader.Find("Standard"));material.color=new Color(.32f,.34f,.36f);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);SceneManager.MoveGameObjectToScene(floor,scene);floor.name="R4 floor";floor.transform.position=new Vector3(0,-.03f,15);floor.transform.localScale=new Vector3(20,.06f,80);floor.GetComponent<Renderer>().sharedMaterial=material;
            var lineMaterial=new Material(Shader.Find("Standard"));lineMaterial.color=new Color(.6f,.63f,.65f);
            for(int i=-5;i<=35;i++){var line=GameObject.CreatePrimitive(PrimitiveType.Cube);SceneManager.MoveGameObjectToScene(line,scene);line.transform.position=new Vector3(0,.001f,i);line.transform.localScale=new Vector3(10,.002f,.012f);line.GetComponent<Renderer>().sharedMaterial=lineMaterial;}
            var rt=new RenderTexture(640,720,24,RenderTextureFormat.ARGB32);rt.Create();var image=new Texture2D(640,720,TextureFormat.RGB24,false);camera.targetTexture=rt;var oldActive=RenderTexture.active;
            var frames=new List<object>();var previous=bones.Select(t=>t.localRotation).ToArray();var knees=new[]{"l","r"}.Select(s=>bones.Single(t=>t.name=="jnt_"+s+"_leg")).ToArray();
            try
            {
                using(var sample=new NaturalForwardAttempt2Sample(animator,skin,clips,new[]{27225,27386}))
                {
                    for(int n=0;n<=192;n++)
                    {
                        float time=n/24f,speed=Speed(time),dt=n==0?0:1/24f;
                        model.transform.position+=Vector3.forward*speed*dt;
                        // Модель действительно движется по новой sample-сцене: world lock не сдвигается повторно.
                        sample.Evaluate(time,speed,dt,Vector3.zero);
                        var target=model.transform.position+Vector3.up*.95f;camera.transform.position=target+new Vector3(3.8f,.5f,3.4f);camera.transform.LookAt(target);
                        camera.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,640,720),0,0);image.Apply();File.WriteAllBytes(Output+"frames/frame-"+n.ToString("D4")+".png",image.EncodeToPNG());
                        float maxAngle=bones.Select((t,i)=>Quaternion.Angle(t.localRotation,previous[i])).Max();previous=bones.Select(t=>t.localRotation).ToArray();
                        frames.Add(new{n,time,speed,position=V(model.transform.position),weights=sample.Weights,clipTimes=sample.ClipTimes,sole=sample.SoleHeights,correction=sample.MaximumRequestedCorrection,sample.CorrectionWithinBound,sample.MaximumReachError,kneePositions=knees.Select(t=>V(t.position)).ToArray(),maxBoneAngleFromPrevious=maxAngle,graphics=SystemInfo.graphicsDeviceType.ToString(),renderer=skin.GetType().Name,vertices=skin.sharedMesh.vertexCount,animatorEnabled=animator.enabled,animator.applyRootMotion});
                    }
                }
                File.WriteAllText(Output+"render.json",JsonConvert.SerializeObject(new{method="actual Unity Camera.Render -> RenderTexture -> ReadPixels; isolated new sample scene, 24fps fixed sample; not EndOfFrame or network gameplay",unity=Application.unityVersion,graphics=SystemInfo.graphicsDeviceType.ToString(),frames},Formatting.Indented));
                Debug.Log("CHAR_R4_RENDER_COMPLETE");
            }
            finally{RenderTexture.active=oldActive;camera.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(material);UnityEngine.Object.DestroyImmediate(lineMaterial);EditorSceneManager.CloseScene(scene,true);}
        }
    }
}
