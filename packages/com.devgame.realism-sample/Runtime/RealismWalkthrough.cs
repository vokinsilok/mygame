using System;
using System.Collections;
using System.IO;
using UnityEngine;
namespace DevGame.RealismSample {
 [RequireComponent(typeof(CharacterController))]
 public sealed class RealismWalkthrough:MonoBehaviour {
  public Camera WorldCamera,HandsCamera;
  public Transform ViewModel,WeaponRoot,Magazine,Bolt,Muzzle;
  public Light Sun,MuzzleLight;
  public bool BoltAction;
  public string Version="ART001 · realism-yard-v1";
  public Vector3 HipPosition=Vector3.zero,AdsPosition=new Vector3(-.115f,.045f,-.03f);
  CharacterController body; float yaw,pitch,vertical,stepClock,recoil,nextShot,flashUntil,reloadAt=-100;
  Vector3 originalMagazine; Quaternion originalMagazineRotation; Vector3 originalBolt;Quaternion originalBoltRotation;
  bool menu=true,tour,aim,record,recording; string captureDir; int captureFrame,lastStillFrame=-1;
  Vector3 previousPosition; float travelled,started; int frames; float frameTotal,frameMaximum;
  Vector3 viewRest; Quaternion viewRotation;
  void Start(){
   QualitySettings.vSyncCount=0;QualitySettings.antiAliasing=4;QualitySettings.realtimeReflectionProbes=true;QualitySettings.skinWeights=SkinWeights.Unlimited;QualitySettings.anisotropicFiltering=AnisotropicFiltering.ForceEnable;
   QualitySettings.shadows=ShadowQuality.All;QualitySettings.shadowResolution=ShadowResolution.VeryHigh;QualitySettings.shadowDistance=85;QualitySettings.shadowCascades=4;QualitySettings.lodBias=1.2f;
   Application.targetFrameRate=60;body=GetComponent<CharacterController>();yaw=transform.eulerAngles.y;pitch=WorldCamera.transform.localEulerAngles.x;
   if(pitch>180)pitch-=360;previousPosition=transform.position;started=Time.realtimeSinceStartup;
   if(ViewModel){viewRest=ViewModel.localPosition;viewRotation=ViewModel.localRotation;}
   if(Magazine){originalMagazine=Magazine.localPosition;originalMagazineRotation=Magazine.localRotation;}
   if(Bolt){originalBolt=Bolt.localPosition;originalBoltRotation=Bolt.localRotation;}
   string[] args=Environment.GetCommandLineArgs();
   for(int i=0;i<args.Length;i++){if(args[i]=="--art-capture"&&i+1<args.Length)captureDir=args[++i];if(args[i]=="--art-tour")tour=true;if(args[i]=="--art-record")record=true;}
   if(!string.IsNullOrEmpty(captureDir)){Directory.CreateDirectory(captureDir);StartCoroutine(CaptureRoute());}
   menu=tour||!Application.isFocused;SetCursor();
   Debug.Log("ART_SAMPLE_READY "+Version+" · local visual preview; no network, inventory or saves");
  }
  void SetCursor(){Cursor.lockState=menu?CursorLockMode.None:CursorLockMode.Locked;Cursor.visible=menu;}
  void Update(){
   float dt=Mathf.Min(Time.deltaTime,.05f);frames++;frameTotal+=Time.unscaledDeltaTime;frameMaximum=Mathf.Max(frameMaximum,Time.unscaledDeltaTime);
   if(!tour){
    if(Input.GetKeyDown(KeyCode.Escape)){menu=!menu;SetCursor();}
    if(menu&&Input.GetMouseButtonDown(0)){menu=false;SetCursor();}
    if(!menu&&Application.isFocused){
     yaw+=Input.GetAxisRaw("Mouse X")*1.7f;pitch=Mathf.Clamp(pitch-Input.GetAxisRaw("Mouse Y")*1.5f,-75,75);
     Vector2 input=new Vector2(Input.GetAxisRaw("Horizontal"),Input.GetAxisRaw("Vertical"));input=Vector2.ClampMagnitude(input,1);
     bool crouch=Input.GetKey(KeyCode.LeftControl);float speed=crouch?1.5f:Input.GetKey(KeyCode.LeftShift)?4.1f:2.5f;
     Vector3 direction=Quaternion.Euler(0,yaw,0)*new Vector3(input.x,0,input.y);
     if(body.isGrounded)vertical=-2;else vertical-=9.81f*dt;
     body.Move((direction*speed+Vector3.up*vertical)*dt);
     WorldCamera.transform.localPosition=Vector3.Lerp(WorldCamera.transform.localPosition,new Vector3(0,crouch?1.15f:1.72f,0),dt*10);
     aim=Input.GetMouseButton(1);
     if(Input.GetMouseButton(0)&&Time.time>nextShot&&Time.time-reloadAt>2.1f)Shot();
     if(Input.GetKeyDown(KeyCode.R))reloadAt=Time.time;
     if(Input.GetKeyDown(KeyCode.F))SetOvercast(Sun.intensity>.8f);
     if(Input.GetKeyDown(KeyCode.F12))Capture("manual-"+DateTime.Now.ToString("HHmmss"));
    }
   }
   transform.rotation=Quaternion.Euler(0,yaw,0);
   travelled+=Vector3.Distance(transform.position,previousPosition);stepClock+=Vector3.Distance(transform.position,previousPosition)*4;previousPosition=transform.position;
   recoil=Mathf.MoveTowards(recoil,0,dt*6);
   WorldCamera.transform.localRotation=Quaternion.Euler(pitch-recoil*.9f,0,0);
   WorldCamera.fieldOfView=Mathf.Lerp(WorldCamera.fieldOfView,aim?51:70,dt*10);
   if(HandsCamera)HandsCamera.fieldOfView=WorldCamera.fieldOfView;
   if(ViewModel){float move=(menu||tour)?0:Mathf.Clamp01(new Vector2(Input.GetAxisRaw("Horizontal"),Input.GetAxisRaw("Vertical")).magnitude);
    Vector3 bob=new Vector3(Mathf.Sin(stepClock)*.003f,Mathf.Cos(stepClock*2)*.002f,0)*move;
    Vector3 pose=Vector3.Lerp(HipPosition,AdsPosition,aim?1:0)+bob+new Vector3(0,0,-recoil*.013f);
    float reload=Time.time-reloadAt;float roll=reload>=0&&reload<2.1f?Mathf.Sin(reload/2.1f*Mathf.PI)*-15:0;
    ViewModel.localPosition=Vector3.Lerp(ViewModel.localPosition,viewRest+pose,dt*12);
    ViewModel.localRotation=Quaternion.Slerp(ViewModel.localRotation,viewRotation*Quaternion.Euler(-recoil*1.8f,0,roll),dt*15);
    if(Magazine){float t=reload>=.35f&&reload<1.6f?Mathf.Sin(Mathf.InverseLerp(.35f,1.6f,reload)*Mathf.PI):0;Magazine.localPosition=originalMagazine+new Vector3(0,-.17f,-.055f)*t;Magazine.localRotation=originalMagazineRotation*Quaternion.Euler(0,0,-12*t);}
    if(Bolt){if(BoltAction){float cycle=Time.time-reloadAt;float pull=cycle>=0&&cycle<2.1f?Mathf.SmoothStep(0,1,Mathf.Clamp01((cycle-.3f)/.6f))*(1-Mathf.SmoothStep(0,1,Mathf.Clamp01((cycle-.9f)/.6f))):0;float turn=cycle>=0&&cycle<2.1f?Mathf.SmoothStep(0,1,Mathf.Clamp01(cycle/.3f))*(1-Mathf.SmoothStep(0,1,Mathf.Clamp01((cycle-1.5f)/.35f))):0;Vector3 local=Bolt.parent.InverseTransformDirection(ViewModel.forward);Bolt.localPosition=originalBolt-local*.092f*pull;Bolt.localRotation=Quaternion.AngleAxis(65*turn,local)*originalBoltRotation;}else Bolt.localPosition=originalBolt+new Vector3(0,0,-Mathf.Max(0,recoil)*.015f);}
   }
   if(MuzzleLight)MuzzleLight.enabled=Time.time<flashUntil;
  }
  void Shot(){nextShot=Time.time+(BoltAction?1.1f:.2f);flashUntil=Time.time+.035f;recoil=Mathf.Min(recoil+1.1f,2);if(MuzzleLight&&Muzzle)MuzzleLight.transform.position=Muzzle.position;}
  void SetOvercast(bool value){Sun.intensity=value?.45f:1.15f;RenderSettings.ambientIntensity=value?1.05f:1;RenderSettings.fogDensity=value?.005f:.0025f;}
  void OnApplicationFocus(bool focused){if(!focused&&!tour){menu=true;SetCursor();}}
  void OnGUI(){
   GUI.color=new Color(0,0,0,.65f);GUI.DrawTexture(new Rect(18,Screen.height-76,610,58),Texture2D.whiteTexture);GUI.color=new Color(.88f,.88f,.83f);
   GUI.Label(new Rect(32,Screen.height-70,590,23),Version+"  ·  художественный образец · локальная анимация");
   GUI.Label(new Rect(32,Screen.height-47,590,23),"WASD — движение · мышь — взгляд · ПКМ — прицел · ЛКМ — отдача · R — "+(BoltAction?"затвор":"магазин")+" · F — свет");
   if(menu&&!tour)GUI.Label(new Rect(Screen.width/2-160,Screen.height/2+90,360,30),"Нажмите в окно для управления · Escape — курсор");
  }
  void Capture(string name){lastStillFrame=Time.frameCount;string dir=string.IsNullOrEmpty(captureDir)?Path.Combine(Application.persistentDataPath,"ArtCaptures"):captureDir;Directory.CreateDirectory(dir);ScreenCapture.CaptureScreenshot(Path.Combine(dir,name+".png"));Debug.Log("ART_CAPTURE "+name);}
  IEnumerator Pose(Vector3 position,Vector3 target,float seconds,bool ads=false){
   body.enabled=false;Vector3 from=transform.position;Quaternion fromRot=Quaternion.Euler(pitch,yaw,0);Vector3 delta=target-(position+Vector3.up*1.72f);Quaternion toRot=Quaternion.LookRotation(delta.normalized);
   float elapsed=0;while(elapsed<seconds){elapsed+=Time.deltaTime;float t=Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/seconds));transform.position=Vector3.Lerp(from,position,t);Quaternion q=Quaternion.Slerp(fromRot,toRot,t);Vector3 e=q.eulerAngles;yaw=e.y;pitch=e.x>180?e.x-360:e.x;aim=ads;yield return null;}
   body.enabled=true;yield return new WaitForSeconds(.5f);
  }
  IEnumerator CaptureRoute(){
   yield return new WaitForSeconds(4);Capture("01-arrival");
   if(record){recording=true;StartCoroutine(RecordFrames());}
   yield return Pose(new Vector3(6,0,-6),new Vector3(-3,2,8),2);Capture("02-workshop");
   yield return Pose(new Vector3(2.5f,0,0),new Vector3(-4,1.4f,8),2,true);Capture("03-first-person-aim");
   yield return Pose(new Vector3(-3,0,-1),new Vector3(-4,1.7f,7),2);Capture("04-materials");
   reloadAt=Time.time;yield return new WaitForSeconds(.9f);Capture("05-reload");yield return new WaitForSeconds(1.5f);
   yield return Pose(new Vector3(-.4f,.3f,6.2f),new Vector3(-6,1.5f,9.5f),3);Capture("06-interior");
   SetOvercast(true);yield return new WaitForSeconds(2);Capture("07-overcast");
   yield return Pose(new Vector3(8,0,-10),new Vector3(-3,1.5f,8),2);
   SetOvercast(false);yield return new WaitForSeconds(1);Capture("08-final");
   recording=false;yield return new WaitForSeconds(2);
   string metrics=JsonUtility.ToJson(new PreviewMetrics{version=Version,unity=Application.unityVersion,graphics=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString(),width=Screen.width,height=Screen.height,frames=frames,seconds=Time.realtimeSinceStartup-started,averageFrameMs=frameTotal/Mathf.Max(1,frames)*1000,maximumFrameMs=frameMaximum*1000,distance=travelled},true);
   File.WriteAllText(Path.Combine(captureDir,"native-preview.json"),metrics);Debug.Log("ART_TOUR_COMPLETE");
   if(Array.IndexOf(Environment.GetCommandLineArgs(),"--art-quit")>=0)Application.Quit();else{tour=false;menu=true;SetCursor();}
  }
  IEnumerator RecordFrames(){string dir=Path.Combine(captureDir,"frames");Directory.CreateDirectory(dir);while(recording){yield return new WaitForEndOfFrame();if(lastStillFrame!=Time.frameCount)ScreenCapture.CaptureScreenshot(Path.Combine(dir,(captureFrame++).ToString("D5")+".png"));yield return new WaitForSeconds(.1f);}}
  [Serializable]sealed class PreviewMetrics{public string version,unity,graphics,api;public int width,height,frames;public float seconds,averageFrameMs,maximumFrameMs,distance;}
 }
}
