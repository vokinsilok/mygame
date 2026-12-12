using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace DevGame.S4.Editor
{
    public static class S4CompletionReadiness101
    {
        static string Repo=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
        static string Hash(string path){using var h=SHA256.Create();using var f=File.OpenRead(path);return string.Concat(h.ComputeHash(f).Select(b=>b.ToString("x2")));}
        static void Need(bool condition,string code){if(!condition)throw new InvalidOperationException("S5_READINESS101_"+code);}
        static JObject Proof(string path,string hash,int count,string status)
        {
            var disk=Path.Combine(Repo,path);Need(Hash(disk)==hash,"PROOF_HASH");var p=JObject.Parse(File.ReadAllText(disk));
            var cases=(JArray)p["checks"];Need((string)p["status"]==status&&cases.Count==count&&cases.All(x=>(bool)x["passed"]),"PROOF_CASES");return p;
        }
        public static void ValidateForBuild()
        {
            var p9follow101=Proof("work/s5-completion/p9-101/actual-p9-101-r1.json","da56ebfcd4030790547e7541b21a27008b672d98dabc931c7f1abd8e0d43f962",75,"ACTUAL_ISOLATED_P9_ROLE_MUZZLE_POSE_RENDER_ONLY_AND_PRIOR_WEAPONS_PASS");
            Need(!(bool)p9follow101["savedGameOrDatabaseAccessed"]&&!(bool)p9follow101["nativeTwoClientProof"]&&!(bool)p9follow101["fullS5Acceptance"],"P9_101_SCOPED_GRAPHICAL");
            var slots101=Proof("work/s5-completion/artifact-slots101/RESULT.json","f577ee0233d149318f95987c6e1ed5140fe3e3570254e6df2d38ae9531984e06",17,"DECLARED_ARTIFACT_SLOTS_ACTIVE_DOMAIN_PASS_NOT_NATIVE");
            Need(!(bool)slots101["DBWritten"]&&!(bool)slots101["nativeGameChecked"]&&DevGame.S1.S1Game.NetworkProtocol==210,"ARTIFACT_101_SCOPE_AND_COMPATIBILITY");
            Need(Hash(Path.Combine(Repo,"work/s5-completion/p9-101/IMAGE-REVIEW.json"))=="0ded3d85ac2b03f71ce913303703ed2c18a6421ee63fd9bd6a634d602f941c69","P9_101_SIX_CHANGED_IMAGES_REVIEWED");
            Need(Hash("Assets/DevGame/S1/Runtime/S5P9OwnerPose.cs") == "7fcd672c09010223dabc51036649255ff185c0e61463d74dc5326fc56358fc67", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S5P9RemotePose.cs") == "bbf2e06876bbf80d0abbbc4a0cc345e1364d477f4cc9ee0e61dfe417746442fa", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S1Inventory.cs") == "a85492ca6a0c518486dfe8bc147f54595156ed473e07ec779c792adf603a52ab", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S1InventoryValidation.cs") == "90125eedf972e7d85ace08373a8cf623d37bdef10f41c51c472f438aa1d027de", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S1InventoryWeapons.cs") == "5c37a46dc7e193924f41b99322c56fd451acedb291460a13d06b39e6c928748d", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S2CombatRules.cs") == "5232b0b4d9143920d6d88c0099e9602ff29992756374a65d82a517f06b049500", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S3Economy.cs") == "55a6b7aaad11fa61e883dd557c6f7bf801a45d53908db61288f593d835e4b12f", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S1Game.cs") == "6e08c8db536ba4a7909fd1b15a1384698d675716a7b73264fc4781aa65571477", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/Resources/DevGameWeapons/P9/P9Visual.prefab") == "1337d658510fe1fb53ef3370db82948eb4cd9c6109978a7cb94d9b2fb34d3568", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/Resources/DevGameWeapons/P9/P9View.prefab") == "db78149396f428d6e8aa27f0577281fc13c72ce06ce8e0e454f99c35542803db", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Content/P9/P9.fbx") == "02cd7c82692b5b652a06892bc8db4074cd14ce48990665955daf4a8fdb48dfc6", "P9_VERIFIED_SOURCE_OR_ASSET");
            var p9=Proof("work/s5-completion/p9-100/actual-p9-100-r10.json","68c8ce997cc58ac77c574f88d716fe9b421795fc9777203d006aee2788a180a1",73,"ACTUAL_ISOLATED_P9_ROLE_MUZZLE_POSE_RENDER_ONLY_AND_PRIOR_WEAPONS_PASS");
            Need(!(bool)p9["savedGameOrDatabaseAccessed"]&&!(bool)p9["nativeTwoClientProof"]&&!(bool)p9["fullS5Acceptance"],"P9_SCOPE");
            Need(Hash(Path.Combine(Repo,"work/s5-completion/p9-100/IMAGE-REVIEW.json"))=="3314adb637d408585c1f8a29644881fc83e86ffaa907b407042956706a185a06","P9_IMAGE_REVIEW");
            var p9pure=JObject.Parse(File.ReadAllText(Path.Combine(Repo,"work/s5-completion/p9-100/ACTIVE-PURE-CHECKS.json")));Need(Hash(Path.Combine(Repo,"work/s5-completion/p9-100/ACTIVE-PURE-CHECKS.json"))=="c1d3d92c740a223d866ee7d79b5e36773f13c2608b7f10449285001a112d33b6"&&((JArray)p9pure["checks"]).Count==31&&((JArray)p9pure["checks"]).All(x=>(bool)x["passed"])&&!(bool)p9pure["databaseAccessed"],"P9_ACTIVE_PURE_PROOF");
            Need(Hash("Assets/DevGame/S1/Runtime/S1Player.cs")=="b32579f85ead0dab87d3ab108362387e8c17b26341a29279c587ab06f097584a","VERIFIED_S1_PLAYER_SOURCE");
            var lag=Proof("work/s5-completion/projectile-budget95/actual-lag95-r1.json","f4faf3e6fd16aa164e94645233497a17dce9005e72056c009d76c3cdc8c78bd6",31,"ACTUAL_ISOLATED_EDITOR_PLAY_HISTORY_PHYSX_AND_IDENTITY_CONTROLS_PASS_NOT_NATIVE_LATENCY_PROOF");
            Need((bool)lag["actualServerOwnedSpawnedTarget"]&&(bool)lag["loopbackEphemeralServer"]&&!(bool)lag["persistentSeedOrGameDataAccessed"]&&!(bool)lag["naturalTransportLatencyProven"],"LAG_SCOPE");
            var visual=Proof("work/s5-completion/detached-body97/actual-presentation97-r1.json","ac2d55498b93ce840ccf8f0934a20e94656c14c1910a494dec36aea3d7ca635e",23,"ACTUAL_ISOLATED_GRAPHICAL_PLAY_S1_PHYSICAL_BODY_WITHOUT_INPUT_READY_AND_ROLE_DEATH_GATES_PASS");
            Need((bool)visual["actualNGOHostAndAuthoredReplica"]&&!(bool)visual["realSecondClientOrNativeBuildProof"]&&!(bool)visual["savedGameOrDatabaseAccessed"]&&!(bool)visual["fullMovementAnimationCoverage"],"VISUAL_SCOPE");
            var remote=Proof("work/s5-completion/remote-held98/actual-remote98-r9.json","5530edbba4070a1f2c2de8ff30b1cd071fa1d68e5a41be552cffff3b75c51d81",31,"ACTUAL_ISOLATED_REMOTE_WEAPON_ROLE_GRIP_AND_RENDER_ONLY_CHECKS_PASS");
            Need(!(bool)remote["savedGameOrDatabaseAccessed"]&&!(bool)remote["nativeTwoClientProof"]&&!(bool)remote["fullS5Acceptance"],"REMOTE_SCOPE");
            Need(Hash(Path.Combine(Repo,"work/s5-completion/remote-held98/IMAGE-REVIEW.json"))=="ebc389f0a0cf007be3e6ead36a38c8357cee6feba19880f406d72916cd8f9519","REMOTE_IMAGE_REVIEW");
            Need(Hash("Assets/DevGame/S1/Runtime/S5MeleePoseDriver.cs")=="b542db211b06dde5c007a2fe4a4dd83aedd527f643e57ba057147a0cdc5279a2","REMOTE_VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Runtime/S4WorldPropReplica.cs")=="de66cc9425f3ed4a00505da7888c7fd8d30e044fe163f4a3c32b709267fdbf0b","REMOTE_VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Runtime/S5PublicEquipmentRules.cs")=="cae8e2303aba70827ae1fb834a6a352cf1f7a6d9d2eedf5c77a9297143de7ab6","REMOTE_VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Runtime/S5WeaponRenderClone.cs")=="089ae755168eef19d225f3f92bd06819bbebd15796484d9b45413f534658c837","REMOTE_VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Runtime/S5RemoteHeldWeapon.cs")=="fb4b5de470b9bc3e9ab72b867f9642fca8cd62d55135e5f85e860d7bd665e17a","REMOTE_VERIFIED_SOURCE");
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
            Need(Hash("Assets/DevGame/S1/Server/S1Dedicated.cs")=="6857bccaa7472d170351a61d970f627fbf2de0cc856feabb1222cd347cb0d136","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S5ProjectileBudget.cs")=="dbc10c88f6a3a93d063a13a8fc330479f4d4c3f46fa8f62819da9c730d37b622","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S3/Verification/S3GameplayProbe.cs")=="56295c9ab1b059d3c0e6dd6140dc496e5b87468b2ce15a6d222fe1a08143a908","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/V01/Runtime/Presentation/RemoteCharacterPresentation.cs")=="c00e08a95af7d9c3e0fa009408c5e0e43f2379a2ec7ef65134a162941da8a167","VERIFIED_SOURCE");
        }
        public static string[] BuildEvidencePaths()=>new[]{"repo:work/s5-completion/p9-101/actual-p9-101-r1.json","repo:work/s5-completion/p9-101/actual-p9-101-Editor-r1.log","repo:work/s5-completion/p9-101/IMAGE-REVIEW.json","repo:work/s5-completion/p9-101/APPLIED.json","repo:work/s5-completion/p9-101/archived-editor101-r1/S5P9Check101.cs","repo:work/s5-completion/artifact-slots101/RESULT.json","repo:work/s5-completion/artifact-slots101/Program.cs","repo:work/s5-completion/artifact-slots101/Check.csproj","repo:work/s5-completion/artifact-slots101/before-r2.log","repo:work/s5-completion/artifact-slots101/READER10-QUALIFICATION.json","repo:work/s5-completion/artifact-slots101/PROTOCOL-BINARIES.json","repo:work/s5-completion/active-integration101/PROTOCOL210.json","repo:work/s5-completion/p9-100/actual-p9-100-r10.json","repo:work/s5-completion/p9-100/actual-p9-100-Editor-r10.log","repo:work/s5-completion/p9-100/IMAGE-REVIEW.json","repo:work/s5-completion/p9-100/IMPORT.json","repo:work/s5-completion/p9-100/AXIS-NORMALIZE.json","repo:work/s5-completion/p9-100/ACTIVE-BODY-FIX.json","repo:work/s5-completion/p9-100/ACTIVE-PURE-CHECKS.json","repo:work/s5-completion/p9-100/READER9-QUALIFICATION.json","repo:work/s5-completion/p9-100/PROTOCOL-BINARIES.json","repo:work/s5-completion/p9-100/archived-editor100-r10/S5P9Check100.cs","repo:work/s5-completion/p9-100/archived-editor100-r10/DevGame.QA.Readiness100.Editor.asmdef","repo:work/s5-completion/p9-100/derive-render-assets.py","repo:work/s5-completion/p9-100/DERIVED-ASSET.json","repo:work/s5-completion/projectile-budget95/actual-lag95-r1.json","repo:work/s5-completion/projectile-budget95/actual-lag95-Editor-r1.log","repo:work/s5-completion/detached-body97/actual-presentation97-r1.json","repo:work/s5-completion/detached-body97/actual-presentation97-Editor-r1.log","repo:work/s5-completion/projectile-budget95/pure-reservation-checks.json","repo:work/s5-completion/projectile-budget95/check/Program.cs","repo:work/s5-completion/projectile-budget95/check/ProjectileBudgetCheck.csproj","repo:work/s5-completion/projectile-budget95/archived-editor95-r1/S5LagCompensationCheck95.cs","repo:work/s5-completion/detached-body97/archived-editor97-r1/S5PresentationCheck97.cs","repo:work/s5-completion/active-integration97/EDITOR-CHECKS.json","repo:work/s5-completion/remote-held98/actual-remote98-r9.json","repo:work/s5-completion/remote-held98/actual-remote98-Editor-r9.log","repo:work/s5-completion/remote-held98/IMAGE-REVIEW.json","repo:work/s5-completion/remote-held98/archived-editor98-r9/S5RemoteWeaponCheck98.cs","repo:work/s5-completion/remote-held98/EXPLICIT-UNITY-API-UPDATE.json","repo:work/s5-completion/active-integration98/EDITOR-CHECKS.json","repo:work/s5-completion/knife99/actual-knife99-r5.json","repo:work/s5-completion/knife99/actual-knife99-Editor-r5.log","repo:work/s5-completion/knife99/IMAGE-REVIEW.json","repo:work/s5-completion/knife99/EXPORT.json","repo:work/s5-completion/knife99/IMPORT.json","repo:work/s5-completion/knife99/archived-editor99-r5/S5KnifeCheck99.cs","repo:work/s5-completion/knife99/archived-editor99-r5/DevGame.QA.Readiness99.Editor.asmdef"};
    }
}
