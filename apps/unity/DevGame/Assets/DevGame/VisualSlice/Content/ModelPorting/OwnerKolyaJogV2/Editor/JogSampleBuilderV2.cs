using System;using System.IO;using System.Linq;using Newtonsoft.Json;using UnityEngine;using UnityEditor;using UnityEditor.Animations;using UnityEditor.SceneManagement;using DevGame.VisualSlice.JogAuthoringV2;using DevGame.VisualSlice.JogPreviewV2;
namespace DevGame.VisualSlice.JogEditorV2
{
 public static class JogSampleBuilderV2
 {
  public const string Root="Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaJogV2";
  public const string Scene="Assets/DevGame/VisualSlice/Scenes/OwnerKolyaJogSampleV2.unity";
  public static string Output=>Path.GetFullPath("../../../work/model-porting/owner-kolya-jog-v2");
  public static string Source=>Path.GetFullPath("../../../assets-source/visual-slice/animations/owner-kolya-jog-v2");
  public static object Create(bool resume=false){
   if(EditorApplication.isPlaying||(!resume&&EditorSceneManager.GetActiveScene().isDirty)||(!resume&&File.Exists(Scene))||File.Exists(Root+"/Jog.anim"))throw new InvalidOperationException("JOG_NEW_CLEAN_SCENE_REQUIRED");
   if(resume&&EditorSceneManager.GetActiveScene().path!=Scene)throw new InvalidOperationException("JOG_OWN_PARTIAL_SCENE_REQUIRED");
   if(!resume&&!AssetDatabase.CopyAsset("Assets/DevGame/VisualSlice/Scenes/OwnerKolyaRunSample.unity",Scene))throw new InvalidOperationException("JOG_SCENE_COPY_REQUIRED");
   var scene=EditorSceneManager.OpenScene(Scene);var old=UnityEngine.Object.FindFirstObjectByType<DevGame.VisualSlice.RunPreview.RunSamplePreview>();var a=old.Actor;var placement=old.transform;var camera=old.SourceCamera;UnityEngine.Object.DestroyImmediate(old);a.enabled=false;
   var bind=a.GetComponentsInChildren<Transform>();var pos=bind.Select(t=>t.localPosition).ToArray();var rot=bind.Select(t=>t.localRotation).ToArray();
   var clip=OwnerKolyaJogAuthoringV2.Build(a.gameObject,Source+"/Jog-targets.json");
   var restore=new{maxPosition=bind.Select((t,i)=>Vector3.Distance(t.localPosition,pos[i])).Max(),maxAngle=bind.Select((t,i)=>Quaternion.Angle(t.localRotation,rot[i])).Max()};File.WriteAllText(Output+"/build-restore.json",JsonConvert.SerializeObject(restore,Formatting.Indented));
   AssetDatabase.CreateAsset(clip,Root+"/Jog.anim");
   var controller=AnimatorController.CreateAnimatorControllerAtPath(Root+"/Sample.controller");controller.AddParameter("Mode",AnimatorControllerParameterType.Int);var sm=controller.layers[0].stateMachine;
   var clips=new[]{AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaGenericV1/Idle.anim"),clip,AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRunV1/Run.anim")};
   for(int i=0;i<3;i++){var state=sm.AddState(new[]{"Idle","Jog","Run"}[i]);state.motion=clips[i];if(i==0)sm.defaultState=state;var transition=sm.AddAnyStateTransition(state);transition.canTransitionToSelf=false;transition.hasExitTime=false;transition.hasFixedDuration=true;transition.duration=.22f;transition.AddCondition(AnimatorConditionMode.Equals,i,"Mode");}
   a.runtimeAnimatorController=controller;a.applyRootMotion=false;a.enabled=true;
   PrefabUtility.SaveAsPrefabAsset(placement.gameObject,Root+"/JogSample.prefab");
   var p=placement.gameObject.AddComponent<JogSamplePreviewV2>();p.Actor=a;p.SourceCamera=camera;
   AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
   var result=new{clip=clip.name,clip.length,clip.frameRate,bindings=AnimationUtility.GetCurveBindings(clip).Length,restore,scene=scene.path};File.WriteAllText(Output+"/build.json",JsonConvert.SerializeObject(result,Formatting.Indented));return result;
  }
 }
}
