using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace DevGame.S4.Editor
{
    public static class S4LagCompensationReadiness94
    {
        const string Proof="work/s5-completion/lag-compensation93/actual-play94-r4.json";
        static string Repo=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
        static string Hash(string path){using var h=SHA256.Create();using var f=File.OpenRead(path);return string.Concat(h.ComputeHash(f).Select(b=>b.ToString("x2")));}
        static void Need(bool condition,string code){if(!condition)throw new InvalidOperationException("S5_LAG94_"+code);}
        public static void ValidateForBuild()
        {
            Need(Hash(Path.Combine(Repo,Proof))=="f4faf3e6fd16aa164e94645233497a17dce9005e72056c009d76c3cdc8c78bd6","ACTUAL_PLAY_PIN");
            var p=JObject.Parse(File.ReadAllText(Path.Combine(Repo,Proof)));var cases=(JArray)p["checks"];
            Need((string)p["status"]=="ACTUAL_ISOLATED_EDITOR_PLAY_HISTORY_PHYSX_AND_IDENTITY_CONTROLS_PASS_NOT_NATIVE_LATENCY_PROOF"&&cases.Count==31&&cases.All(x=>(bool)x["passed"])&&(bool)p["actualServerOwnedSpawnedTarget"]&&(bool)p["loopbackEphemeralServer"]&&!(bool)p["persistentSeedOrGameDataAccessed"]&&!(bool)p["naturalTransportLatencyProven"],"ACTUAL_PLAY_SCOPE");
            Need(Hash("Assets/DevGame/S1/Server/S2CombatServer.cs")=="385a15ee1edb4c28ee9481749b9a5e63ac8c32bdf1ba3afc93d221a1950b6b91","VERIFIED_SERVER_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S5BallisticHistory.cs")=="d1d2966713ca715039c855c711fd413c7e2a751433c3b290654caa09a44ed0d2","VERIFIED_SERVER_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S1Dedicated.cs")=="207538540568de94842425316021395c577f1e40d1f95d8e3059ea47c69ab9f0","VERIFIED_SERVER_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S5PlayerBallisticsServer.cs")=="338ba98832cf0d5b4c1034482587ef7f63c5513867661123104c498f4a6f51a2","VERIFIED_SERVER_SOURCE");
        }
        public static string[] BuildEvidencePaths()=>new[]{"repo:"+Proof,"repo:work/s5-completion/lag-compensation93/actual-play94-Editor-r4.log","repo:work/s5-completion/lag-compensation93/archived-editor94-r4/S5LagCompensationCheck94.cs"};
    }
}
