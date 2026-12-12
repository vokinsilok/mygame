#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using Newtonsoft.Json.Linq;
using DevGame.Checkpoints;
using DevGame.V01.Vitals;
using DevGame.V01.Admission;
using DevGame.V01.Admission.Dedicated;
using UnityEngine;
namespace DevGame.V01.Gameplay.Server
{
    public sealed class GameplayServerBoot:MonoBehaviour
    {
        GameplayNetworkGame game;ActorLifecycleCoordinator coordinator;bool stopping;public bool Complete{get;private set;}
        public void Begin(GameplayNetworkGame game,string configPath,string mapId,string mapRevision,string mapSha)
        {
            this.game=game;var c=JObject.Parse(File.ReadAllText(configPath));
            if((string)c["map_id"]!=mapId||(string)c["map_revision"]!=mapRevision||(string)c["map_sha256"]!=mapSha)throw new InvalidOperationException("GAMEPLAY_TRUSTED_MAP_MISMATCH");
            bool proof=(bool?)c["test_only_clock_proof"]==true;
            if(proof&&(string)c["environment"]!="test")throw new InvalidOperationException("GAMEPLAY_TEST_PROOF_SCOPE");
            game.Initialize(true,(string)c["output"],(ushort)c["port"]);
            var binding=new RuntimeBinding(Guid.Parse((string)c["runtime_id"]),(long)c["generation"],(string)c["release"],(string)c["profile"],(string)c["environment"],(string)c["server_id"]);
            var api=new CharacterRuntimeClient(new Uri((string)c["endpoint"]),new X509Certificate2((string)c["pfx"],(string)c["pfx_password"]),new X509Certificate2((string)c["ca"]),(string)c["pin"],binding);
            var host=gameObject.AddComponent<GameplayCheckpointHost>();host.Game=game;
            host.Configuration=new CheckpointConfiguration(binding.Environment,binding.ServerId,mapId,mapRevision,mapSha,new VitalsConfiguration("checkpoint-fixture",100,100,100,100,.01m,.02m,1,2,1,1));
            coordinator=gameObject.AddComponent<ActorLifecycleCoordinator>();coordinator.Begin(host,new AuthorityClockGuard(()=>new AuthorityClockReading(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000.0,Time.realtimeSinceStartupAsDouble,proof)),api,binding,File.ReadAllText((string)c["game_cert"]),File.ReadAllText((string)c["game_key"]));
        }
        async void Update()
        {
            if(stopping||game==null||!game.Finished)return;stopping=true;
            try{await coordinator.ShutdownAsync();game.ShutdownTransport();game.entry.BeginShutdown();double until=Time.realtimeSinceStartupAsDouble+15;while(!game.entry.World.IsShutdownComplete&&Time.realtimeSinceStartupAsDouble<until)await System.Threading.Tasks.Task.Delay(25);}
            catch(Exception e){game.Report("SHUTDOWN_FAILED",new JObject{["reason"]=e.Message});}
            finally{Complete=true;if(!Application.isEditor)Application.Quit(0);}
        }
    }
}
#endif
