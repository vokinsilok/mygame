using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using DevGame.V01.Gameplay.Server;

namespace DevGame.QA.CompositionIndependent
{
    [InitializeOnLoad]
    public static class IndependentStateRecorder
    {
        static bool? previousActive;static string output;static readonly HashSet<Guid> captured=new HashSet<Guid>();
        static IndependentStateRecorder(){EditorApplication.playModeStateChanged+=Changed;}
        static void Changed(PlayModeStateChange state)
        {
            if(state!=PlayModeStateChange.EnteredPlayMode)return;
            output=Environment.GetEnvironmentVariable("DEVGAME_QA_NATIVE_STATE");
            if(output==null||!output.StartsWith("/Users/vokinsilok/DevGame/work/v01/qa/gameplay-composition/r1/",StringComparison.Ordinal))return;
            captured.Clear();previousActive=null;EditorApplication.update-=Observe;EditorApplication.update+=Observe;
        }
        static void Observe()
        {
            if(!EditorApplication.isPlaying)return;
            var lifecycle=UnityEngine.Object.FindFirstObjectByType<ActorLifecycleCoordinator>();
            if(lifecycle!=null){bool active=(bool)typeof(ActorLifecycleCoordinator).GetField("runtimeActive",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(lifecycle);if(previousActive!=active){Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"qa-runtime-active.json"),new JObject{["active"]=active,["ms"]=(long)(Time.realtimeSinceStartupAsDouble*1000)}.ToString());previousActive=active;}}
            foreach(var host in UnityEngine.Object.FindObjectsByType<GameplayCheckpointHost>(FindObjectsSortMode.None))
            {
                var field=typeof(GameplayCheckpointHost).GetField("sessions",BindingFlags.Instance|BindingFlags.NonPublic);
                var sessions=(IDictionary)field.GetValue(host);
                foreach(DictionaryEntry pair in sessions)
                {
                    var type=pair.Value.GetType();var actor=type.GetField("Actor").GetValue(pair.Value);var actorType=actor.GetType();var state=actorType.GetProperty("State").GetValue(actor);var connection=(Guid)actorType.GetProperty("Connection").GetValue(actor);var avatar=(DevGame.Prototype.Core.PrototypeAvatar)actorType.GetProperty("Avatar").GetValue(actor);
                    var capture=type.GetField("Last").GetValue(pair.Value);
                    if(capture==null||state==null||captured.Contains(connection))continue;
                    bool spawned=avatar!=null&&avatar.IsSpawned;
                    var row=new JObject{["connection_id"]=connection.ToString("D"),["character_id"]=state.GetType().GetProperty("CharacterId").GetValue(state).ToString(),["pre_spawn"]=!spawned,["current"]=(bool)actorType.GetMethod("IsCurrent").Invoke(actor,null),["time_ms"]=(long)(Time.realtimeSinceStartupAsDouble*1000),["restored_vitals"]=JObject.FromObject(capture.GetType().GetMethod("Restore").Invoke(capture,null)),["position"]=JObject.FromObject(capture.GetType().GetProperty("Position").GetValue(capture))};
                    Directory.CreateDirectory(output);File.AppendAllText(Path.Combine(output,"qa-loaded-state.ndjson"),row.ToString(Newtonsoft.Json.Formatting.None)+"\n");captured.Add(connection);
                }
            }
        }
    }
}
