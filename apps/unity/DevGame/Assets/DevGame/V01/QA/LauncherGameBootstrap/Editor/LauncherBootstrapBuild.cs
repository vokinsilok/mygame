using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
namespace DevGame.V01.Bootstrap.EditorTools
{
    public static class LauncherBootstrapBuild
    {
        public static void Mac()=>Build(BuildTarget.StandaloneOSX,false,"Mac/Gameplay.app");
        public static void Windows()=>Build(BuildTarget.StandaloneWindows64,false,"Windows/Gameplay.exe");
        public static void Linux()=>Build(BuildTarget.StandaloneLinux64,true,"Linux/GameplayServer");
        static void Build(BuildTarget target,bool server,string relative)
        {
            int exit=1;string output=Environment.GetEnvironmentVariable("DEVGAME_BOOTSTRAP_BUILD_OUT");
            try
            {
                if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output))throw new InvalidOperationException("BOOTSTRAP_BUILD_OUTPUT");
                Directory.CreateDirectory(output);string path=Path.Combine(output,relative);
                if(File.Exists(path)||Directory.Exists(path))throw new InvalidOperationException("BOOTSTRAP_BUILD_EXISTS");
                var scenes=new[]{"Assets/Extensions/Zone/V01/GameplayComposition.unity"}.Concat(Directory.GetFiles("Assets/Extensions/Zone/Blockout/Generated/Scenes","Chunk_*.unity").OrderBy(p=>p,StringComparer.Ordinal)).ToArray();
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=scenes,target=target,subtarget=server?(int)StandaloneBuildSubtarget.Server:(int)StandaloneBuildSubtarget.Player,locationPathName=path,options=BuildOptions.Development});
                File.WriteAllText(Path.Combine(output,target+".json"),"{\"result\":\""+report.summary.result+"\",\"errors\":"+report.summary.totalErrors+",\"warnings\":"+report.summary.totalWarnings+",\"seconds\":"+report.summary.totalTime.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)+"}");
                if(report.summary.result==BuildResult.Succeeded)exit=0;
            }
            catch(Exception e){if(!string.IsNullOrEmpty(output))File.WriteAllText(Path.Combine(output,"build-error.txt"),e.ToString());}
            EditorApplication.Exit(exit);
        }
    }
}
