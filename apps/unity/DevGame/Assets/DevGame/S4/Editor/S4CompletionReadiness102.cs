using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace DevGame.S4.Editor
{
    public static class S4CompletionReadiness102
    {
        static string Repo=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
        static string Hash(string path){using var h=SHA256.Create();using var f=File.OpenRead(path);return string.Concat(h.ComputeHash(f).Select(b=>b.ToString("x2")));}
        static void Need(bool condition,string code){if(!condition)throw new InvalidOperationException("S5_READINESS102_"+code);}
        static JObject Proof(string path,string hash,int count,string status)
        {
            var disk=Path.Combine(Repo,path);Need(Hash(disk)==hash,"PROOF_HASH");var p=JObject.Parse(File.ReadAllText(disk));
            var cases=(JArray)p["checks"];Need((string)p["status"]==status&&cases.Count==count&&cases.All(x=>(bool)x["passed"]),"PROOF_CASES");return p;
        }
        public static void ValidateForBuild()
        {
            Need(Hash("Assets/DevGame/S1/Runtime/S1PlayerFirearmMotion.cs")=="10b8343c8604d6bbe40ee287eda0747128d7067a1753f4d8d707df7286bd3225","S9_102_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S5FirearmMotion.cs")=="da5788e79ab91a84a4666d6f6598b5a59e333c9882e21874bd1d8493365b19fa","S9_102_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S5S9OwnerPose.cs")=="42a0db1e916c039d22e3ee2e93b649b63e262b30f5f22beb8420cc4d1d262951","S9_102_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S5S9RemotePose.cs")=="89c1e8879e04e88f9ec4fb8571009470cf5fb03b31cd97b50529d4b1375d7e29","S9_102_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S2RepairCatalog.cs")=="a30b47e9e61bb24c468eead720d5342ea2c4ef1db266e25db8147ef423dc92d6","S9_102_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S3Progress.cs")=="2643d2398d3df884453d134da823836d07dec4037d4d5e3deff66bf96d730e7b","S9_102_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Server/S3CommandsServer.cs")=="93142b5947a76fbd717a5696ed02903104b2139a6e418dbe67a5770745b9707e","S9_102_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/Resources/DevGameWeapons/S9/S9Visual.prefab")=="701f4fd2bdaab792c499599f631fffc030301470ac1042e14c4e296454131a9e","S9_102_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/Resources/DevGameWeapons/S9/S9View.prefab")=="67c978c228f11e669cd774a258e68ff0354ad33676e33d2993748b63a75a1f73","S9_102_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Content/S9/S9.fbx")=="82f9c489842a42ccb79ff8023d715845242efa9e5d0320106163b58fbdef576a","S9_102_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/Resources/DevGameItems/S9.png")=="755daa46e3195feee509b9b4ba352a2e7aa18cb2fce9636b682f10863ae95df0","S9_102_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/Resources/DevGameItems/S9Magazine.png")=="e131777ff0908fd3679029cac5a6c7135d7ad17588e5291c82b58bbc1fcdcdf0","S9_102_VERIFIED_SOURCE_OR_ASSET");
            var s9=Proof("work/s5-completion/s9-102/actual-s9-102-r9.json","e9eabd74e9bd588765ac773cadc058b5d0a6bcc8b752cdbfaa081a638f6f4887",99,"ACTUAL_ISOLATED_S9_ROLE_MUZZLE_POSE_RENDER_ONLY_AND_PRIOR_WEAPONS_PASS");
            Need(!(bool)s9["savedGameOrDatabaseAccessed"]&&!(bool)s9["nativeTwoClientProof"]&&!(bool)s9["fullS5Acceptance"],"S9_102_SCOPED_GRAPHICAL");
            var s9pure=Proof("work/s5-completion/s9-102/ACTIVE-PURE-CHECKS.json","6597c2595544a0fec33afc345c143d336aa43af7750d7981ee54e007abb9ca76",44,"ACTIVE_SOURCE102_DOMAIN44_CHECKS_PASS_NOT_RUNTIME");
            Need(Hash(Path.Combine(Repo,"work/s5-completion/s9-102/R9-IMAGE-REVIEW.json"))=="5e8eeb397cc83297561cb91ff5df6f8ec917500a704f8cd395dae01254ad483d","S9_102_IMAGES_REVIEWED");
            var p9follow101=Proof("work/s5-completion/p9-101/actual-p9-101-r1.json","da56ebfcd4030790547e7541b21a27008b672d98dabc931c7f1abd8e0d43f962",75,"ACTUAL_ISOLATED_P9_ROLE_MUZZLE_POSE_RENDER_ONLY_AND_PRIOR_WEAPONS_PASS");
            Need(!(bool)p9follow101["savedGameOrDatabaseAccessed"]&&!(bool)p9follow101["nativeTwoClientProof"]&&!(bool)p9follow101["fullS5Acceptance"],"P9_101_SCOPED_GRAPHICAL");
            var slots101=Proof("work/s5-completion/artifact-slots101/RESULT.json","f577ee0233d149318f95987c6e1ed5140fe3e3570254e6df2d38ae9531984e06",17,"DECLARED_ARTIFACT_SLOTS_ACTIVE_DOMAIN_PASS_NOT_NATIVE");
            Need(!(bool)slots101["DBWritten"]&&!(bool)slots101["nativeGameChecked"]&&DevGame.S1.S1Game.NetworkProtocol==211,"ARTIFACT_101_SCOPE_AND_COMPATIBILITY");
            Need(Hash(Path.Combine(Repo,"work/s5-completion/p9-101/IMAGE-REVIEW.json"))=="0ded3d85ac2b03f71ce913303703ed2c18a6421ee63fd9bd6a634d602f941c69","P9_101_SIX_CHANGED_IMAGES_REVIEWED");
            Need(Hash("Assets/DevGame/S1/Runtime/S5P9OwnerPose.cs") == "7fcd672c09010223dabc51036649255ff185c0e61463d74dc5326fc56358fc67", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S5P9RemotePose.cs") == "bbf2e06876bbf80d0abbbc4a0cc345e1364d477f4cc9ee0e61dfe417746442fa", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S1Inventory.cs") == "603397dece6a39c63cc70f5758c65e013e6fe4993be18beab5651f88bce95ee4", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S1InventoryValidation.cs") == "e4191ee254fef8a8c5de08828caecaa2b62be3b0a456851b1b3ebee640a355e8", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S1InventoryWeapons.cs") == "30aaa2b08a5eed3b16ee35fee1c5f8c0df28ea9ca26a754cae89cc84352123e3", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S2CombatRules.cs") == "26a16b73611450bc8df6768c6e407393572c0749bbd022f43c1ac633a26bd168", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S3Economy.cs") == "c3b851999939c9500ba41d7caa995151d97dd1bc4b7fd9aae2de26131db73f49", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S1Game.cs") == "13c2320e250e796baffa913f4e63e5b03e765ac51b5d72a6c89e4d1fb50557da", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/Resources/DevGameWeapons/P9/P9Visual.prefab") == "1337d658510fe1fb53ef3370db82948eb4cd9c6109978a7cb94d9b2fb34d3568", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/Resources/DevGameWeapons/P9/P9View.prefab") == "db78149396f428d6e8aa27f0577281fc13c72ce06ce8e0e454f99c35542803db", "P9_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Content/P9/P9.fbx") == "02cd7c82692b5b652a06892bc8db4074cd14ce48990665955daf4a8fdb48dfc6", "P9_VERIFIED_SOURCE_OR_ASSET");
            var p9=Proof("work/s5-completion/p9-100/actual-p9-100-r10.json","68c8ce997cc58ac77c574f88d716fe9b421795fc9777203d006aee2788a180a1",73,"ACTUAL_ISOLATED_P9_ROLE_MUZZLE_POSE_RENDER_ONLY_AND_PRIOR_WEAPONS_PASS");
            Need(!(bool)p9["savedGameOrDatabaseAccessed"]&&!(bool)p9["nativeTwoClientProof"]&&!(bool)p9["fullS5Acceptance"],"P9_SCOPE");
            Need(Hash(Path.Combine(Repo,"work/s5-completion/p9-100/IMAGE-REVIEW.json"))=="3314adb637d408585c1f8a29644881fc83e86ffaa907b407042956706a185a06","P9_IMAGE_REVIEW");
            var p9pure=JObject.Parse(File.ReadAllText(Path.Combine(Repo,"work/s5-completion/p9-100/ACTIVE-PURE-CHECKS.json")));Need(Hash(Path.Combine(Repo,"work/s5-completion/p9-100/ACTIVE-PURE-CHECKS.json"))=="c1d3d92c740a223d866ee7d79b5e36773f13c2608b7f10449285001a112d33b6"&&((JArray)p9pure["checks"]).Count==31&&((JArray)p9pure["checks"]).All(x=>(bool)x["passed"])&&!(bool)p9pure["databaseAccessed"],"P9_ACTIVE_PURE_PROOF");
            Need(Hash("Assets/DevGame/S1/Runtime/S1Player.cs")=="c8b37a256a45e720fa1468146cc7b17be1c7becfc00b0e4217f44414c0c30344","VERIFIED_S1_PLAYER_SOURCE");
            var lag=Proof("work/s5-completion/projectile-budget95/actual-lag95-r1.json","f4faf3e6fd16aa164e94645233497a17dce9005e72056c009d76c3cdc8c78bd6",31,"ACTUAL_ISOLATED_EDITOR_PLAY_HISTORY_PHYSX_AND_IDENTITY_CONTROLS_PASS_NOT_NATIVE_LATENCY_PROOF");
            Need((bool)lag["actualServerOwnedSpawnedTarget"]&&(bool)lag["loopbackEphemeralServer"]&&!(bool)lag["persistentSeedOrGameDataAccessed"]&&!(bool)lag["naturalTransportLatencyProven"],"LAG_SCOPE");
            var visual=Proof("work/s5-completion/detached-body97/actual-presentation97-r1.json","ac2d55498b93ce840ccf8f0934a20e94656c14c1910a494dec36aea3d7ca635e",23,"ACTUAL_ISOLATED_GRAPHICAL_PLAY_S1_PHYSICAL_BODY_WITHOUT_INPUT_READY_AND_ROLE_DEATH_GATES_PASS");
            Need((bool)visual["actualNGOHostAndAuthoredReplica"]&&!(bool)visual["realSecondClientOrNativeBuildProof"]&&!(bool)visual["savedGameOrDatabaseAccessed"]&&!(bool)visual["fullMovementAnimationCoverage"],"VISUAL_SCOPE");
            var remote=Proof("work/s5-completion/remote-held98/actual-remote98-r9.json","5530edbba4070a1f2c2de8ff30b1cd071fa1d68e5a41be552cffff3b75c51d81",31,"ACTUAL_ISOLATED_REMOTE_WEAPON_ROLE_GRIP_AND_RENDER_ONLY_CHECKS_PASS");
            Need(!(bool)remote["savedGameOrDatabaseAccessed"]&&!(bool)remote["nativeTwoClientProof"]&&!(bool)remote["fullS5Acceptance"],"REMOTE_SCOPE");
            Need(Hash(Path.Combine(Repo,"work/s5-completion/remote-held98/IMAGE-REVIEW.json"))=="ebc389f0a0cf007be3e6ead36a38c8357cee6feba19880f406d72916cd8f9519","REMOTE_IMAGE_REVIEW");
            Need(Hash("Assets/DevGame/S1/Runtime/S5MeleePoseDriver.cs")=="b542db211b06dde5c007a2fe4a4dd83aedd527f643e57ba057147a0cdc5279a2","REMOTE_VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Runtime/S4WorldPropReplica.cs")=="de66cc9425f3ed4a00505da7888c7fd8d30e044fe163f4a3c32b709267fdbf0b","REMOTE_VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Runtime/S5PublicEquipmentRules.cs")=="5d1639014ff7421e8bf26f925213e1a16f8becf70f1dc27b29fc2e429afa438e","REMOTE_VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Runtime/S5WeaponRenderClone.cs")=="ef7ec45fcac6fb2425b24e8720154dc50f98d0c3fa6c3bb4604cf4c13133739d","REMOTE_VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Runtime/S5RemoteHeldWeapon.cs")=="cf7870557f438aed39b16a91e7ff0fe3accef54a974e760da77d7811faaa67c2","REMOTE_VERIFIED_SOURCE");
            var knife=Proof("work/s5-completion/knife99/actual-knife99-r5.json","8fffefd746222e73a7e7f18741b6c8f7da741e15137ffea3d455989ff7129f74",51,"ACTUAL_ISOLATED_KNIFE_ROLE_POSE_RENDER_ONLY_AND_PRIOR_WEAPONS_PASS");
            Need(!(bool)knife["savedGameOrDatabaseAccessed"]&&!(bool)knife["nativeTwoClientProof"]&&!(bool)knife["fullS5Acceptance"],"KNIFE_SCOPE");
            Need(Hash(Path.Combine(Repo,"work/s5-completion/knife99/IMAGE-REVIEW.json"))=="d404c850513a2c4d317257dbe1b4f54dcb8a88a3fd4d97f4cfe9ee5bfcd22ac5","KNIFE_REVIEW");
            Need(Hash("Assets/DevGame/S1/Runtime/S5MeleeMotion.cs") == "19c97415f2542897200b463cdafb7869dddc7ae2126f98cb2b8838ab9e07eca7", "KNIFE_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Runtime/S5KnifePresentation.cs") == "d9c7d1ead001aeb14b829ecb1f6803c978d30a5556a34166d709ab9f4c9032dc", "KNIFE_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Server/S5MeleeServer87.cs") == "96d88166f2056a6a94b91c77fb03cf1f5e820b9a470124b70ae9cb8fb5e75b02", "KNIFE_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/Resources/DevGameWeapons/Knife99/KnifeVisual.prefab") == "2ecad1f448c783e9c31161fd08c1971dad3f4edf941fadc50c25bac9cfb4f108", "KNIFE_VERIFIED_SOURCE_OR_ASSET");
            Need(Hash("Assets/DevGame/S1/Content/Knife99/Knife.fbx") == "c461ac9dc147bdda3adcbbf9686b7dae7e6670d7b363894ab20a1d5767435695", "KNIFE_VERIFIED_SOURCE_OR_ASSET");
            string pure=Path.Combine(Repo,"work/s5-completion/s9-102/BUDGET-CHECKS.json");Need(Hash(pure)=="ce169b17aa10a364ca271b08f55596bf329b08438ce5304f2bcb022114c6382c","PURE_PROOF");var budget=JObject.Parse(File.ReadAllText(pure));
            Need((string)budget["status"]=="PURE_RESERVATION_INTERLEAVING_CHECKS_PASS_NOT_CLIENT_LOAD"&&(int)budget["exitCode"]==0&&(int)budget["checks"]==13&&(int)budget["capacity"]==18000&&(int)budget["pending"]==0,"PURE_SCOPE");
            Need(Hash("Assets/DevGame/S1/Server/S2CombatServer.cs")=="385a15ee1edb4c28ee9481749b9a5e63ac8c32bdf1ba3afc93d221a1950b6b91","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S5BallisticHistory.cs")=="d1d2966713ca715039c855c711fd413c7e2a751433c3b290654caa09a44ed0d2","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S5PlayerBallisticsServer.cs")=="338ba98832cf0d5b4c1034482587ef7f63c5513867661123104c498f4a6f51a2","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S1Dedicated.cs")=="6316f221582dfb6ea2c11f3b289b242dc97ddd815cec3751a55ff5ef2f7b0d6f","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S1/Server/S5ProjectileBudget.cs")=="cf63cfd4df7bc90379827027f15ba26de287a913dbb8dec6acbdae4c130cb8c8","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/S3/Verification/S3GameplayProbe.cs")=="98594bc51653084299453d63e255a73cee5a8231690ea1f6779306d335906247","VERIFIED_SOURCE");
            Need(Hash("Assets/DevGame/V01/Runtime/Presentation/RemoteCharacterPresentation.cs")=="c00e08a95af7d9c3e0fa009408c5e0e43f2379a2ec7ef65134a162941da8a167","VERIFIED_SOURCE");
        }
        public static string[] BuildEvidencePaths()=>new[]{"repo:work/s5-completion/s9-102/actual-s9-102-r9.json","repo:work/s5-completion/s9-102/actual-s9-102-Editor-r9.log","repo:work/s5-completion/s9-102/R9-IMAGE-REVIEW.json","repo:work/s5-completion/s9-102/ACTIVE-PURE-CHECKS.json","repo:work/s5-completion/s9-102/BUDGET-CHECKS.json","repo:work/s5-completion/s9-102/READER11-QUALIFICATION.json","repo:work/s5-completion/s9-102/PROTOCOL-BINARIES.json","repo:work/s5-completion/s9-102/IMPORT-PROCESS-RESULT.json","repo:work/s5-completion/s9-102/FP-FIT.json","repo:work/s5-completion/s9-102/ICONS-SOURCE.json","repo:work/s5-completion/s9-102/archived-editor102-r9/S5S9Check102.cs","repo:work/s5-completion/s9-102/archived-editor102-r9/DevGame.QA.Readiness102.Editor.asmdef","repo:work/s5-completion/s9-102/active-core-check/Program.cs","repo:work/s5-completion/s9-102/active-core-check/Check.csproj","repo:work/s5-completion/s9-102/budget-check/Program.cs","repo:work/s5-completion/s9-102/budget-check/Check.csproj","repo:work/s5-completion/s9-102/s9-remote-ads-pitch102-r9.png","repo:work/s5-completion/s9-102/s9-remote-reload102-r9.png","repo:work/s5-completion/s9-102/s9-owner-ads102-r9.png","repo:work/s5-completion/s9-102/s9-reload-side102-r9.png","repo:assets-source/s5/compact-smg-s9-v1/SOURCE.json","repo:assets-source/s5/compact-smg-s9-v1/PREVIEW-REVIEW.json","repo:work/s5-completion/active-integration102/APPLIED.json","repo:work/s5-completion/active-integration102/PUBLIC-MOTION-EDITOR99.json","repo:work/s5-completion/p9-101/actual-p9-101-r1.json","repo:work/s5-completion/p9-101/actual-p9-101-Editor-r1.log","repo:work/s5-completion/p9-101/IMAGE-REVIEW.json","repo:work/s5-completion/p9-101/APPLIED.json","repo:work/s5-completion/p9-101/archived-editor101-r1/S5P9Check101.cs","repo:work/s5-completion/artifact-slots101/RESULT.json","repo:work/s5-completion/artifact-slots101/Program.cs","repo:work/s5-completion/artifact-slots101/Check.csproj","repo:work/s5-completion/artifact-slots101/before-r2.log","repo:work/s5-completion/artifact-slots101/READER10-QUALIFICATION.json","repo:work/s5-completion/artifact-slots101/PROTOCOL-BINARIES.json","repo:work/s5-completion/active-integration101/PROTOCOL210.json","repo:work/s5-completion/p9-100/actual-p9-100-r10.json","repo:work/s5-completion/p9-100/actual-p9-100-Editor-r10.log","repo:work/s5-completion/p9-100/IMAGE-REVIEW.json","repo:work/s5-completion/p9-100/IMPORT.json","repo:work/s5-completion/p9-100/AXIS-NORMALIZE.json","repo:work/s5-completion/p9-100/ACTIVE-BODY-FIX.json","repo:work/s5-completion/p9-100/ACTIVE-PURE-CHECKS.json","repo:work/s5-completion/p9-100/READER9-QUALIFICATION.json","repo:work/s5-completion/p9-100/PROTOCOL-BINARIES.json","repo:work/s5-completion/p9-100/archived-editor100-r10/S5P9Check100.cs","repo:work/s5-completion/p9-100/archived-editor100-r10/DevGame.QA.Readiness100.Editor.asmdef","repo:work/s5-completion/p9-100/derive-render-assets.py","repo:work/s5-completion/p9-100/DERIVED-ASSET.json","repo:work/s5-completion/projectile-budget95/actual-lag95-r1.json","repo:work/s5-completion/projectile-budget95/actual-lag95-Editor-r1.log","repo:work/s5-completion/detached-body97/actual-presentation97-r1.json","repo:work/s5-completion/detached-body97/actual-presentation97-Editor-r1.log","repo:work/s5-completion/s9-102/BUDGET-CHECKS.json","repo:work/s5-completion/projectile-budget95/check/Program.cs","repo:work/s5-completion/projectile-budget95/check/ProjectileBudgetCheck.csproj","repo:work/s5-completion/projectile-budget95/archived-editor95-r1/S5LagCompensationCheck95.cs","repo:work/s5-completion/detached-body97/archived-editor97-r1/S5PresentationCheck97.cs","repo:work/s5-completion/active-integration97/EDITOR-CHECKS.json","repo:work/s5-completion/remote-held98/actual-remote98-r9.json","repo:work/s5-completion/remote-held98/actual-remote98-Editor-r9.log","repo:work/s5-completion/remote-held98/IMAGE-REVIEW.json","repo:work/s5-completion/remote-held98/archived-editor98-r9/S5RemoteWeaponCheck98.cs","repo:work/s5-completion/remote-held98/EXPLICIT-UNITY-API-UPDATE.json","repo:work/s5-completion/active-integration98/EDITOR-CHECKS.json","repo:work/s5-completion/knife99/actual-knife99-r5.json","repo:work/s5-completion/knife99/actual-knife99-Editor-r5.log","repo:work/s5-completion/knife99/IMAGE-REVIEW.json","repo:work/s5-completion/knife99/EXPORT.json","repo:work/s5-completion/knife99/IMPORT.json","repo:work/s5-completion/knife99/archived-editor99-r5/S5KnifeCheck99.cs","repo:work/s5-completion/knife99/archived-editor99-r5/DevGame.QA.Readiness99.Editor.asmdef"};
    }
}
