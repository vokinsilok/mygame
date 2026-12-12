using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.V01.QA.GameplayTransport
{
    public static class WalletSdkBuilds
    {
        public static void Run()
        {
            string output=Environment.GetEnvironmentVariable("DEVGAME_TRANSPORT_OUT");var results=new JArray();int code=1;
            try
            {
                const string scene="Assets/DevGame/V01/QA/GameplayTransport/WalletSdkBuild.unity";
                var created=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                new GameObject("WalletSdkBuildMarker").AddComponent<WalletSdkBuildMarker>();EditorSceneManager.SaveScene(created,scene);
                var inputs=new JObject();foreach(var path in Directory.GetFiles("Assets/DevGame/V01/Runtime/GameplayTransport","*",SearchOption.AllDirectories))
                    using(var sha=SHA256.Create())inputs[path]=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();
                File.WriteAllText(Path.Combine(output,"build-input.json"),inputs.ToString());
                foreach(var target in new[]{BuildTarget.StandaloneOSX,BuildTarget.StandaloneWindows64,BuildTarget.StandaloneLinux64})
                {
                    bool server=target==BuildTarget.StandaloneLinux64;
                    if(!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone,target))throw new InvalidOperationException("BUILD_TARGET_UNAVAILABLE_"+target);
                    string path=Path.Combine(output,"builds",server?"Linux/WalletSdkServer":target==BuildTarget.StandaloneOSX?"Mac/WalletSdk.app":"Windows/WalletSdk.exe");Directory.CreateDirectory(Path.GetDirectoryName(path));
                    var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes=new[]{scene},target=target,subtarget=(int)(server?StandaloneBuildSubtarget.Server:StandaloneBuildSubtarget.Player),locationPathName=path,options=BuildOptions.Development });
                    results.Add(new JObject { ["target"]=target.ToString(),["server"]=server,["result"]=report.summary.result.ToString(),["errors"]=report.summary.totalErrors,["warnings"]=report.summary.totalWarnings,["bytes"]=(long)report.summary.totalSize,["seconds"]=report.summary.totalTime.TotalSeconds,["path"]=path,["nativeRuntimeTested"]=false });
                    File.WriteAllText(Path.Combine(output,"build-results.json"),results.ToString());if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("SDK_BUILD_FAILED_"+target);
                }
                code=0;
            }
            catch(Exception error) { File.WriteAllText(Path.Combine(output,"build-error.json"),new JObject { ["error"]=error.ToString() }.ToString()); }
            finally { File.WriteAllText(Path.Combine(output,"build-results.json"),results.ToString()); }
            EditorApplication.Exit(code);
        }
    }
}
