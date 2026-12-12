using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace DevGame.LaunchHandoffRnd.Editor
{
    public static class HandoffBuild
    {
        public static void Run()
        {
            string output=Environment.GetEnvironmentVariable("DEVGAME_LHR_OUT"); int exit=1; var results=new JArray();
            try
            {
                const string scene="Assets/DevGame/V01/QA/LaunchHandoffRnd/HandoffTest.unity";
                var own=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                new GameObject("ExplicitTestOnlyHandoff").AddComponent<HandoffProbe>(); EditorSceneManager.SaveScene(own,scene);
                foreach(var target in new[]{BuildTarget.StandaloneOSX,BuildTarget.StandaloneLinux64})
                {
                    string path=Path.Combine(output,target==BuildTarget.StandaloneOSX?"builds/Mac/Handoff.app":"builds/Linux/HandoffServer"); Directory.CreateDirectory(Path.GetDirectoryName(path));
                    var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes=new[]{scene},target=target,subtarget=(int)(target==BuildTarget.StandaloneLinux64?StandaloneBuildSubtarget.Server:StandaloneBuildSubtarget.Player),locationPathName=path,options=BuildOptions.Development });
                    results.Add(new JObject { ["target"]=target.ToString(),["result"]=report.summary.result.ToString(),["errors"]=report.summary.totalErrors,["warnings"]=report.summary.totalWarnings,["seconds"]=report.summary.totalTime.TotalSeconds });
                    if(report.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException("BUILD_FAILED");
                }
                exit=0;
            }
            catch(Exception e) { File.WriteAllText(Path.Combine(output,"build-error.json"),new JObject { ["error"]=e.ToString() }.ToString()); }
            finally { File.WriteAllText(Path.Combine(output,"build-results.json"),results.ToString()); EditorApplication.Exit(exit); }
        }
    }
}
