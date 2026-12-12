using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace DevGame.S4.Editor
{
    public static class S4CompletionReadiness99
    {
        static string Repo=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
        static string Hash(string path){using var h=SHA256.Create();using var f=File.OpenRead(path);return string.Concat(h.ComputeHash(f).Select(b=>b.ToString("x2")));}
        static void Need(bool condition,string code){if(!condition)throw new InvalidOperationException("S5_READINESS98_"+code);}
        static JObject Proof(string path,string hash,int count,string status)
        {
            var disk=Path.Combine(Repo,path);Need(Hash(disk)==hash,"PROOF_HASH");var p=JObject.Parse(File.ReadAllText(disk));
            var cases=(JArray)p["checks"];Need((string)p["status"]==status&&cases.Count==count&&cases.All(x=>(bool)x["passed"]),"PROOF_CASES");return p;
        }
        public static void ValidateForBuild()
        {
            Need(Hash("Assets/DevGame/S1/Runtime/S1Player.cs")=="90c30ec6ce556dec9413d90d53e9e97dcbced6f4fec59c313ae8f5fc8568a4a1","VERIFIED_S1_PLAYER_SOURCE");
            var lag=Proof("work/s5-completion/projectile-budget95/actual-lag95-r1.json","f4faf3e6fd16aa164e94645233497a17dce9005e72056c009d76c3cdc8c78bd6",31,"ACTUAL_ISOLATED_EDITOR_PLAY_HISTORY_PHYSX_AND_IDENTITY_CONTROLS_PASS_NOT_NATIVE_LATENCY_PROOF");
            Need((bool)lag["actualServerOwnedSpawnedTarget"]&&(bool)lag["loopbackEphemeralServer"]&&!(bool)lag["persistentSeedOrGameDataAccessed"]&&!(bool)lag["naturalTransportLatencyProven"],"LAG_SCOPE");
            var visual=Proof("work/s5-completion/detached-body97/actual-presentation97-r1.json","ac2d55498b93ce840ccf8f0934a20e94656c14c1910a494dec36aea3d7ca635e",23,"ACTUAL_ISOLATED_GRAPHICAL_PLAY_S1_PHYSICAL_BODY_WITHOUT_INPUT_READY_AND_ROLE_DEATH_GATES_PASS");
            Need((bool)visual["actualNGOHostAndAuthoredReplica"]&&!(bool)visual["realSecondClientOrNativeBuildProof"]&&!(bool)visual["savedGameOrDatabaseAccessed"]&&!(bool)visual["fullMovementAnimationCoverage"],"VISUAL_SCOPE");
            var remote=Proof("work/s5-completion/remote-held98/actual-remote98-r9.json","5530edbba4070a1f2c2de8ff30b1cd071fa1d68e5a41be552cffff3b75c51d81",31,"ACTUAL_ISOLATED_REMOTE_WEAPON_ROLE_GRIP_AND_RENDER_ONLY_CHECKS_PASS");
            Need(!(bool)remote["savedGameOrDatabaseAccessed"]&&!(bool)remote["nativeTwoClientProof"]&&!(bool)remote["fullS5Acceptance"],"REMOTE_SCOPE");
            Need(Hash(Path.Combine(Repo,"work/s5-completion/remote-held98/IMAGE-REVIEW.json"))=="ebc389f0a0cf007be3e6ead36a38c8357cee6feba19880f406d72916cd8f9519","REMOTE_IMAGE_REVIEW");
            Need(Hash("Assets/DevGame/S1/Runtime/S5MeleePoseDriver.cs")=="88cb660e91e5d7a231e46846a83c2a29acb03c3ac1f45c0c4d2f985ecfc3129d","REMOTE_VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Runtime/S4WorldPropReplica.cs")=="de66cc9425f3ed4a00505da7888c7fd8d30e044fe163f4a3c32b709267fdbf0b","REMOTE_VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Runtime/S5PublicEquipmentRules.cs")=="8c5a66591e596dcb7698d25480bba550586f784d8b840ab384c3755abcd37b0d","REMOTE_VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Runtime/S5WeaponRenderClone.cs")=="089ae755168eef19d225f3f92bd06819bbebd15796484d9b45413f534658c837","REMOTE_VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Runtime/S5RemoteHeldWeapon.cs")=="83600eac39cc7bca8678a5c6d852396f34e382303319a80cad361e60079cbad8","REMOTE_VERIFIED_SOURCE");
            var knife=Proof("work/s5-completion/knife99/actual-knife99-r5.json","8fffefd746222e73a7e7f18741b6c8f7da741e15137ffea3d455989ff7129f74",51,"ACTUAL_ISOLATED_KNIFE_ROLE_POSE_RENDER_ONLY_AND_PRIOR_WEAPONS_PASS");
            Need(!(bool)knife["savedGameOrDatabaseAccessed"]&&!(bool)knife["nativeTwoClientProof"]&&!(bool)knife["fullS5Acceptance"],"KNIFE_SCOPE");
            Need(Hash(Path.Combine(Repo,"work/s5-completion/knife99/IMAGE-REVIEW.json"))=="d404c850513a2c4d317257dbe1b4f54dcb8a88a3fd4d97f4cfe9ee5bfcd22ac5","KNIFE_REVIEW");
            Need(Hash("Assets/DevGame/S1/Runtime/S5MeleeMotion.cs") == "19c97415f2542897200b463cdafb7869dddc7ae2126f98cb2b8838ab9e07eca7", "KNIFE_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S5KnifePresentation.cs") == "d9c7d1ead001aeb14b829ecb1f6803c978d30a5556a34166d709ab9f4c9032dc", "KNIFE_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Server/S5MeleeServer87.cs") == "96d88166f2056a6a94b91c77fb03cf1f5e820b9a470124b70ae9cb8fb5e75b02", "KNIFE_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/Resources/DevGameWeapons/Knife99/KnifeVisual.prefab") == "2ecad1f448c783e9c31161fd08c1971dad3f4edf941fadc50c25bac9cfb4f108", "KNIFE_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Content/Knife99/Knife.fbx") == "c461ac9dc147bdda3adcbbf9686b7dae7e6670d7b363894ab20a1d5767435695", "KNIFE_VERIFIED_SOURCE_OR_ASSET");
            string pure=Path.Combine(Repo,"work/s5-completion/projectile-budget95/pure-reservation-checks.json");Need(Hash(pure)=="02abef67d4b32b6fe46abec29dee34390fc862f78ed33f5c66615cc4589640b6","PURE_PROOF");var budget=JObject.Parse(File.ReadAllText(pure));
            Need((string)budget["status"]=="PURE_RESERVATION_INTERLEAVING_CHECKS_PASS_NOT_CLIENT_LOAD"&&(int)budget["exitCode"]==0&&(int)budget["checks"]==13&&(int)budget["capacity"]==11000&&(int)budget["pending"]==0,"PURE_SCOPE");
            Need(Hash("Assets/DevGame/S1/Server/S2CombatServer.cs")=="385a15ee1edb4c28ee9481749b9a5e63ac8c32bdf1ba3afc93d221a1950b6b91","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S5BallisticHistory.cs")=="d1d2966713ca715039c855c711fd413c7e2a751433c3b290654caa09a44ed0d2","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S5PlayerBallisticsServer.cs")=="338ba98832cf0d5b4c1034482587ef7f63c5513867661123104c498f4a6f51a2","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S1Dedicated.cs")=="8389e1abda94752e58440c2a2dea64b3eca45bef3191e4cf14b306933fd0b9fe","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S5ProjectileBudget.cs")=="dbc10c88f6a3a93d063a13a8fc330479f4d4c3f46fa8f62819da9c730d37b622","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S3/Verification/S3GameplayProbe.cs")=="ea09c529a484a80c4330aa83907a473eb67f6b9aecb7bb1f22185222d38c5236","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/V01/Runtime/Presentation/RemoteCharacterPresentation.cs")=="c00e08a95af7d9c3e0fa009408c5e0e43f2379a2ec7ef65134a162941da8a167","VERIFIED_SOURCE");
        }
        public static string[] BuildEvidencePaths()=>new[]{"repo:work/s5-completion/projectile-budget95/actual-lag95-r1.json","repo:work/s5-completion/projectile-budget95/actual-lag95-Editor-r1.log","repo:work/s5-completion/detached-body97/actual-presentation97-r1.json","repo:work/s5-completion/detached-body97/actual-presentation97-Editor-r1.log","repo:work/s5-completion/projectile-budget95/pure-reservation-checks.json","repo:work/s5-completion/projectile-budget95/check/Program.cs","repo:work/s5-completion/projectile-budget95/check/ProjectileBudgetCheck.csproj","repo:work/s5-completion/projectile-budget95/archived-editor95-r1/S5LagCompensationCheck95.cs","repo:work/s5-completion/detached-body97/archived-editor97-r1/S5PresentationCheck97.cs","repo:work/s5-completion/active-integration97/EDITOR-CHECKS.json","repo:work/s5-completion/remote-held98/actual-remote98-r9.json","repo:work/s5-completion/remote-held98/actual-remote98-Editor-r9.log","repo:work/s5-completion/remote-held98/IMAGE-REVIEW.json","repo:work/s5-completion/remote-held98/archived-editor98-r9/S5RemoteWeaponCheck98.cs","repo:work/s5-completion/remote-held98/EXPLICIT-UNITY-API-UPDATE.json","repo:work/s5-completion/active-integration98/EDITOR-CHECKS.json","repo:work/s5-completion/knife99/actual-knife99-r5.json","repo:work/s5-completion/knife99/actual-knife99-Editor-r5.log","repo:work/s5-completion/knife99/IMAGE-REVIEW.json","repo:work/s5-completion/knife99/EXPORT.json","repo:work/s5-completion/knife99/IMPORT.json","repo:work/s5-completion/knife99/archived-editor99-r5/S5KnifeCheck99.cs","repo:work/s5-completion/knife99/archived-editor99-r5/DevGame.QA.Readiness99.Editor.asmdef"};
    }
}
