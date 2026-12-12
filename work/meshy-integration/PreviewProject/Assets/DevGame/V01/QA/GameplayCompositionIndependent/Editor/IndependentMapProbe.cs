using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using DevGame.V01.Gameplay;
using DevGame.Zone.V01;

namespace DevGame.QA.CompositionIndependent
{
    [InitializeOnLoad]
    public static class IndependentMapQa
    {
        const string Key="DevGame.QA.CompositionIndependent.Map";
        static IndependentMapQa(){EditorApplication.playModeStateChanged+=Changed;}
        public static void Run()
        {
            string output=Environment.GetEnvironmentVariable("DEVGAME_QA_MAP_OUT");
            if(output==null||!output.StartsWith("/Users/vokinsilok/DevGame/work/v01/qa/gameplay-composition/r1/",StringComparison.Ordinal))throw new InvalidOperationException("QA_OUTPUT_REQUIRED");
            SessionState.SetString(Key,output);
            EditorSceneManager.OpenScene("Assets/Extensions/Zone/V01/GameplayComposition.unity");
            EditorApplication.EnterPlaymode();
        }
        static void Changed(PlayModeStateChange state)
        {
            if(state!=PlayModeStateChange.EnteredPlayMode)return;
            string output=SessionState.GetString(Key,"");if(output=="")return;SessionState.EraseString(Key);
            new IndependentMapProbe { Output=output }.Run();
        }
    }
    public sealed class IndependentMapProbe
    {
        public string Output;
        async Task Wait(Func<bool> ready,int seconds)
        {
            double until=Time.realtimeSinceStartupAsDouble+seconds;
            while(!ready()){if(Time.realtimeSinceStartupAsDouble>=until)throw new InvalidOperationException("QA_MAP_DEADLINE");await Task.Delay(25);}
        }
        public async void Run()
        {
            var report=new JObject();var cases=new JArray();report["cases"]=cases;bool passed=false;
            GameplayEntry entry=null;Guid first=Guid.NewGuid(),second=Guid.NewGuid(),third=Guid.NewGuid();
            try
            {
                Directory.CreateDirectory(Output);entry=UnityEngine.Object.FindFirstObjectByType<GameplayEntry>();
                var world=(ZoneGameplayWorld)entry.worldProvider;
                Vector3 origin=world.SpawnPosition;var anchor=entry.Targets.Reserve(first,origin);
                foreach(float offset in new[]{0f,520f})
                {
                    anchor.position=origin+new Vector3(offset,0,0);
                    await Wait(()=>world.IsCollisionReady(anchor.position,.5f),15);Physics.SyncTransforms();
                    bool hit=Physics.Raycast(anchor.position+Vector3.up*500,Vector3.down,out var ground,1000,~0,QueryTriggerInteraction.Ignore);
                    var terrains=UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Where(c=>c.name.StartsWith("Рельеф ",StringComparison.Ordinal)&&c.enabled).ToArray();
                    int others=UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Count(c=>c.enabled&&!c.isTrigger&&!c.name.StartsWith("Рельеф ",StringComparison.Ordinal));
                    bool terrainRejected=false;
                    try{foreach(var c in terrains)c.enabled=false;Physics.SyncTransforms();terrainRejected=!world.IsCollisionReady(anchor.position,.5f);}
                    finally{foreach(var c in terrains)c.enabled=true;Physics.SyncTransforms();}
                    var original=world.bridge.catalogAsset;var mismatched=new TextAsset("{}");bool bindingRejected=false;
                    try{world.bridge.catalogAsset=mismatched;bindingRejected=!world.IsCollisionReady(anchor.position,.5f);}
                    finally{world.bridge.catalogAsset=original;UnityEngine.Object.Destroy(mismatched);}
                    bool recovered=world.IsCollisionReady(anchor.position,.5f);
                    var row=new JObject{["offset"]=offset,["x"]=anchor.position.x,["z"]=anchor.position.z,["ray_hit"]=hit,["ray_scene"]=hit?ground.collider.gameObject.scene.name:"",["terrain_enabled_count"]=terrains.Length,["other_enabled_colliders"]=others,["disabled_terrain_rejected"]=terrainRejected,["catalog_mismatch_rejected"]=bindingRejected,["restored_ready"]=recovered,["loaded"]=world.LoadedCount,["failed"]=world.FailedCount};cases.Add(row);
                    if(!hit||terrains.Length==0||others==0||!terrainRejected||!bindingRejected||!recovered)throw new InvalidOperationException("QA_MAP_ORACLE_FAILED");
                }
                entry.Targets.Reserve(second,anchor.position);bool rejected=false;
                try{entry.Targets.Reserve(third,anchor.position);}catch(InvalidOperationException){rejected=true;}
                report["third_target_rejected"]=rejected;if(!rejected)throw new InvalidOperationException("QA_TARGET_BOUND_FAILED");
                entry.Targets.Release(first);entry.Targets.Release(second);entry.Targets.Release(third);entry.BeginShutdown();
                await Wait(()=>world.IsShutdownComplete,15);report["world_shutdown"]=true;passed=true;
            }
            catch(Exception error){report["error"]=error.GetType().Name+":"+error.Message;}
            finally
            {
                if(entry!=null){entry.Targets.Release(first);entry.Targets.Release(second);entry.Targets.Release(third);entry.BeginShutdown();}
                report["passed"]=passed;File.WriteAllText(Path.Combine(Output,"independent-map-result.json"),report.ToString());EditorApplication.Exit(passed?0:1);
            }
        }
    }
}
