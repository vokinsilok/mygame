#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.QA
{
    public static class BlockoutQaRunner
    {
        private static double started;
        private static string output;
        [InitializeOnLoadMethod]
        private static void Resume()
        {
            if (!SessionState.GetBool("MAP_QA_RUNNING", false)) return;
            output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../../work/qa-map004"));
            started = SessionState.GetFloat("MAP_QA_STARTED", 0);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }
        public static void Run()
        {
            string[] args = Environment.GetCommandLineArgs();
            int sceneArgument = Array.IndexOf(args, "-map004Scene");
            if (sceneArgument < 0 || sceneArgument+1 >= args.Length) throw new ArgumentException("MAP_QA_SCENE_REQUIRED");
            output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../../work/qa-map004"));
            Directory.CreateDirectory(output);
            string complete = Path.Combine(output, "complete.txt");
            if (File.Exists(complete)) File.Delete(complete);
            EditorSceneManager.OpenScene(args[sceneArgument+1]);
            started = EditorApplication.timeSinceStartup;
            SessionState.SetBool("MAP_QA_RUNNING", true);
            SessionState.SetFloat("MAP_QA_STARTED", (float)started);
            EditorApplication.update += Tick;
            EditorApplication.isPlaying = true;
        }
        private static void Tick()
        {
            if (File.Exists(Path.Combine(output, "complete.txt")))
            {
                string reportPath = Path.Combine(output, "report.json");
                var report = File.Exists(reportPath) ? JsonUtility.FromJson<BlockoutDiagnosticHarness.Report>(File.ReadAllText(reportPath)) : null;
                int exitCode = report != null && report.status == "passed" ? 0 : 1;
                SessionState.SetBool("MAP_QA_RUNNING", false);
                EditorApplication.update -= Tick;
                EditorApplication.isPlaying = false;
                EditorApplication.Exit(exitCode);
            }
            else if (EditorApplication.timeSinceStartup-started > 3000)
            {
                Debug.LogError("MAP_QA_EDITOR_DEADLINE"); EditorApplication.Exit(2);
            }
        }
    }
}
#endif
