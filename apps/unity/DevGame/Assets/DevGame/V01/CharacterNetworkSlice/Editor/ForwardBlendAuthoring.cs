using System;
using System.IO;
using DevGame.V01.Presentation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace DevGame.V01.CharacterNetworkSlice.EditorTools
{
    /// <summary>Source-only entry r3. Запускать только после новой передачи Editor куратором.</summary>
    public static class ForwardBlendAuthoring
    {
        private const string Root="Assets/DevGame/V01/CharacterNetworkSlice/";
        private const string ControllerPath=Root+"ContinuousForwardR3.controller";
        private const string ProfilePath=Root+"FirstServerMaleR3.asset";
        public static void CreateControllerAndProfile()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(ControllerPath) || File.Exists(ProfilePath))
                throw new InvalidOperationException("CHAR_R3_AUTHORING_GUARD");
            var original=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>(Root+"FirstServerMale.asset");
            var clips=new[]{
                AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaGenericV1/Idle.anim"),
                AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaJogV2/Jog.anim"),
                AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRunV1/Run.anim")};
            if(original==null || Array.Exists(clips,c=>c==null))throw new InvalidOperationException("CHAR_R3_INPUT_REQUIRED");
            var controller=AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("Speed",AnimatorControllerParameterType.Float);
            controller.AddParameter("Phase",AnimatorControllerParameterType.Float);
            var tree=new BlendTree{name="Continuous forward",blendType=BlendTreeType.Simple1D,blendParameter="Speed",useAutomaticThresholds=false};
            AssetDatabase.AddObjectToAsset(tree,controller);
            tree.children=new[]{
                new ChildMotion{motion=clips[0],threshold=0,timeScale=1,cycleOffset=0},
                new ChildMotion{motion=clips[1],threshold=3.5f,timeScale=1,cycleOffset=0},
                new ChildMotion{motion=clips[2],threshold=6,timeScale=1,cycleOffset=0}};
            var state=controller.layers[0].stateMachine.AddState("Continuous forward");state.motion=tree;
            state.timeParameter="Phase";state.timeParameterActive=true;state.writeDefaultValues=true;
            controller.layers[0].stateMachine.defaultState=state;
            var profile=UnityEngine.Object.Instantiate(original);profile.name="FirstServerMaleR3";
            profile.catalogId="v01-zone/owner-kolya-forward-r3";profile.controller=controller;
            profile.continuousForwardBlend=true;profile.speedParameter="Speed";profile.phaseParameter="Phase";
            AssetDatabase.CreateAsset(profile,ProfilePath);AssetDatabase.SaveAssets();
            // R2 profile/controller/prefab/scene не переназначаются этой подготовкой.
        }
    }
}
