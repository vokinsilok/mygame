using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        double nextCorpseProjection;
        void ProjectCorpses()
        {
            double now=Time.realtimeSinceStartupAsDouble;if(now<nextCorpseProjection)return;nextCorpseProjection=now+2;
            if(S4WorldEnabled)
            {
                // S2Corpse payload не содержит durable room scope. До CorpseSpace никакого XYZ-only shell leak.
                foreach(var pair in sessions)
                    if(pair.Value.Player!=null&&!pair.Value.Closing&&!pair.Value.Detached&&game.Network.ConnectedClients.ContainsKey(pair.Key))
                        using(var writer=new FastBufferWriter(16,Allocator.Temp)){writer.WriteValueSafe("[]");game.Network.CustomMessagingManager.SendNamedMessage("s2-corpses",pair.Key,writer,NetworkDelivery.ReliableSequenced);}
                return;
            }
            var utc=DateTimeOffset.UtcNow;
            var visible=corpses.Values.Where(x=>!x.Tombstone&&x.ExpiresAt>utc).Select(x=>S2Corpse.Decode(x.Payload)).ToArray();
            foreach(var pair in sessions){
                var s=pair.Value;if(s.Player==null||s.Detached||s.Closing||!game.Network.ConnectedClients.ContainsKey(pair.Key))continue;
                Vector3 position=s.Player.transform.position;
                var rows=new JArray(visible.Where(c=>(new Vector3(c.X,c.Y,c.Z)-position).sqrMagnitude<140*140).OrderBy(c=>(new Vector3(c.X,c.Y,c.Z)-position).sqrMagnitude).Take(64).Select(c=>new JObject{["id"]=c.Id.ToString("N"),["x"]=c.X,["y"]=c.Y,["z"]=c.Z,["yaw"]=0,["appearance"]=c.Appearance,["skin"]=c.SkinTone,["hair"]=c.Hair}));
                string json=rows.ToString(Newtonsoft.Json.Formatting.None);if(json.Length>24000)continue;
                using(var writer=new FastBufferWriter(49152,Allocator.Temp)){writer.WriteValueSafe(json);game.Network.CustomMessagingManager.SendNamedMessage("s2-corpses",pair.Key,writer,NetworkDelivery.ReliableFragmentedSequenced);}
            }
        }
    }
}
