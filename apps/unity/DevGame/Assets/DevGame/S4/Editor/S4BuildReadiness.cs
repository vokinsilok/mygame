using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using DevGame.S1;
using DevGame.S1.Zone;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S4.Editor
{
    // Readonly census изготовленного содержимого; не seed/adopt/play и не изменение сцен.
    public static class S4BuildReadiness
    {
        static string Hash(string path){using var h=SHA256.Create();using var f=File.OpenRead(path);return string.Concat(h.ComputeHash(f).Select(b=>b.ToString("x2")));}
        static void Require(bool value,string code){if(!value)throw new InvalidDataException(code);}
        public static void ExportBuildPackageRoots102()
        {
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../..")),input=Path.Combine(repo,"work/s4-integration/build-inputs/READINESS102.json"),output=Path.Combine(repo,"work/s4-integration/build-inputs/PACKAGE-ROOTS102.json");
            Require(!EditorApplication.isPlayingOrWillChangePlaymode&&!File.Exists(output),"S4_PACKAGE_ROOTS_CREATE_ONLY");var ready=JObject.Parse(File.ReadAllText(input));var paths=((JArray)ready["dependencies"]).Values<string>().Concat(((JArray)ready["evidenceInputs"]).Values<string>()).Where(p=>p.StartsWith("Packages/",StringComparison.Ordinal)&&p.Split('/').Length>2);var rows=new JArray();
            foreach(var group in paths.GroupBy(p=>p.Split('/')[1],StringComparer.Ordinal))
            {
                var info=UnityEditor.PackageManager.PackageInfo.FindForAssetPath(group.First());Require(info!=null&&info.name==group.Key&&Directory.Exists(info.resolvedPath),"S4_PACKAGE_ROOT_NOT_RESOLVED:"+group.Key);
                rows.Add(new JObject{{"name",info.name},{"assetPath",info.assetPath},{"resolvedPath",info.resolvedPath},{"version",info.version}});
            }
            using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write))using(var writer=new StreamWriter(file))writer.Write(new JObject{{"schema","devgame-s4-build-package-roots-v1"},{"readinessSha256",Hash(input)},{"packages",rows}}.ToString());Debug.Log("S4_PACKAGE_ROOTS_EXPORTED:"+rows.Count);
        }
        public static void InspectResolvedLinuxSdk68()
        {
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../..")),output=Path.Combine(repo,"work/s4-integration/build-inputs/SDK-RESOLVED68.json");Require(!EditorApplication.isPlayingOrWillChangePlaymode&&!File.Exists(output),"S4_SDK_SNAPSHOT_CREATE_ONLY");
            var rows=new JArray();var names=new[]{"com.unity.sdk.linux-arm64","com.unity.sdk.linux-x86_64","com.unity.toolchain.macos-arm64-linux","com.unity.sysroot.base"};
            foreach(var name in names){var info=UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Single(p=>p.name==name);rows.Add(new JObject{{"name",name},{"version",info.version},{"resolvedPath",info.resolvedPath}});if(name.StartsWith("com.unity.sdk.linux-",StringComparison.Ordinal))Require(info.version=="1.1.1","S4_LINUX_SDK_NOT_RESOLVED111");}
            using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write))using(var writer=new StreamWriter(file))writer.Write(new JObject{{"packages",rows},{"manifestSha256",Hash("Packages/manifest.json")},{"lockSha256",Hash("Packages/packages-lock.json")},{"status","actual registered SDKs resolved before source freeze; no runtime/game PASS"}}.ToString());Debug.Log("S4_LINUX_SDK111_RESOLVED_BEFORE_FREEZE");
        }
        public static void Inspect()
        {
            const string author="Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
            string output=Path.Combine(repo,"work/s4-integration/build-inputs/READINESS102.json");
            Require(!File.Exists(output),"S4_BUILD_CENSUS_REFUSE_OVERWRITE");
            Require(!EditorApplication.isPlayingOrWillChangePlaymode&&Hash(author)=="f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4","S4_BUILD_AUTHOR_OR_PLAY");
            for(int i=0;i<SceneManager.sceneCount;i++)Require(!SceneManager.GetSceneAt(i).isDirty,"S4_BUILD_CENSUS_UNSAVED");
            var scene=EditorSceneManager.OpenScene(S4Builder.ScenePath,OpenSceneMode.Single);
            var game=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<S1Game>(true)).Single();
            var bootstrap=game.GetComponent<S4WorldBootstrap>();var population=game.GetComponent<S4PopulationContent>();var vehicles=game.GetComponent<S4VehicleContent>();
            Require(bootstrap!=null&&bootstrap.OriginalManifest!=null&&population!=null&&population.Roles?.Length==16&&vehicles!=null&&vehicles.Vehicles?.Length==9,"S4_BUILD_CENSUS_BINDINGS");
            var host=game.GetComponent<S4ZoneHostContent>();Require(host!=null,"S4_BUILD_CENSUS_ZONE_HOST_REQUIRED");
            var zoneDefinition=host.ReadDefinition();var climateSettings=host.ReadClimate();
            Require(host.PoweredChargers!=null&&host.PoweredChargers.Length>0&&host.ExposureVolumes!=null&&host.ExposureVolumes.Length>0,"S4_BUILD_CENSUS_HOST_VOLUMES");
            foreach(var collider in host.PoweredChargers)Require(collider!=null&&collider.enabled&&collider.isTrigger&&collider.gameObject.scene==scene&&collider.gameObject.activeInHierarchy,"S4_BUILD_CENSUS_CHARGER_REF");
            foreach(var volume in host.ExposureVolumes)Require(volume!=null&&volume.Volume!=null&&volume.Volume.enabled&&volume.Volume.isTrigger&&volume.Volume.gameObject.scene==scene&&volume.Volume.gameObject.activeInHierarchy&&
                float.IsFinite(volume.RadiationPerSecond)&&volume.RadiationPerSecond>=0&&float.IsFinite(volume.PsiPerSecond)&&volume.PsiPerSecond>=0&&volume.RadiationPerSecond+volume.PsiPerSecond>0,"S4_BUILD_CENSUS_EXPOSURE_REF");
            string manifest=AssetDatabase.GetAssetPath(bootstrap.OriginalManifest);Require(Hash(manifest)==bootstrap.ExpectedManifestSha256,"S4_BUILD_CENSUS_MANIFEST_SHA");
            var doc=JObject.Parse(File.ReadAllText(manifest));string evidence=(string)doc["EvidenceManifest"],evidenceSha=(string)doc["EvidenceManifestSha256"];
            var hostWorld=Guid.Parse((string)doc["Surface"]["WorldId"]);var initialZone=host.CreateZone(hostWorld,1u,0);initialZone.Validate();
            var initialClimate=S4ClimateRules.Create(hostWorld,1u,climateSettings);S4ClimateRules.Sample(initialClimate,climateSettings,0,0,0);
            Require(!string.IsNullOrEmpty(evidence)&&Hash(evidence)==evidenceSha,"S4_BUILD_CENSUS_EVIDENCE");
            var full=JObject.Parse(File.ReadAllText(evidence));var pinned=new JArray();
            Require(((JArray)full["SourcePins"]).Count(p=>(string)p["Role"]=="generated-navigation-data")==1024,"S4_BUILD_CENSUS_NAVIGATION1024");
            foreach(var pin in ((JArray)full["SourcePins"]).Cast<JObject>())
            {
                string path=(string)pin["Path"];bool repositoryPin=path.StartsWith("repo:",StringComparison.Ordinal);
                string disk=repositoryPin?Path.GetFullPath(Path.Combine(repo,path.Substring(5))):path;
                Require(!repositoryPin||disk.StartsWith(repo+Path.DirectorySeparatorChar,StringComparison.Ordinal),"S4_BUILD_CENSUS_REPOSITORY_PATH:"+path);
                Require(File.Exists(disk)&&Hash(disk)==(string)pin["Sha256"],"S4_BUILD_CENSUS_SOURCE_PIN:"+path);
                string guid=(string)pin["Guid"];Require(string.IsNullOrEmpty(guid)||!repositoryPin&&AssetDatabase.AssetPathToGUID(path)==guid,"S4_BUILD_CENSUS_GUID:"+path);pinned.Add(path);
            }
            // This repair preserves all original pins; its new measurements and scene bind
            // are separately sealed build evidence, rather than invented original source pins.
            var polish=S4UnifiedGroundRepair81.ValidateForBuild(manifest);S4WorkshopWallRepair93.ValidateForBuild();S4CompletionReadiness102.ValidateForBuild();
            string heightManifest=S4WorldPolishRepair77.BaseRuntime,heightEvidence=S4WorldPolishRepair77.BaseFull;
            string repair=Path.GetDirectoryName(heightManifest).Replace('\\','/');
            Require(repair=="Assets/DevGame/S4/OriginalWorld/original-002/Repairs/territory-height-070","S4_BUILD_CENSUS_HEIGHT_REPAIR_REQUIRED");
            var repairReceipt=JObject.Parse(File.ReadAllText(repair+"/RECEIPT.json"));
            var bindReceipt=JObject.Parse(File.ReadAllText(repair+"/SCENE_BIND_RECEIPT.json"));
            Require(Hash(heightManifest)==(string)repairReceipt["manifestSha256"]&&Hash(heightEvidence)==(string)repairReceipt["fullSha256"]&&Hash(repair+"/MEASUREMENTS.json")== (string)repairReceipt["measurementsSha256"]&&
                (string)bindReceipt["newManifestSha256"]==Hash(heightManifest)&&(bool)bindReceipt["allOtherSceneBytesPreserved"]&&!(bool)bindReceipt["authorSceneSaved"],"S4_BUILD_CENSUS_REPAIR_RECEIPTS");
            const string hostReceipt="Assets/DevGame/S4/HostBindings/host-072/COMPLETE.json",hostPlan="Assets/DevGame/S4/HostContent/host-071/BindingsPlan.json";
            Require(Hash(hostReceipt)=="5621187f2bee5e6620f96e4f978fdd3ab19f24a908042b26d22343a680e197c5","S4_BUILD_CENSUS_HOST_5621187f2bee5e6620f96e4f978fdd3ab19f24a908042b26d22343a680e197c5");
            var hostBind=JObject.Parse(File.ReadAllText(hostReceipt));var delta=hostBind["sceneDelta"];
            Require((string)hostBind["status"]=="BOUND_NOT_GAME_PASS"&&(string)hostBind["scene"]==S4Builder.ScenePath&&
                (string)hostBind["sceneBeforeSha256"]==(string)bindReceipt["afterSha256"]&&(string)polish["sceneBeforeSha256"]==(string)hostBind["sceneAfterSha256"]&&
                (string)hostBind["sceneGuid"]==AssetDatabase.AssetPathToGUID(S4Builder.ScenePath)&&Hash(S4Builder.ScenePath+".meta")== (string)hostBind["sceneMetaSha256"]&&
                (string)hostBind["planSha256"]==Hash(hostPlan)&&!(bool)hostBind["sourceSceneSaved"]&&!(bool)hostBind["DBAccessed"]&&
                (bool)delta["allOtherExistingBlockBytesExact"]&&((JArray)delta["newSerializedObjects"]).Count==15&&((JArray)delta["allowedExistingChanges"]).Values<string>().SequenceEqual(new[]{"GameRoot.m_Component append S4ZoneHostContent","GameRoot.Transform.m_Children append S4ZoneHostBindings71"}),"S4_BUILD_CENSUS_HOST_BIND_CHAIN");
            pinned.Add(hostReceipt);pinned.Add(hostPlan);foreach(string path in S4UnifiedGroundRepair81.BuildEvidencePaths())pinned.Add(path);foreach(string path in S4WorkshopWallRepair93.BuildEvidencePaths())pinned.Add(path);foreach(string path in S4CompletionReadiness102.BuildEvidencePaths())pinned.Add(path);
            foreach(string path in new[]{repair+"/RECEIPT.json",repair+"/MEASUREMENTS.json",repair+"/SCENE_BIND_RECEIPT.json",
                "Assets/DevGame/S4/SceneBindings/world-006/SCENE_COMPLETE.json","Assets/DevGame/S4/OriginalWorld/original-002/Repairs/special-nav-046/RECEIPT.json"})
            {Require(File.Exists(path),"S4_BUILD_CENSUS_REPAIR_EVIDENCE:"+path);pinned.Add(path);}
            string[] scenes=((JArray)doc["BuildScenes"]).Values<string>().ToArray();Require(scenes.Length==2049&&scenes.Distinct(StringComparer.Ordinal).Count()==scenes.Length&&scenes.Contains(S4Builder.ScenePath)&&scenes.All(File.Exists),"S4_BUILD_CENSUS_SCENE_SET");
            var dependencies=AssetDatabase.GetDependencies(scenes.Concat(new[]{"Assets/Resources/DevGameWeapons/S9/S9Visual.prefab","Assets/Resources/DevGameWeapons/S9/S9View.prefab","Assets/Resources/DevGameItems/S9.png","Assets/Resources/DevGameItems/S9Magazine.png","Assets/Resources/DevGameWeapons/Knife99/KnifeVisual.prefab","Assets/Resources/DevGameWeapons/P9/P9Visual.prefab","Assets/Resources/DevGameWeapons/P9/P9View.prefab","Assets/Resources/DevGameItems/P9.png","Assets/Resources/DevGameItems/P9Magazine.png","Assets/Resources/DevGameItems/Ammo9x19.png"}).ToArray(),true).Where(File.Exists).Distinct(StringComparer.Ordinal).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
            string zonePath=AssetDatabase.GetAssetPath(host.ZoneDefinition),climatePath=AssetDatabase.GetAssetPath(host.ClimateProfile);
            Require(!string.IsNullOrEmpty(zonePath)&&!string.IsNullOrEmpty(climatePath)&&dependencies.Contains(zonePath)&&dependencies.Contains(climatePath),"S4_BUILD_CENSUS_HOST_PROFILE_DEPENDENCIES");
            Require(dependencies.Contains(manifest)&&dependencies.Any(p=>p.EndsWith("/NavigationData/surface-00-00.asset",StringComparison.Ordinal)),"S4_BUILD_CENSUS_REAL_NAVIGATION_DEPENDENCY");
            S4VehicleVisiblePartsCatalog.RequireDamageShader();
            Require(!ShaderUtil.ShaderHasError(S4VehicleVisiblePartsCatalog.RequireDamageShader()),"S4_VISIBLE_PARTS_SHADER_IMPORT_ERROR");
            var prefabRows=new JArray();var profiles=ZonePopulationProfiles.Create();var models=S4VehicleSettings.Initial(Guid.Parse((string)doc["Surface"]["WorldId"])).Models;
            foreach(var role in population.Roles){Require(role!=null&&role.Prefab!=null,"S4_BUILD_CENSUS_POPULATION_PREFAB");string p=AssetDatabase.GetAssetPath(role.Prefab);Require(dependencies.Contains(p),"S4_BUILD_CENSUS_POPULATION_DEPENDENCY");var replica=role.Prefab.GetComponent<S4PopulationReplica>();Require(replica!=null,"S4_BUILD_CENSUS_POPULATION_REPLICA");replica.ValidateContent(profiles[role.Profile]);prefabRows.Add(new JObject{{"role",role.Profile},{"path",p},{"guid",AssetDatabase.AssetPathToGUID(p)},{"sha256",Hash(p)}});}
            foreach(var vehicle in vehicles.Vehicles){Require(vehicle!=null&&vehicle.Prefab!=null,"S4_BUILD_CENSUS_VEHICLE_PREFAB");string p=AssetDatabase.GetAssetPath(vehicle.Prefab);Require(dependencies.Contains(p),"S4_BUILD_CENSUS_VEHICLE_DEPENDENCY");var model=models.Single(m=>m.Id==vehicle.ModelId);vehicle.Validate(model);S4VehicleVisiblePartsCatalog.ValidatePrefab(vehicle.Prefab);var rig=vehicle.Prefab.GetComponent<S4VehicleBallisticRig>();Require(rig!=null,"S4_BUILD_CENSUS_BALLISTIC_RIG");rig.Validate(model);prefabRows.Add(new JObject{{"model",vehicle.ModelId},{"path",p},{"guid",AssetDatabase.AssetPathToGUID(p)},{"sha256",Hash(p)}});}
            string animationNative="work/s4-integration/animation-native73/production/actual-001-native/PROOF.json",animationFix="work/s4-integration/root-fixes/animator-metadata73/APPLIED.json";
            string nativeDisk=Path.Combine(repo,animationNative);var nativeProof=JObject.Parse(File.ReadAllText(nativeDisk));var nativeFix=JObject.Parse(File.ReadAllText(Path.Combine(repo,animationFix)));
            Require(Hash(nativeDisk)=="390fa07f29712001b269c9be1d986e66d38907ba8081ff5422a341f28358e519"&&(bool)nativeProof["completed"]&&(int)nativeProof["observedRoles"]==16&&
                (bool)nativeProof["allUnboundGraphsHaveRequiredFive"]&&(bool)nativeProof["allReboundInstancesHaveRequiredFive"]&&!(bool)nativeProof["allPrefabAssetsHaveRequiredFive"]&&
                !(bool)nativeProof["gamePass"]&&!(bool)nativeProof["networkStarted"]&&!(bool)nativeProof["worldOrDBOpened"]&&Hash("Assets/DevGame/S1/Runtime/S4PopulationReplica.cs")== (string)nativeFix["finalAfter"],"S4_BUILD_CENSUS_ANIMATION_NATIVE_CONTRACT");
            pinned.Add("repo:"+animationNative);pinned.Add("repo:"+animationFix);pinned.Add("Assets/DevGame/S4/SceneBinding/Editor/AnimationNative73Inputs.json");
            string motorProofPath="work/s4-integration/vehicle-motor-native78/production/actual-003-native/PROOF.json";
            var motorProof=JObject.Parse(File.ReadAllText(Path.Combine(repo,motorProofPath)));
            Require(Hash("Assets/DevGame/S1/Runtime/S4VehicleServerMotor.cs")=="281c2a7c7ba4b61a6f00f41f99e1a8a2bddf32ad8e331452b8cee59263b3533a"&&
                Hash(Path.Combine(repo,motorProofPath))=="8115aeda82726541799ee8d1e888aafd7c8f1b4a9afa2eeed33cdfb2981e55bb"&&
                (bool)motorProof["diagnosticValid"]&&(bool)motorProof["regressionAccepted"]&&(bool)motorProof["ownedInstancesDestroyed"]&&
                !(bool)motorProof["networkStarted"]&&!(bool)motorProof["worldOrDBOpened"]&&!(bool)motorProof["productValidationBypassed"]&&
                !(bool)motorProof["gamePass"]&&((JArray)motorProof["vehicles"]).Count==9,"S4_BUILD_CENSUS_MOTOR_NATIVE_EQUIPMENT");
            pinned.Add("repo:"+motorProofPath);pinned.Add("repo:work/s4-integration/root-fixes/motor-wheel-bind78/APPLIED.json");
            pinned.Add("Assets/DevGame/S4/SceneBinding/Editor/VehicleMotorNative78R3Inputs.json");
            Require(Hash("Assets/DevGame/S1/Server/S4VehicleIntentsServer.cs")=="848fca8bd5e52df94d573866b23edf9f2555a432eb34a1956f07dd62f93776c2"&&
                Hash(Path.Combine(repo,"work/s4-integration/vehicle-issue-height78-editor-r1/MEASUREMENTS.json"))=="88229e3f85ed88919b4f5573bc2d5118f4472eb0ff99483641b8e5a241769404","S4_BUILD_CENSUS_ISSUE_HEIGHT_MEASUREMENT");
            pinned.Add("repo:work/s4-integration/vehicle-issue-height78-editor-r1/MEASUREMENTS.json");
            pinned.Add("repo:work/s4-integration/root-fixes/height78-applied/APPLIED.json");
            Require(Hash("Assets/DevGame/S1/Server/S4DurableWorldFramesServer.cs")=="71c3bd1a52c5515d0ea30f20787fff14acc2e3f6dbb4ff76aa26e311ea817bc9"&&Hash(Path.Combine(repo,"apps/common-server/schema.sql"))=="22b9c47829aa961e0dd5288b60eade73c8ff697cdd91e15d10cf1c6107f599f9","S4_BUILD_CENSUS_DISCONNECT_SCHEMA_FIX");
            pinned.Add("repo:apps/common-server/schema.sql");pinned.Add("repo:work/s4-integration/disconnect-frame74/PINS.json");pinned.Add("repo:work/s4-integration/disconnect74-apply.json");pinned.Add("repo:work/s4-integration/root-fixes/runtime-observability74/APPLIED.json");
            Require(Hash("Assets/DevGame/S1/Server/S4WorldHostServer.cs")=="1543bcdebb5b4c699ea0b82f6fce381454f26708c062c8023d7c4cb14b4254d7"&&Hash(Path.Combine(repo,"work/s4-integration/root-fixes/admission-drain80/S4WorldHostServer.cs.before.txt"))=="737603ad2c244e53f4fd02efbfaa8b78604097a07a021a4b3531fff480946d36"&&Hash("Assets/DevGame/S1/Server/S2RuntimeMetricsServer.cs")=="cb4661d36505fe95c10034ccc7827c62a3bc1d3374ee79eace0166b429485807","S4_BUILD_CENSUS_FRAME_FAIRNESS_FIX");
            pinned.Add("repo:work/s4-integration/frame-fairness75/PINS.json");pinned.Add("repo:work/s4-integration/frame-fairness75-apply.json");pinned.Add("repo:work/s4-integration/root-fixes/frame-generation75/APPLIED.json");
            pinned.Add("repo:work/s4-integration/admission-boundary77/PINS.json");pinned.Add("repo:work/s4-integration/root-fixes/admission77/APPLIED.json");pinned.Add("repo:work/s4-integration/admission-boundary77/preimage/apps/unity/DevGame/Assets/DevGame/S1/Server/S4WorldHostServer.cs");
            Require(Hash(Path.Combine(repo,"work/s5-completion/root-integration/APPLIED.json"))=="a8d25e417184777724c1e6617ac53b8267b917d134237e238d9633c5b97f55ea","S4_BUILD_CENSUS_SOURCE80_RECEIPT");pinned.Add("repo:work/s5-completion/root-integration/APPLIED.json");
            Require(Hash(Path.Combine(repo,"work/s4-integration/root-fixes/admission-drain80/APPLIED.json"))=="6f47560edb788759fe8f5e828717f42af3b5fd9e4eb84fcdd956c208c419b0a8","S4_BUILD_CENSUS_SOURCE80_RECEIPT");pinned.Add("repo:work/s4-integration/root-fixes/admission-drain80/APPLIED.json");
            Require(Hash(Path.Combine(repo,"work/s4-integration/root-fixes/static-contact80/APPLIED.json"))=="3c78136006875e7a05acb97aa6f8b33bc9e65dc4cc9fb4950b059490e7241e2d","S4_BUILD_CENSUS_SOURCE80_RECEIPT");pinned.Add("repo:work/s4-integration/root-fixes/static-contact80/APPLIED.json");
            Require(Hash(author)=="f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4","S4_BUILD_CENSUS_AUTHOR_FINAL");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var result=new JObject{{"schema","devgame-s4-build-input-census-v1"},{"profile",S1Game.Version},{"networkProtocol",(int)S1Game.NetworkProtocol},{"scene",S4Builder.ScenePath},{"sceneSha256",Hash(S4Builder.ScenePath)},{"manifest",manifest},{"manifestSha256",Hash(manifest)},{"evidence",evidence},{"evidenceSha256",evidenceSha},{"buildScenes",JArray.FromObject(scenes)},{"dependencies",JArray.FromObject(dependencies.Concat(new[]{S4VehicleVisiblePartsCatalog.DamageShaderAsset}).Distinct(StringComparer.Ordinal).OrderBy(p=>p,StringComparer.Ordinal))},{"evidenceInputs",pinned},{"prefabs",prefabRows},{"status","manufactured inputs; runtime/game/T4 not verified"}};
            result["zoneHost"]=new JObject{{"definition",zonePath},{"definitionSha256",Hash(zonePath)},{"climate",climatePath},{"climateSha256",Hash(climatePath)},{"opaqueLayers",host.OpaqueLayers.value},{"buildingLayers",host.BuildingLayers.value},
                {"anomalies",zoneDefinition.Anomalies.Length},{"artifactFields",zoneDefinition.Fields.Length},{"chargers",host.PoweredChargers.Length},{"exposureVolumes",host.ExposureVolumes.Length},{"actualContentApiValidated",true}};
            using var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write);using var writer=new StreamWriter(file);writer.Write(result.ToString(Newtonsoft.Json.Formatting.Indented));
            Debug.Log("S4_BUILD_CENSUS_CREATED scenes="+scenes.Length+" dependencies="+dependencies.Length);
        }
    }
}
