using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build.Player;

namespace DevGame.V01.QA.GameplayTransport
{
    public static class GameplayTransportCompileProbe
    {
        public static void Run()
        {
            string output = Environment.GetEnvironmentVariable("DEVGAME_TRANSPORT_OUT");
            var result = new JObject();
            int code = 1;
            try
            {
                foreach (var server in new[] { false, true })
                {
                    var name = server ? "linux-server" : "mac-client";
                    var directory = Path.Combine(output, name);
                    Directory.CreateDirectory(directory);
                    var settings = new ScriptCompilationSettings { target = server ? BuildTarget.StandaloneLinux64 : BuildTarget.StandaloneOSX,
                        group = BuildTargetGroup.Standalone, subtarget = (int)(server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player),
                        options = ScriptCompilationOptions.DevelopmentBuild };
                    var compiled = PlayerBuildInterface.CompilePlayerScripts(settings, directory);
                    result[name] = new JObject { ["assemblies"] = new JArray(compiled.assemblies),
                        ["compiled"] = compiled.assemblies.Count > 0, ["nativeRuntimeTested"] = false };
                }
                code = 0;
            }
            catch (Exception e) { result["error"] = e.GetType().Name + ": " + e.Message; }
            finally { File.WriteAllText(Path.Combine(output, "compile-result.json"), result.ToString()); }
            EditorApplication.Exit(code);
        }
    }
}
