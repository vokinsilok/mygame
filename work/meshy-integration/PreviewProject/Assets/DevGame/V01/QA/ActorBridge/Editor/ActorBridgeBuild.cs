using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace DevGame.V01.QA.ActorBridge.Editor
{
    public static class ActorBridgeBuild
    {
        public static void Run()
        {
            var output=Environment.GetEnvironmentVariable("DEVGAME_ACTOR_OUT");int code=1;
            try
            {
                AuthoritySafetyChecks.Run(output);
                const string scene="Assets/DevGame/V01/QA/ActorBridge/ActorBridgeTest.unity";
                var current=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);new GameObject("ActorBridgeCapacityExplicit").AddComponent<ActorBridgeCapacity>();var game=new GameObject("ActorBridgeGameExplicit").AddComponent<ActorBridgeGame>();game.playerPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/V01/CharacterNetworkSlice/R5/AvatarR5.prefab");EditorSceneManager.SaveScene(current,scene);
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes=new[]{scene},target=BuildTarget.StandaloneOSX,subtarget=(int)StandaloneBuildSubtarget.Player,locationPathName=Path.Combine(output,"Mac/ActorBridge.app"),options=BuildOptions.Development });
                File.WriteAllText(Path.Combine(output,"build-results.json"),new JObject { ["result"]=report.summary.result.ToString(),["errors"]=report.summary.totalErrors,["warnings"]=report.summary.totalWarnings,["seconds"]=report.summary.totalTime.TotalSeconds }.ToString());
                if(report.summary.result==BuildResult.Succeeded)code=0;
            }
            catch(Exception e) { File.WriteAllText(Path.Combine(output,"build-error.json"),new JObject { ["error"]=e.ToString() }.ToString()); }
            EditorApplication.Exit(code);
        }
    }
}
