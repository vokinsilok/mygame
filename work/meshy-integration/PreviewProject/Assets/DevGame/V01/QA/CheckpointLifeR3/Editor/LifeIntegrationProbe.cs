using System;
using System.IO;
using System.Linq;
using DevGame.Prototype.Core;
using DevGame.V01.Gameplay;
using DevGame.V01.Runtime.Vitals;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using DevGame.Prototype;
using DevGame.Prototype.Integration;

namespace DevGame.V01.QA.CheckpointLifeR3.Editor
{
    /// <summary>Только собственный TEST_ONLY стенд; исходная сцена открывается без сохранения.</summary>
    [InitializeOnLoad]
    public static class LifeIntegrationProbe
    {
        const string Key="DevGame.LifeR3.Probe";
        static bool supportReported;
        static bool stallInstalled;
        static ChunkCatalog navigationCatalog;
        static readonly System.Collections.Generic.Dictionary<ulong,Vector2Int> navigationTiles=new System.Collections.Generic.Dictionary<ulong,Vector2Int>();
        sealed class StalledCollision : IPrototypeWorldStreaming
        {
            readonly IPrototypeWorldStreaming real;readonly GameplayNetworkGame game;readonly string control;bool blocking;
            public StalledCollision(IPrototypeWorldStreaming real,GameplayNetworkGame game,string control){this.real=real;this.game=game;this.control=control;}
            public bool IsCollisionReady(Vector3 position,float radius)
            {
                if(File.Exists(control))
                {
                    string selected=File.ReadAllText(control).Trim();var point=game.entry.Layout.SpawnPosition+(selected=="TEST_SAFE_B"?new Vector3(3,0,0):Vector3.zero);
                    if(Mathf.Abs(position.x-point.x)<.05f&&Mathf.Abs(position.z-point.z)<.05f)
                    {if(!blocking){blocking=true;game.Report("LIFE_TEST_STALL_COLLISION",new JObject{["test_only"]=true,["point"]=selected});}return false;}
                }
                else if(blocking){blocking=false;game.Report("LIFE_TEST_STALL_RELEASED");}
                return real.IsCollisionReady(position,radius);
            }
            public void SetTargets(System.Collections.Generic.IReadOnlyList<Transform> targets)=>real.SetTargets(targets);
            public void BeginShutdown()=>real.BeginShutdown();
            public bool IsShutdownComplete=>real.IsShutdownComplete;
        }
        static LifeIntegrationProbe(){EditorApplication.playModeStateChanged+=Changed;}
        public static void Server()
        {
            string config=Environment.GetEnvironmentVariable("DEVGAME_GAMEPLAY_SERVER_CONFIG");
            var value=JObject.Parse(File.ReadAllText(config));
            if((string)value["environment"]!="test"||(bool?)value["test_only_clock_proof"]!=true)throw new InvalidOperationException("LIFE_PROBE_TEST_ONLY");
            SessionState.SetString(Key,(string)value["output"]);
            DevGame.Zone.V01.EditorTools.GameplayBuild.Server();
        }
        static void Changed(PlayModeStateChange state)
        {
            if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetString(Key,"")!="")
            {EditorApplication.update+=Monitor;if(Environment.GetEnvironmentVariable("DEVGAME_NAVIGATION_EVIDENCE")=="1"){SceneManager.sceneLoaded+=SceneLoaded;SceneManager.sceneUnloaded+=SceneUnloaded;}}
            if(state==PlayModeStateChange.ExitingPlayMode){EditorApplication.update-=Monitor;SceneManager.sceneLoaded-=SceneLoaded;SceneManager.sceneUnloaded-=SceneUnloaded;SessionState.EraseString(Key);}
        }
        static void SceneLoaded(Scene scene,LoadSceneMode mode)=>SceneEvent(scene,"QA_NAV_SCENE_LOADED");
        static void SceneUnloaded(Scene scene)=>SceneEvent(scene,"QA_NAV_SCENE_UNLOADED");
        static void SceneEvent(Scene scene,string code)
        {
            if(!scene.name.StartsWith("Chunk_",StringComparison.Ordinal))return;var game=UnityEngine.Object.FindFirstObjectByType<GameplayNetworkGame>();if(game==null)return;
            var actors=new JArray();foreach(var actor in UnityEngine.Object.FindObjectsByType<PrototypeAvatar>(FindObjectsSortMode.None))if(actor.IsSpawned)actors.Add(new JObject{["owner"]=(long)actor.OwnerClientId,["x"]=actor.transform.position.x,["z"]=actor.transform.position.z});
            game.Report(code,new JObject{["scene"]=scene.name,["actors"]=actors});
        }
        static void Navigation(GameplayNetworkGame game)
        {
            if(Environment.GetEnvironmentVariable("DEVGAME_NAVIGATION_EVIDENCE")!="1"||game==null)return;
            if(navigationCatalog==null)
            {var bridge=game.entry.worldProvider.GetComponent<PrototypeWorldBridge>();if(bridge==null)return;navigationCatalog=JsonUtility.FromJson<ChunkCatalog>(bridge.catalogAsset.text);}
            foreach(var actor in UnityEngine.Object.FindObjectsByType<PrototypeAvatar>(FindObjectsSortMode.None))
            {
                if(!actor.IsSpawned||!actor.IsServer)continue;var p=actor.transform.position;var tile=new Vector2Int(Mathf.FloorToInt((p.x+navigationCatalog.originX)/navigationCatalog.chunkSize),Mathf.FloorToInt((p.z+navigationCatalog.originZ)/navigationCatalog.chunkSize));
                if(navigationTiles.TryGetValue(actor.OwnerClientId,out var previous)&&previous==tile)continue;navigationTiles[actor.OwnerClientId]=tile;
                bool support=Physics.Raycast(p+Vector3.up*.1f,Vector3.down,out var hit,4,~0,QueryTriggerInteraction.Ignore);
                game.Report("QA_NAV_TILE_ENTER",new JObject{["owner"]=(long)actor.OwnerClientId,["tile_x"]=tile.x,["tile_z"]=tile.y,["x"]=p.x,["y"]=p.y,["z"]=p.z,["collision_ready"]=game.entry.World.IsCollisionReady(p,.5f),["ray_support"]=support,["support_y"]=support?(JToken)hit.point.y:JValue.CreateNull(),["accepted"]=(long)actor.LastAcceptedInputSequence.Value});
            }
        }
        static void Monitor()
        {
            string output=SessionState.GetString(Key,"");if(output=="")return;
            var game=UnityEngine.Object.FindFirstObjectByType<GameplayNetworkGame>();
            Navigation(game);
            if(!stallInstalled&&game!=null&&Environment.GetEnvironmentVariable("DEVGAME_LIFE_STALL_PROBE")=="1")
            {
                var setter=typeof(GameplayEntry).GetProperty("World").GetSetMethod(true);
                setter.Invoke(game.entry,new object[]{new StalledCollision(game.entry.World,game,output+".stall-spawn")});stallInstalled=true;
            }
            if(!supportReported&&game!=null&&game.entry.World.IsCollisionReady(game.entry.Layout.SpawnPosition,.5f))
            {
                Physics.SyncTransforms();var supports=new JArray();
                for(int i=0;i<2;i++)
                {
                    var position=game.entry.Layout.SpawnPosition+new Vector3(i*3,0,0);
                    if(Physics.Raycast(position+Vector3.up*.1f,Vector3.down,out var hit,4,~0,QueryTriggerInteraction.Ignore))supports.Add(new JObject{["point"]=i==0?"TEST_SAFE_A":"TEST_SAFE_B",["x"]=position.x,["y"]=hit.point.y,["z"]=position.z,["layout_y"]=position.y});
                }
                if(supports.Count==2){supportReported=true;game.Report("LIFE_TEST_LAYOUT_SUPPORT",new JObject{["supports"]=supports});}
            }
            if(!File.Exists(output+".die-test"))return;
            var avatar=UnityEngine.Object.FindObjectsByType<PrototypeAvatar>(FindObjectsSortMode.None).FirstOrDefault(a=>a.IsSpawned&&a.HasServerAuthority());
            if(game==null||avatar==null)return;
            File.Move(output+".die-test",output+".die-test-consumed");
            try
            {
                var adapter=avatar.GetComponent<NetworkVitalsAdapter>();int events=0;ServerDeath terminal=null;
                adapter.ServerDied+=value=>{events++;terminal=value;};
                adapter.ApplyServerDamage(100,ServerDeathCause.Environment,null);
                long at=adapter.CaptureServer().Snapshot.TimeMs;
                bool rejected=false;try{adapter.ApplyServerDamage(0,ServerDeathCause.Environment,null);}catch(InvalidOperationException){rejected=true;}
                for(int i=0;i<3;i++)adapter.Advance(.02f,true,true);
                if(events!=1||terminal==null||adapter.DeathTransitions!=1||!rejected||adapter.CaptureServer().Snapshot.TimeMs!=at||avatar.Ready.Value)throw new InvalidOperationException("LIFE_PROBE_DEATH_INVARIANT");
                game.Report("LIFE_TEST_SERVER_DAMAGE",new JObject{["test_only"]=true,["cause_origin"]="trusted_editor_fixture",["events"]=events,["death_transitions"]=adapter.DeathTransitions,["repeat_damage_rejected"]=rejected,["terminal_vitals_ms"]=at,["death_id"]=terminal.DeathId.ToString("D")});
            }
            catch(Exception error){game.Report("LIFE_TEST_FAILED",new JObject{["reason"]=error.ToString()});game.Finish();}
        }
        public static void BuildMac()=>Build(BuildTarget.StandaloneOSX,false,"Mac/Gameplay.app");
        public static void BuildWindows()=>Build(BuildTarget.StandaloneWindows64,false,"Windows/Gameplay.exe");
        public static void BuildLinux()=>Build(BuildTarget.StandaloneLinux64,true,"Linux/GameplayServer");
        static void Build(BuildTarget target,bool dedicated,string relative)
        {
            string output=Environment.GetEnvironmentVariable("DEVGAME_GAMEPLAY_BUILD_OUT");Directory.CreateDirectory(output);int code=1;
            try
            {
                string location=Path.Combine(output,relative);if(File.Exists(location)||Directory.Exists(location))throw new InvalidOperationException("LIFE_BUILD_EXISTS");
                var scenes=new[]{"Assets/Extensions/Zone/V01/GameplayComposition.unity"}.Concat(Directory.GetFiles("Assets/Extensions/Zone/Blockout/Generated/Scenes","Chunk_*.unity").OrderBy(x=>x,StringComparer.Ordinal)).ToArray();
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=scenes,target=target,subtarget=(int)(dedicated?StandaloneBuildSubtarget.Server:StandaloneBuildSubtarget.Player),locationPathName=location,options=BuildOptions.Development});
                File.WriteAllText(Path.Combine(output,target+".json"),new JObject{["result"]=report.summary.result.ToString(),["errors"]=report.summary.totalErrors,["warnings"]=report.summary.totalWarnings,["seconds"]=report.summary.totalTime.TotalSeconds,["scenes"]=scenes.Length}.ToString());
                if(report.summary.result==BuildResult.Succeeded)code=0;
            }
            catch(Exception error){File.WriteAllText(Path.Combine(output,target+"-error.txt"),error.ToString());}
            EditorApplication.Exit(code);
        }
    }
}
