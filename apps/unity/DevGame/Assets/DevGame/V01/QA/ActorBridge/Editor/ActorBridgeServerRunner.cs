using System;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using Newtonsoft.Json.Linq;
using DevGame.V01.Admission.Dedicated;
using DevGame.V01.Admission;
using DevGame.V01.QA.ActorBridge.Server.Red;
using DevGame.V01.QA.ActorBridge.Server;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace DevGame.V01.QA.ActorBridge.Editor
{
    [InitializeOnLoad]
    public static class ActorBridgeServerRunner
    {
        const string Key="DevGame.ActorBridge.Config";
        static ActorBridgeGame game;static Func<System.Threading.Tasks.Task> shutdown;static bool stopping;
        static ActorBridgeServerRunner() { EditorApplication.playModeStateChanged+=Changed; }
        public static void Run()
        {
            SessionState.SetString(Key,Environment.GetEnvironmentVariable("DEVGAME_ACTOR_SERVER_CONFIG"));
            EditorSceneManager.OpenScene("Assets/DevGame/V01/QA/ActorBridge/ActorBridgeTest.unity");EditorApplication.EnterPlaymode();
        }
        static void Changed(PlayModeStateChange state)
        {
            string path=SessionState.GetString(Key,"");if(state!=PlayModeStateChange.EnteredPlayMode||path=="")return;SessionState.EraseString(Key);
            try
            {
                var config=JObject.Parse(File.ReadAllText(path));game=UnityEngine.Object.FindFirstObjectByType<ActorBridgeGame>();
                game.Initialize(true,(string)config["output"],null,null,(ushort)config["port"]);
                var binding=new RuntimeBinding(Guid.Parse((string)config["runtime_id"]),(long)config["generation"],(string)config["release"],(string)config["profile"],(string)config["environment"],(string)config["server_id"]);
                var api=new CharacterRuntimeClient(new Uri((string)config["endpoint"]),new X509Certificate2((string)config["pfx"],(string)config["pfx_password"]),new X509Certificate2((string)config["ca"]),(string)config["pin"],binding);
                if((bool?)config["r1_red"]==true)
                {
                    var server=game.gameObject.AddComponent<ActorBridgeServerR1>();server.Game=game;shutdown=server.ShutdownAsync;server.Begin(api,binding,File.ReadAllText((string)config["game_cert"]),File.ReadAllText((string)config["game_key"]));
                }
                else
                {
                    var server=game.gameObject.AddComponent<ActorBridgeServer>();server.Game=game;
                    bool proof=(bool?)config["test_only_clock_proof"]==true;
                    server.TestSpawnDelayMilliseconds=(int?)config["test_spawn_delay_ms"]??0;
                    server.Clock=new AuthorityClockGuard(()=>new AuthorityClockReading(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000.0,Time.realtimeSinceStartupAsDouble,proof));
                    shutdown=server.ShutdownAsync;server.Begin(api,binding,File.ReadAllText((string)config["game_cert"]),File.ReadAllText((string)config["game_key"]));
                }
                EditorApplication.update+=Monitor;
            }
            catch(Exception e) { File.WriteAllText(path+".error",e.GetType().Name+":"+e.Message);EditorApplication.Exit(1); }
        }
        static async void Monitor()
        {
            if(game==null||!game.Finished||stopping)return;stopping=true;EditorApplication.update-=Monitor;
            try { await shutdown(); }finally { EditorApplication.Exit(0); }
        }
    }
}
