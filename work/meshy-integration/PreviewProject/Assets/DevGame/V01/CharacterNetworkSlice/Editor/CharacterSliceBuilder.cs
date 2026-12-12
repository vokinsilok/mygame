using System;
using System.IO;
using DevGame.V01.Presentation;
using DevGame.V01.Verification.VitalsRuntime;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
namespace DevGame.V01.CharacterNetworkSlice.EditorTools
{
 public static class CharacterSliceBuilder
 {
  private const string Root="Assets/DevGame/V01/CharacterNetworkSlice/";
  private static string Output=>Path.GetFullPath("../../../work/v01/character-presentation/r2/fix1");
  public static void Create()
  {
   if(File.Exists(Root+"CharacterNetwork.unity")||UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)throw new InvalidOperationException("CHAR_SLICE_SCENE_GUARD");
   var profile=ScriptableObject.CreateInstance<CharacterPresentationProfile>();profile.catalogId="v01-zone/owner-kolya-run-r1";profile.modelPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRunV1/RunSample.prefab");
   if(profile.modelPrefab==null)throw new Exception("CHAR_ACCEPTED_PREFAB_REQUIRED");profile.mountOffset=new Vector3(0,-.08f,0);AssetDatabase.CreateAsset(profile,Root+"FirstServerMale.asset");
   var original=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/V01/Verification/VitalsRuntime/RuntimeAvatar.prefab");var clone=UnityEngine.Object.Instantiate(original);clone.name="Profile injected avatar";
   var presentation=clone.AddComponent<RemoteCharacterPresentation>();presentation.profile=profile;presentation.fallbackRenderers=clone.GetComponentsInChildren<Renderer>();var prefab=PrefabUtility.SaveAsPrefabAsset(clone,Root+"CharacterAvatar.prefab");UnityEngine.Object.DestroyImmediate(clone);
   var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
   var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Synthetic ground";floor.transform.position=new Vector3(0,-.5f,0);floor.transform.localScale=new Vector3(180,1,380);
   var material=new Material(Shader.Find("Standard"));material.color=new Color(.34f,.37f,.33f);material.SetFloat("_Glossiness",.1f);AssetDatabase.CreateAsset(material,Root+"Ground.mat");floor.GetComponent<Renderer>().sharedMaterial=material;
   var light=new GameObject("Test sun").AddComponent<Light>();light.type=LightType.Directional;light.shadows=LightShadows.Soft;light.transform.rotation=Quaternion.Euler(45,-30,0);
   RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.55f,.57f,.6f);
   var harness=new GameObject("Existing immutable runtime harness").AddComponent<RuntimeHarness>();harness.avatarPrefab=prefab;harness.gameObject.AddComponent<PresentationSampleProbe>();
   EditorSceneManager.SaveScene(scene,Root+"CharacterNetwork.unity");AssetDatabase.SaveAssets();Tests();
  }
  public static void ConfigureJogR2()
  {
   string path=Root+"Locomotion.controller";
   if(File.Exists(path))throw new InvalidOperationException("CHAR_CONTROLLER_EXISTS");
   var clips=new[]{
    AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaGenericV1/Idle.anim"),
    AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaJogV2/Jog.anim"),
    AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRunV1/Run.anim")};
   if(Array.Exists(clips,c=>c==null))throw new InvalidOperationException("CHAR_ACCEPTED_CLIPS_REQUIRED");
   var controller=AnimatorController.CreateAnimatorControllerAtPath(path);controller.AddParameter("Mode",AnimatorControllerParameterType.Int);
   var machine=controller.layers[0].stateMachine;var states=new AnimatorState[3];string[] names={"Idle","Jog","Run"};
   for(int i=0;i<3;i++){states[i]=machine.AddState(names[i]);states[i].motion=clips[i];states[i].writeDefaultValues=true;}
   machine.defaultState=states[0];
   for(int i=0;i<3;i++)for(int j=0;j<3;j++)if(i!=j)
   {
    var transition=states[i].AddTransition(states[j]);transition.hasExitTime=false;transition.hasFixedDuration=true;transition.duration=.12f;
    transition.interruptionSource=TransitionInterruptionSource.None;
    transition.AddCondition(AnimatorConditionMode.Equals,j,"Mode");
   }
   var profile=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>(Root+"FirstServerMale.asset");
   if(profile==null)throw new InvalidOperationException("CHAR_PROFILE_REQUIRED");
   profile.controller=controller;profile.modeParameter="Mode";profile.catalogId="v01-zone/owner-kolya-jog-r2";
   profile.referenceJogSpeed=3.5f;profile.minimumJogSpeed=3.15f;profile.maximumJogSpeed=3.85f;
   EditorUtility.SetDirty(profile);AssetDatabase.SaveAssets();Tests();
  }
  public static void RepairTransitionPolicy()
  {
   var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(Root+"Locomotion.controller");
   foreach(var child in controller.layers[0].stateMachine.states)foreach(var transition in child.state.transitions)
    {transition.interruptionSource=TransitionInterruptionSource.None;EditorUtility.SetDirty(transition);}
   AssetDatabase.SaveAssets();Tests();
  }
  public static void Tests()
  {
   var api=ScriptableObject.CreateInstance<TestRunnerApi>();var result=new Results();api.RegisterCallbacks(result);
   try{api.Execute(new ExecutionSettings(new Filter{testMode=TestMode.EditMode,assemblyNames=new[]{"DevGame.V01.Presentation.Tests"}}){runSynchronously=true});if(!result.Done||result.Failed!=0||result.Passed==0)throw new Exception("CHAR_SLICE_TESTS_FAILED");}
   finally{api.UnregisterCallbacks(result);UnityEngine.Object.DestroyImmediate(api);}
  }
  private sealed class Results:ICallbacks
  {
   public bool Done;public int Failed,Passed;
   public void RunStarted(ITestAdaptor t){}public void TestStarted(ITestAdaptor t){}public void TestFinished(ITestResultAdaptor t){}
   public void RunFinished(ITestResultAdaptor r){Done=true;Failed=r.FailCount;Passed=r.PassCount;TestRunnerApi.SaveResultToFile(r,Output+"/editmode-results.xml");}
  }
  public static void BuildClient()=>Build(false);
  public static void BuildServer()=>Build(true);
  public static void BuildWindows()=>Build(false,true);
  private static void Build(bool server,bool windows=false)
  {
   string path=Output+(server?"/Dedicated/CharacterServer":windows?"/Windows/CharacterClient.exe":"/Client/CharacterClient.app");if(File.Exists(path)||Directory.Exists(path))throw new Exception("CHAR_SLICE_OUTPUT_EXISTS");
   var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{Root+"CharacterNetwork.unity"},locationPathName=path,target=server?BuildTarget.StandaloneLinux64:windows?BuildTarget.StandaloneWindows64:BuildTarget.StandaloneOSX,subtarget=(int)(server?StandaloneBuildSubtarget.Server:StandaloneBuildSubtarget.Player),options=BuildOptions.Development});var s=report.summary;
   File.WriteAllText(Output+(server?"/dedicated-build.json":windows?"/windows-build.json":"/client-build.json"),JsonConvert.SerializeObject(new{result=s.result.ToString(),s.totalErrors,s.totalWarnings,bytes=s.totalSize,seconds=s.totalTime.TotalSeconds,path},Formatting.Indented));if(s.result!=BuildResult.Succeeded)throw new Exception("CHAR_SLICE_BUILD_FAILED");
  }
 }
}
