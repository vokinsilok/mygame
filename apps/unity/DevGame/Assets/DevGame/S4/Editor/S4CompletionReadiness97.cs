using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace DevGame.S4.Editor
{
    public static class S4CompletionReadiness97
    {
        static string Repo=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
        static string Hash(string path){using var h=SHA256.Create();using var f=File.OpenRead(path);return string.Concat(h.ComputeHash(f).Select(b=>b.ToString("x2")));}
        static void Need(bool condition,string code){if(!condition)throw new InvalidOperationException("S5_READINESS97_"+code);}
        static JObject Proof(string path,string hash,int count,string status)
        {
            var disk=Path.Combine(Repo,path);Need(Hash(disk)==hash,"PROOF_HASH");var p=JObject.Parse(File.ReadAllText(disk));
            var cases=(JArray)p["checks"];Need((string)p["status"]==status&&cases.Count==count&&cases.All(x=>(bool)x["passed"]),"PROOF_CASES");return p;
        }
        public static void ValidateForBuild()
        {
            Need(Hash("Assets/DevGame/S1/Runtime/S1Player.cs")=="865ea410f0c4566051523150390fce5d63b6d588644bbb2965d9bc30fc0cdb5d","VERIFIED_S1_PLAYER_SOURCE");
            var lag=Proof("work/s5-completion/projectile-budget95/actual-lag95-r1.json","f4faf3e6fd16aa164e94645233497a17dce9005e72056c009d76c3cdc8c78bd6",31,"ACTUAL_ISOLATED_EDITOR_PLAY_HISTORY_PHYSX_AND_IDENTITY_CONTROLS_PASS_NOT_NATIVE_LATENCY_PROOF");
            Need((bool)lag["actualServerOwnedSpawnedTarget"]&&(bool)lag["loopbackEphemeralServer"]&&!(bool)lag["persistentSeedOrGameDataAccessed"]&&!(bool)lag["naturalTransportLatencyProven"],"LAG_SCOPE");
            var visual=Proof("work/s5-completion/detached-body97/actual-presentation97-r1.json","ac2d55498b93ce840ccf8f0934a20e94656c14c1910a494dec36aea3d7ca635e",23,"ACTUAL_ISOLATED_GRAPHICAL_PLAY_S1_PHYSICAL_BODY_WITHOUT_INPUT_READY_AND_ROLE_DEATH_GATES_PASS");
            Need((bool)visual["actualNGOHostAndAuthoredReplica"]&&!(bool)visual["realSecondClientOrNativeBuildProof"]&&!(bool)visual["savedGameOrDatabaseAccessed"]&&!(bool)visual["fullMovementAnimationCoverage"],"VISUAL_SCOPE");
            string pure=Path.Combine(Repo,"work/s5-completion/projectile-budget95/pure-reservation-checks.json");Need(Hash(pure)=="02abef67d4b32b6fe46abec29dee34390fc862f78ed33f5c66615cc4589640b6","PURE_PROOF");var budget=JObject.Parse(File.ReadAllText(pure));
            Need((string)budget["status"]=="PURE_RESERVATION_INTERLEAVING_CHECKS_PASS_NOT_CLIENT_LOAD"&&(int)budget["exitCode"]==0&&(int)budget["checks"]==13&&(int)budget["capacity"]==11000&&(int)budget["pending"]==0,"PURE_SCOPE");
            Need(Hash("Assets/DevGame/S1/Server/S2CombatServer.cs")=="385a15ee1edb4c28ee9481749b9a5e63ac8c32bdf1ba3afc93d221a1950b6b91","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S5BallisticHistory.cs")=="d1d2966713ca715039c855c711fd413c7e2a751433c3b290654caa09a44ed0d2","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S5PlayerBallisticsServer.cs")=="338ba98832cf0d5b4c1034482587ef7f63c5513867661123104c498f4a6f51a2","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S1Dedicated.cs")=="8389e1abda94752e58440c2a2dea64b3eca45bef3191e4cf14b306933fd0b9fe","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S5ProjectileBudget.cs")=="dbc10c88f6a3a93d063a13a8fc330479f4d4c3f46fa8f62819da9c730d37b622","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S3/Verification/S3GameplayProbe.cs")=="d1f90f400c95b26f67ef0fe70c6ef9afd3d53b0d9cd48dbf1323b583e3f8afd2","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/V01/Runtime/Presentation/RemoteCharacterPresentation.cs")=="c00e08a95af7d9c3e0fa009408c5e0e43f2379a2ec7ef65134a162941da8a167","VERIFIED_SOURCE");
        }
        public static string[] BuildEvidencePaths()=>new[]{"repo:work/s5-completion/projectile-budget95/actual-lag95-r1.json","repo:work/s5-completion/projectile-budget95/actual-lag95-Editor-r1.log","repo:work/s5-completion/detached-body97/actual-presentation97-r1.json","repo:work/s5-completion/detached-body97/actual-presentation97-Editor-r1.log","repo:work/s5-completion/projectile-budget95/pure-reservation-checks.json","repo:work/s5-completion/projectile-budget95/check/Program.cs","repo:work/s5-completion/projectile-budget95/check/ProjectileBudgetCheck.csproj","repo:work/s5-completion/projectile-budget95/archived-editor95-r1/S5LagCompensationCheck95.cs","repo:work/s5-completion/detached-body97/archived-editor97-r1/S5PresentationCheck97.cs","repo:work/s5-completion/active-integration97/EDITOR-CHECKS.json"};
    }
}
