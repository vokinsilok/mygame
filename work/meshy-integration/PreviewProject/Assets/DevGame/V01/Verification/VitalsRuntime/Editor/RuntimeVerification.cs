using System;
using System.IO;
using DevGame.Prototype.Core;
using DevGame.V01.Runtime.Vitals;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.V01.Verification.VitalsRuntime.EditorTools
{
    public static class RuntimeVerification
    {
        public const string Root="Assets/DevGame/V01/Verification/VitalsRuntime/";
        private static string Output=>Path.GetFullPath("../../../work/v01/core-vitals-runtime/fix3");
        public static void Create()
        {
            if(File.Exists(Root+"Runtime.unity") || UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("VITALS_HARNESS_SCENE_GUARD");
            var prefab=new GameObject("Runtime capsule");prefab.AddComponent<NetworkObject>();
            var controller=prefab.AddComponent<CharacterController>();controller.height=1.8f;controller.radius=.35f;controller.center=new Vector3(0,.9f,0);
            prefab.AddComponent<PrototypeAvatar>();prefab.AddComponent<NetworkVitalsAdapter>();
            var body=GameObject.CreatePrimitive(PrimitiveType.Capsule);body.transform.SetParent(prefab.transform,false);body.transform.localPosition=new Vector3(0,.9f,0);body.transform.localScale=new Vector3(.7f,.9f,.7f);
            UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
            var asset=PrefabUtility.SaveAsPrefabAsset(prefab,Root+"RuntimeAvatar.prefab");UnityEngine.Object.DestroyImmediate(prefab);
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Synthetic floor";floor.transform.position=new Vector3(0,-.5f,0);floor.transform.localScale=new Vector3(180,1,380);
            var light=new GameObject("Test light").AddComponent<Light>();light.type=LightType.Directional;light.transform.rotation=Quaternion.Euler(45,-30,0);
            new GameObject("Isolated runtime harness").AddComponent<RuntimeHarness>().avatarPrefab=asset;
            EditorSceneManager.SaveScene(scene,Root+"Runtime.unity");AssetDatabase.SaveAssets();
        }
        public static void EditTests()
        {
            var api=ScriptableObject.CreateInstance<TestRunnerApi>();var callback=new Results();api.RegisterCallbacks(callback);
            try
            {
                api.Execute(new ExecutionSettings(new Filter {testMode=TestMode.EditMode,assemblyNames=new[]{"DevGame.V01.VitalsRuntime.Tests","DevGame.V01.Vitals.Tests","DevGame.Prototype.Tests"}}){runSynchronously=true});
                if(!callback.Finished || callback.Failed!=0 || callback.Passed==0)throw new InvalidOperationException("VITALS_RUNTIME_TESTS_FAILED");
            }
            finally {api.UnregisterCallbacks(callback);UnityEngine.Object.DestroyImmediate(api);}
        }
        private sealed class Results:ICallbacks
        {
            public bool Finished;public int Failed,Passed;
            public void RunStarted(ITestAdaptor tests){}
            public void TestStarted(ITestAdaptor test){}
            public void TestFinished(ITestResultAdaptor test){}
            public void RunFinished(ITestResultAdaptor result)
            {TestRunnerApi.SaveResultToFile(result,Output+"/editmode-results.xml");Finished=true;Failed=result.FailCount;Passed=result.PassCount;}
        }
        public static void VerifyAndBuildClient() { EditTests();BuildClient(); }
        public static void BuildClient()=>Build(false);
        public static void BuildServer()=>Build(true);
        private static void Build(bool server)
        {
            string path="Builds/V01/CoreVitalsRuntime/Fix3/"+(server?"Dedicated/RuntimeServer":"Client/RuntimeClient.app");
            if(File.Exists(path)||Directory.Exists(path))throw new InvalidOperationException("VITALS_RUNTIME_OUTPUT_EXISTS");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {scenes=new[]{Root+"Runtime.unity"},locationPathName=path,
                target=server?BuildTarget.StandaloneLinux64:BuildTarget.StandaloneOSX,
                subtarget=(int)(server?StandaloneBuildSubtarget.Server:StandaloneBuildSubtarget.Player),options=BuildOptions.Development});
            var summary=report.summary;
            File.WriteAllText(Output+(server?"/dedicated-build.json":"/client-build.json"),JsonConvert.SerializeObject(new {result=summary.result.ToString(),summary.totalErrors,summary.totalWarnings,bytes=summary.totalSize,seconds=summary.totalTime.TotalSeconds,path},Formatting.Indented));
            if(summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("VITALS_RUNTIME_BUILD_FAILED");
        }
    }
}
