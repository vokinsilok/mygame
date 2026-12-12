using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DevGame.S1;
using DevGame.S1.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S4.Editor
{
    // Только сборка явно изготовленного derivative; генератор карты здесь не вызывается.
    public static class S4Builder
    {
        public const string ScenePath="Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity";
        const string AuthorScene="Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
        const string AuthorSHA="f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4";
        [Serializable] sealed class Identity
        {
            public string schema="devgame-build-v1",profile_id=S1Game.Version=="s5.0.0-dev"?"s5":"s4",profile_revision=S1Game.Version;
            public string protocol="s1-v1",product="DevGameS4",product_version=S1Game.Version=="s5.0.0-dev"?"5.0.0":"4.0.0";
            public int network_protocol=S1Game.NetworkProtocol;
            public string target,role,entrypoint,entrypoint_sha256,world_manifest_sha256;
        }
        static string Hash(string path)
        {
            using var f=File.OpenRead(path);using var sha=SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();
        }
        // Отдельный явный шаг ДО source freeze. Build далее только проверяет эти настройки.
        public static void PrepareBuildInputs()
        {
            if(Hash(AuthorScene)!=AuthorSHA||!((S1Game.Version=="s4.0.0-dev"&&S1Game.NetworkProtocol==205)||(S1Game.Version=="s5.0.0-dev"&&S1Game.NetworkProtocol==206)))
                throw new InvalidOperationException("S4_BUILD_INPUT_PROFILE");
            S3Builder.EnsurePresentationSupport();
            PlayerSettings.productName="DevGameS4";PlayerSettings.bundleVersion=S1Game.Version=="s5.0.0-dev"?"5.0.0":"4.0.0";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone,"com.devgame.s4");
            AssetDatabase.SaveAssets();
            S4BuildReadiness.Inspect();
        }
        public static void BuildMacClient()=>Build(BuildTarget.StandaloneOSX,false,"Builds/S4/macOS/DevGameS4.app");
        public static void BuildWindowsClient()=>Build(BuildTarget.StandaloneWindows64,false,"Builds/S4/windows/DevGameS4.exe");
        public static void BuildLinuxArm64Server()
        {
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.StandaloneLinux64||EditorUserBuildSettings.standaloneBuildSubtarget!=StandaloneBuildSubtarget.Server)
                throw new InvalidOperationException("S4_REQUIRES_LINUX_SERVER_TARGET");
            var backend=PlayerSettings.GetScriptingBackend(NamedBuildTarget.Server);
            var arch=UnityEditor.LinuxStandalone.UserBuildSettings.architecture;
            try
            {
                UnityEditor.LinuxStandalone.UserBuildSettings.architecture=UnityEditor.Build.OSArchitecture.ARM64;
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Server,ScriptingImplementation.IL2CPP);
                Build(BuildTarget.StandaloneLinux64,true,"Builds/S4/linux-arm64/DevGameS4Server");
                using var f=File.OpenRead("Builds/S4/linux-arm64/DevGameS4Server");var h=new byte[20];
                if(f.Read(h,0,h.Length)!=h.Length||h[18]!=183||h[19]!=0)throw new InvalidOperationException("S4_SERVER_NOT_ARM64");
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Server,backend);
                UnityEditor.LinuxStandalone.UserBuildSettings.architecture=arch;
            }
        }
        static void Build(BuildTarget target,bool server,string path)
        {
            if(!((S1Game.Version=="s4.0.0-dev"&&S1Game.NetworkProtocol==205)||(S1Game.Version=="s5.0.0-dev"&&S1Game.NetworkProtocol==206)))throw new InvalidOperationException("S4_PROFILE_VERSION_NOT_INTEGRATED");
            for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("S4_UNSAVED_SCENE");
            if(Hash(AuthorScene)!=AuthorSHA)throw new InvalidOperationException("S4_AUTHOR_S3_CHANGED");
            if(!File.Exists(ScenePath))throw new FileNotFoundException("S4_DERIVATIVE_NOT_AUTHORED",ScenePath);
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            var games=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<S1Game>(true)).ToArray();
            if(games.Length!=1)throw new InvalidOperationException("S4_SINGLE_GAME_REQUIRED");
            var bootstrap=games[0].GetComponent<S4WorldBootstrap>();
            var population=games[0].GetComponent<S4PopulationContent>();
            var vehicles=games[0].GetComponent<S4VehicleContent>();
            if(bootstrap==null||bootstrap.OriginalManifest==null||population==null||vehicles==null||
                population.Roles.Length!=16||population.Roles.Any(r=>r==null||r.Prefab==null)||
                vehicles.Vehicles.Length!=9||vehicles.Vehicles.Any(v=>v==null||v.Prefab==null))
                throw new InvalidOperationException("S4_AUTHORED_CONTENT_BINDINGS_REQUIRED");
            string manifestPath=AssetDatabase.GetAssetPath(bootstrap.OriginalManifest);
            string manifestSHA=Hash(manifestPath);
            var manifest=JsonUtility.FromJson<S4BootstrapManifest>(bootstrap.OriginalManifest.text);
            if(manifestSHA!=bootstrap.ExpectedManifestSha256||manifest==null||manifest.BuildScenes==null||
                !manifest.BuildScenes.Contains(ScenePath)||manifest.BuildScenes.Any(s=>!File.Exists(s)))
                throw new InvalidOperationException("S4_WORLD_SCENE_SET_NOT_BOUND");
            if(PlayerSettings.productName!="DevGameS4"||PlayerSettings.bundleVersion!=(S1Game.Version=="s5.0.0-dev"?"5.0.0":"4.0.0")||PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Standalone)!="com.devgame.s4")
                throw new InvalidOperationException("S4_BUILD_INPUTS_NOT_PREPARED");
            S1Builder.ActiveScenePath=ScenePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions {scenes=manifest.BuildScenes,target=target,
                subtarget=(int)(server?StandaloneBuildSubtarget.Server:StandaloneBuildSubtarget.Player),
                locationPathName=path,options=BuildOptions.Development});
            if(result.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("S4_BUILD_FAILED");
            if(Hash(AuthorScene)!=AuthorSHA)throw new InvalidOperationException("S4_AUTHOR_S3_CHANGED_AFTER_BUILD");
            string root=Path.GetDirectoryName(path);
            string entry=target==BuildTarget.StandaloneOSX?Path.GetFileName(path)+"/Contents/MacOS/DevGameS4":Path.GetFileName(path);
            var marker=new Identity{target=target.ToString(),role=server?"server":"client",entrypoint=entry,
                entrypoint_sha256=Hash(Path.Combine(root,entry)),world_manifest_sha256=manifestSHA};
            File.WriteAllText(Path.Combine(root,"s4-build.json"),JsonUtility.ToJson(marker,true));
            Debug.Log("S4_BUILD_COMPLETE "+target+" "+marker.role);
        }
    }
}
