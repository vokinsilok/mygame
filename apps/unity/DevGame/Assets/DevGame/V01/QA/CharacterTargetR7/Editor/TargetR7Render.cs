using System;
using System.Collections.Generic;
using System.IO;
using DevGame.V01.Presentation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace DevGame.V01.QA.CharacterTargetR7.EditorTools
{
    /// <summary>Собственный PlayMode sample с реальным EndOfFrame и clock60; не замер FPS.</summary>
    [InitializeOnLoad]
    public static class TargetR7Render
    {
        private const string Output="/Users/vokinsilok/DevGame/work/v01/qa/character-target-r7/r1/render-visible/";
        private const string Pending=Output+"pending.flag";
        static TargetR7Render(){if(File.Exists(Pending))EditorApplication.playModeStateChanged+=State;}
        private static void State(PlayModeStateChange s){if(s==PlayModeStateChange.EnteredPlayMode&&File.Exists(Pending)){File.Delete(Pending);Frames();}}
        public static void Run()
        {
            var gate=JObject.Parse(File.ReadAllText("/Users/vokinsilok/DevGame/work/v01/qa/character-target-r7/r1/analysis.json"));if((string)gate["status"]!="geometry-passed")throw new InvalidOperationException("CHAR_R7_GEOMETRY_REQUIRED");
            if(Directory.Exists(Output))throw new InvalidOperationException("CHAR_R7_RENDER_EXISTS");Directory.CreateDirectory(Output+"frames");
            Directory.CreateDirectory("Assets/DevGame/V01/QA/CharacterTargetR7");var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);EditorSceneManager.SaveScene(scene,"Assets/DevGame/V01/QA/CharacterTargetR7/TargetR7VisiblePreview.unity");
            File.WriteAllText(Pending,"own R7 capture");EditorApplication.playModeStateChanged+=State;EditorApplication.isPlaying=true;
        }
        private static async void Frames()
        {
            try{await Capture();EditorApplication.Exit(0);}
            catch(Exception e){File.WriteAllText(Output+"failure.json",JsonConvert.SerializeObject(new{type=e.GetType().Name,message=e.Message}));Debug.LogException(e);EditorApplication.Exit(1);}
        }
        private static object V(Vector3 p)=>new{x=p.x,y=p.y,z=p.z};
        private static void Move(GameObject actor,float speed,Vector3 point,Vector3 normal)
        {Vector3 p=actor.transform.position+actor.transform.forward*speed/60f;p.y=point.y-(normal.x*(p.x-point.x)+normal.z*(p.z-point.z))/normal.y+.08f;actor.transform.position=p;}
        private static async System.Threading.Tasks.Task Capture()
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)throw new InvalidOperationException("CHAR_R7_GPU_REQUIRED");var scene=SceneManager.GetActiveScene();if(scene.name!="TargetR7VisiblePreview")throw new InvalidOperationException("CHAR_R7_OWN_SCENE_REQUIRED");
            var profile=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>("Assets/DevGame/V01/CharacterNetworkSlice/R5/MaleR5.asset");
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.layer=8;floor.transform.position=new Vector3(30,2.5f,60);floor.transform.localScale=new Vector3(300,1,300);floor.transform.rotation=Quaternion.Euler(4,65,0);Vector3 normal=floor.transform.up,point=floor.transform.position+normal*.5f;
            var material=new Material(Shader.Find("Standard"));material.color=new Color(.32f,.34f,.36f);floor.GetComponent<Renderer>().sharedMaterial=material;
            var gridMaterial=new Material(Shader.Find("Standard"));gridMaterial.color=new Color(.25f,.27f,.29f);
            for(int j=-30;j<=60;j++)
            {
                var line=GameObject.CreatePrimitive(PrimitiveType.Cube);line.name="R7 ground reference";line.transform.rotation=floor.transform.rotation;line.transform.position=point+floor.transform.forward*j+normal*.002f;line.transform.localScale=new Vector3(100,.002f,.012f);line.GetComponent<Renderer>().sharedMaterial=gridMaterial;
                var cross=GameObject.CreatePrimitive(PrimitiveType.Cube);cross.name="R7 ground reference cross";cross.transform.rotation=floor.transform.rotation;cross.transform.position=point+floor.transform.right*j+normal*.002f;cross.transform.localScale=new Vector3(.012f,.002f,150);cross.GetComponent<Renderer>().sharedMaterial=gridMaterial;
            }
            var actor=new GameObject("R7 rendered actor");actor.transform.SetPositionAndRotation(new Vector3(30,3.08f,60),Quaternion.Euler(0,65,0));var mount=new GameObject("Mount");mount.transform.SetParent(actor.transform,false);mount.transform.localPosition=profile.mountOffset;
            var model=UnityEngine.Object.Instantiate(profile.modelPrefab,mount.transform,false);var animator=model.GetComponentInChildren<Animator>();var skin=model.GetComponentInChildren<SkinnedMeshRenderer>();
            var camera=new GameObject("R7 camera").AddComponent<Camera>();camera.scene=scene;camera.fieldOfView=36;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.16f,.18f,.2f);camera.nearClipPlane=.1f;camera.farClipPlane=200;
            var light=new GameObject("R7 key").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.5f;light.shadows=LightShadows.Soft;light.transform.rotation=Quaternion.Euler(45,-30,0);RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.55f,.57f,.6f);
            var display=new GameObject("QA visible camera").AddComponent<Camera>();display.CopyFrom(camera);display.targetTexture=null;var rt=new RenderTexture(640,720,24,RenderTextureFormat.ARGB32);rt.Create();camera.targetTexture=rt;var image=new Texture2D(640,720,TextureFormat.RGB24,false);var oldActive=RenderTexture.active;int oldCapture=Time.captureFramerate;Time.captureFramerate=60;var rows=new List<object>();Physics.SyncTransforms();
            try
            {
                using(var driver=new ForwardPoseDriver(animator,profile.forwardPose))
                {
                    var input=new ForwardPoseInput();input.Step(actor.transform.position,actor.transform.forward,1/60f,true);int warm=0;float prior=0;
                    do{prior=driver.Frame.Phase;Move(actor,4.75f,point,normal);input.Step(actor.transform.position,actor.transform.forward,1/60f,true);driver.Evaluate(input.RawSpeed,input.Speed,input.Displacement,1/60f);warm++;}while(warm<180||!(prior<=.7f&&driver.Frame.Phase>=.7f)&&warm<300);
                    float stopPhase=driver.Frame.Phase;
                    for(int n=0;n<600;n++)
                    {
                        float raw=n<180?0:n<240?.2f:n<300?1.75f:n<360?3.5f:n<420?4.75f:n<480?6:0;
                        Move(actor,raw,point,normal);input.Step(actor.transform.position,actor.transform.forward,1/60f,true);driver.Evaluate(input.RawSpeed,input.Speed,input.Displacement,1/60f);
                        var target=actor.transform.position+Vector3.up*.9f;camera.transform.position=target+Quaternion.Euler(0,65,0)*new Vector3(4.6f,.5f,2.5f);camera.transform.LookAt(target);display.transform.SetPositionAndRotation(camera.transform.position,camera.transform.rotation);
                        await Awaitable.EndOfFrameAsync();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,640,720),0,0);image.Apply();File.WriteAllBytes(Output+"frames/frame-"+n.ToString("D4")+".png",image.EncodeToPNG());
                        rows.Add(new{n,time=n/60f,raw,filtered=input.Speed,stopPhase,phase=driver.Frame.Phase,transition=driver.Transition,mode=driver.Frame.Mode.ToString(),idle=driver.Frame.IdleWeight,jog=driver.Frame.JogWeight,run=driver.Frame.RunWeight,requested=driver.MaximumRequestedCorrection,applied=driver.MaximumAppliedCorrection,reach=driver.MaximumReachError,leftSole=driver.SolePlaneDistance(0),rightSole=driver.SolePlaneDistance(1),leftContact=V(driver.Contact(0)),rightContact=V(driver.Contact(1)),leftAnchor=V(driver.WorldLock(0)),rightAnchor=V(driver.WorldLock(1)),leftLocked=driver.IsLocked(0),rightLocked=driver.IsLocked(1),root=V(actor.transform.position),visible=skin.isVisible,afterEndOfFrame=true,graphics=SystemInfo.graphicsDeviceType.ToString(),rootMotion=animator.applyRootMotion});
                    }
                }
                File.WriteAllText(Output+"render.json",JsonConvert.SerializeObject(new{unity=Application.unityVersion,method="actual PlayMode Camera > EndOfFrame > ReadPixels; captureFramerate60 simulation clock; not performance/network QA",rows},Formatting.Indented));Debug.Log("CHAR_R7_RENDER_COMPLETE");
            }
            finally{Time.captureFramerate=oldCapture;RenderTexture.active=oldActive;camera.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(material);UnityEngine.Object.DestroyImmediate(gridMaterial);}
        }
    }
}
