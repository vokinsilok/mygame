using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using DevGame.Prototype.Core;
using DevGame.V01.Runtime.Vitals;
using DevGame.V01.Gameplay;
using DevGame.V01.Gameplay.Server;
using Unity.Netcode;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
namespace DevGame.Zone.V01.EditorTools
{
    [InitializeOnLoad]
    public static class GameplayBuild
    {
        const string Scene="Assets/Extensions/Zone/V01/GameplayComposition.unity";
        const string Prefab="Assets/Extensions/Zone/V01/GameplayAvatar.prefab";
        const string Key="DevGame.Gameplay.ServerConfig";
        static GameplayServerBoot boot;
        static GameplayBuild(){EditorApplication.playModeStateChanged+=Changed;}
        public static void Prepare()
        {
            if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)throw new InvalidOperationException("GAMEPLAY_DIRTY_SCENE");
            EditorSceneManager.OpenScene(Scene);
            var entry=UnityEngine.Object.FindFirstObjectByType<GameplayEntry>();
            if(!File.Exists(Prefab))
            {
                var obj=new GameObject("Gameplay technical capsule");obj.AddComponent<NetworkObject>();
                var cc=obj.AddComponent<CharacterController>();cc.height=1.8f;cc.radius=.35f;cc.center=new Vector3(0,.9f,0);obj.AddComponent<PrototypeAvatar>();obj.AddComponent<NetworkVitalsAdapter>();
                var body=GameObject.CreatePrimitive(PrimitiveType.Capsule);body.transform.SetParent(obj.transform,false);body.transform.localPosition=new Vector3(0,.9f,0);body.transform.localScale=new Vector3(.7f,.9f,.7f);UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
                PrefabUtility.SaveAsPrefabAsset(obj,Prefab);UnityEngine.Object.DestroyImmediate(obj);
            }
            var game=entry.GetComponent<GameplayNetworkGame>()??entry.gameObject.AddComponent<GameplayNetworkGame>();game.entry=entry;game.playerPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);game.observer=Camera.main;
            if(entry.GetComponent<NativeEvidenceCapture>()==null)entry.gameObject.AddComponent<NativeEvidenceCapture>();
            if(entry.GetComponent<GameplayStartup>()==null)entry.gameObject.AddComponent<GameplayStartup>();
            EditorSceneManager.SaveScene(entry.gameObject.scene);AssetDatabase.SaveAssets();
        }
        public static void BuildMac(){Build(BuildTarget.StandaloneOSX,false,"Mac/Gameplay.app");}
        public static void BuildWindows(){Build(BuildTarget.StandaloneWindows64,false,"Windows/Gameplay.exe");}
        public static void BuildLinux(){Build(BuildTarget.StandaloneLinux64,true,"Linux/GameplayServer");}
        static void Build(BuildTarget target,bool server,string relative)
        {
            string output=Environment.GetEnvironmentVariable("DEVGAME_GAMEPLAY_BUILD_OUT");Directory.CreateDirectory(output);int exit=1;
            try
            {
                Prepare();string location=Path.Combine(output,relative);if(File.Exists(location)||Directory.Exists(location))throw new InvalidOperationException("GAMEPLAY_BUILD_EXISTS");
                var scenes=new[]{Scene}.Concat(Directory.GetFiles("Assets/Extensions/Zone/Blockout/Generated/Scenes","Chunk_*.unity").OrderBy(x=>x,StringComparer.Ordinal)).ToArray();
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=scenes,target=target,subtarget=server?(int)StandaloneBuildSubtarget.Server:(int)StandaloneBuildSubtarget.Player,locationPathName=location,options=BuildOptions.Development});
                File.WriteAllText(Path.Combine(output,target+".json"),new JObject{["result"]=report.summary.result.ToString(),["errors"]=report.summary.totalErrors,["warnings"]=report.summary.totalWarnings,["seconds"]=report.summary.totalTime.TotalSeconds,["scenes"]=scenes.Length}.ToString());if(report.summary.result==BuildResult.Succeeded)exit=0;
            }
            catch(Exception e){File.WriteAllText(Path.Combine(output,target+"-error.txt"),e.ToString());}
            EditorApplication.Exit(exit);
        }
        public static void Server()
        {SessionState.SetString(Key,Environment.GetEnvironmentVariable("DEVGAME_GAMEPLAY_SERVER_CONFIG"));EditorSceneManager.OpenScene(Scene);EditorApplication.EnterPlaymode();}
        static void Changed(PlayModeStateChange state)
        {
            string path=SessionState.GetString(Key,"");if(state!=PlayModeStateChange.EnteredPlayMode||path=="")return;SessionState.EraseString(Key);
            try{var game=UnityEngine.Object.FindFirstObjectByType<GameplayNetworkGame>();var world=game.GetComponent<ZoneGameplayWorld>();boot=game.gameObject.AddComponent<GameplayServerBoot>();boot.Begin(game,path,world.mapId,world.mapRevision,world.mapSha256);EditorApplication.update+=Monitor;}
            catch(Exception e){File.WriteAllText(path+".error",e.ToString());EditorApplication.Exit(1);}
        }
        static void Monitor(){if(boot!=null&&boot.Complete){EditorApplication.update-=Monitor;EditorApplication.Exit(0);}}
    }
}
