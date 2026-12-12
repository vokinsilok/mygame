using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
namespace DevGame.V01.QA.ActorBridge.Editor
{
    public static class ActorBridgeTargetBuilds
    {
        public static void Run()
        {
            string output=Environment.GetEnvironmentVariable("DEVGAME_ACTOR_OUT");var results=new JArray();int code=1;
            try
            {
                foreach(var target in new[]{BuildTarget.StandaloneWindows64,BuildTarget.StandaloneLinux64})
                {
                    bool dedicated=target==BuildTarget.StandaloneLinux64;string path=Path.Combine(output,dedicated?"Linux/ActorBridgeServer":"Windows/ActorBridge.exe");Directory.CreateDirectory(Path.GetDirectoryName(path));
                    var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes=new[]{"Assets/DevGame/V01/QA/ActorBridge/ActorBridgeTest.unity"},target=target,subtarget=(int)(dedicated?StandaloneBuildSubtarget.Server:StandaloneBuildSubtarget.Player),locationPathName=path,options=BuildOptions.Development });
                    results.Add(new JObject { ["target"]=target.ToString(),["result"]=report.summary.result.ToString(),["errors"]=report.summary.totalErrors,["warnings"]=report.summary.totalWarnings,["seconds"]=report.summary.totalTime.TotalSeconds });
                    if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("BUILD_FAILED");
                }
                code=0;
            }
            catch(Exception e) { File.WriteAllText(Path.Combine(output,"build-error.json"),new JObject { ["error"]=e.ToString() }.ToString()); }
            File.WriteAllText(Path.Combine(output,"build-results.json"),results.ToString());EditorApplication.Exit(code);
        }
    }
}
