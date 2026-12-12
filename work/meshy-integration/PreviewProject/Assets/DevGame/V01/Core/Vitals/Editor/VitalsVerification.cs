using System;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using UnityEngine.SceneManagement;
using DevGame.V01.Vitals.Verification;

namespace DevGame.V01.Vitals.EditorTools
{
    public static class VitalsVerification
    {
        private const string Scene="Assets/DevGame/V01/Core/Vitals/Verification/VitalsCompile.unity";
        private static string Output=>Path.GetFullPath("../../../work/v01/core-vitals/candidate3");
        public static void CreateScene()
        {
            if(EditorApplication.isPlaying || SceneManager.GetActiveScene().isDirty || File.Exists(Scene))throw new InvalidOperationException("V01_VITALS_SCENE_GUARD");
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            new GameObject("Shared vitals compilation probe").AddComponent<VitalsBuildProbe>();
            EditorSceneManager.SaveScene(scene,Scene);
        }
        public static void Tests()
        {
            var api=ScriptableObject.CreateInstance<TestRunnerApi>();var callback=new Results();api.RegisterCallbacks(callback);
            try
            {
                api.Execute(new ExecutionSettings(new Filter {testMode=TestMode.EditMode,assemblyNames=new[]{"DevGame.V01.Vitals.Tests"}}){runSynchronously=true});
                if(!callback.Finished || callback.Failed!=0 || callback.Passed==0)throw new InvalidOperationException("V01_VITALS_TESTS_FAILED");
            }
            finally{api.UnregisterCallbacks(callback);UnityEngine.Object.DestroyImmediate(api);}
        }
        public static void BuildClient()=>Build(false);
        public static void BuildServer()=>Build(true);
        private static void Build(bool server)
        {
            string path="Builds/V01/CoreVitals/Candidate3/"+(server?"Dedicated/VitalsServer":"Client/VitalsClient.app");
            if(File.Exists(path) || Directory.Exists(path))throw new InvalidOperationException("V01_VITALS_BUILD_EXISTS");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {scenes=new[]{Scene},locationPathName=path,
                target=server?BuildTarget.StandaloneLinux64:BuildTarget.StandaloneOSX,
                subtarget=(int)(server?StandaloneBuildSubtarget.Server:StandaloneBuildSubtarget.Player),options=BuildOptions.Development});
            var summary=report.summary;
            File.WriteAllText(Output+(server?"/dedicated-build.json":"/client-build.json"),JsonConvert.SerializeObject(new{
                result=summary.result.ToString(),summary.totalErrors,summary.totalWarnings,bytes=summary.totalSize,seconds=summary.totalTime.TotalSeconds,path,scenes=new[]{Scene}
            },Formatting.Indented));
            if(summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("V01_VITALS_BUILD_FAILED");
        }
        private sealed class Results : ICallbacks
        {
            public bool Finished; public int Passed,Failed;
            public void RunStarted(ITestAdaptor testsToRun){}
            public void TestStarted(ITestAdaptor test){}
            public void TestFinished(ITestResultAdaptor result){}
            public void RunFinished(ITestResultAdaptor result)
            {
                TestRunnerApi.SaveResultToFile(result,Output+"/editmode-results.xml");Finished=true;Passed=result.PassCount;Failed=result.FailCount;
            }
        }
    }
}
