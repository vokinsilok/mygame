using System;
using System.IO;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace DevGame.Integration.EditorTools
{
    public static class PrototypeVerification
    {
        public static void RunEditMode()
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            var callback = new Results();
            api.RegisterCallbacks(callback);
            try
            {
                api.Execute(new ExecutionSettings(new Filter {
                    testMode = TestMode.EditMode, assemblyNames = new[] { "DevGame.Prototype.Tests", "DevGame.Prototype.IntegrationTests" }
                }) { runSynchronously = true });
                if (!callback.Finished || callback.Failed != 0 || callback.Passed == 0)
                    throw new InvalidOperationException("PROTO_EDITMODE_FAILED");
                Debug.Log("PROTO_EDITMODE_PASSED count=" + callback.Passed);
            }
            finally { api.UnregisterCallbacks(callback); UnityEngine.Object.DestroyImmediate(api); }
        }

        private sealed class Results : ICallbacks
        {
            public bool Finished;
            public int Failed, Passed;
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void RunFinished(ITestResultAdaptor result)
            {
                string path = Path.GetFullPath("../../../work/prototype-fix1/editmode-results.xml");
                TestRunnerApi.SaveResultToFile(result, path);
                Finished = true; Failed = result.FailCount; Passed = result.PassCount;
            }
        }
    }
}
