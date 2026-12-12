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
        public static void ExportBuildPackageRoots62()
        {
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../..")),input=Path.Combine(repo,"work/s4-integration/build-inputs/READINESS.json"),output=Path.Combine(repo,"work/s4-integration/build-inputs/PACKAGE-ROOTS.json");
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
            string output=Path.Combine(repo,"work/s4-integration/build-inputs/READINESS.json");
            Require(!File.Exists(output),"S4_BUILD_CENSUS_REFUSE_OVERWRITE");
            Require(!EditorApplication.isPlayingOrWillChangePlaymode&&Hash(author)=="f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4","S4_BUILD_AUTHOR_OR_PLAY");
            for(int i=0;i<SceneManager.sceneCount;i++)Require(!SceneManager.GetSceneAt(i).isDirty,"S4_BUILD_CENSUS_UNSAVED");
            var scene=EditorSceneManager.OpenScene(S4Builder.ScenePath,OpenSceneMode.Single);
            var game=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<S1Game>(true)).Single();
            var bootstrap=game.GetComponent<S4WorldBootstrap>();var population=game.GetComponent<S4PopulationContent>();var vehicles=game.GetComponent<S4VehicleContent>();
            Require(bootstrap!=null&&bootstrap.OriginalManifest!=null&&population!=null&&population.Roles?.Length==16&&vehicles!=null&&vehicles.Vehicles?.Length==9,"S4_BUILD_CENSUS_BINDINGS");
            string manifest=AssetDatabase.GetAssetPath(bootstrap.OriginalManifest);Require(Hash(manifest)==bootstrap.ExpectedManifestSha256,"S4_BUILD_CENSUS_MANIFEST_SHA");
            var doc=JObject.Parse(File.ReadAllText(manifest));string evidence=(string)doc["EvidenceManifest"],evidenceSha=(string)doc["EvidenceManifestSha256"];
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
            string[] scenes=((JArray)doc["BuildScenes"]).Values<string>().ToArray();Require(scenes.Length==2049&&scenes.Distinct(StringComparer.Ordinal).Count()==scenes.Length&&scenes.Contains(S4Builder.ScenePath)&&scenes.All(File.Exists),"S4_BUILD_CENSUS_SCENE_SET");
            var dependencies=AssetDatabase.GetDependencies(scenes,true).Where(File.Exists).Distinct(StringComparer.Ordinal).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
            Require(dependencies.Contains(manifest)&&dependencies.Any(p=>p.EndsWith("/NavigationData/surface-00-00.asset",StringComparison.Ordinal)),"S4_BUILD_CENSUS_REAL_NAVIGATION_DEPENDENCY");
            S4VehicleVisiblePartsCatalog.RequireDamageShader();
            Require(!ShaderUtil.ShaderHasError(S4VehicleVisiblePartsCatalog.RequireDamageShader()),"S4_VISIBLE_PARTS_SHADER_IMPORT_ERROR");
            var prefabRows=new JArray();var profiles=ZonePopulationProfiles.Create();var models=S4VehicleSettings.Initial(Guid.Parse((string)doc["Surface"]["WorldId"])).Models;
            foreach(var role in population.Roles){Require(role!=null&&role.Prefab!=null,"S4_BUILD_CENSUS_POPULATION_PREFAB");string p=AssetDatabase.GetAssetPath(role.Prefab);Require(dependencies.Contains(p),"S4_BUILD_CENSUS_POPULATION_DEPENDENCY");var replica=role.Prefab.GetComponent<S4PopulationReplica>();Require(replica!=null,"S4_BUILD_CENSUS_POPULATION_REPLICA");replica.ValidateContent(profiles[role.Profile]);prefabRows.Add(new JObject{{"role",role.Profile},{"path",p},{"guid",AssetDatabase.AssetPathToGUID(p)},{"sha256",Hash(p)}});}
            foreach(var vehicle in vehicles.Vehicles){Require(vehicle!=null&&vehicle.Prefab!=null,"S4_BUILD_CENSUS_VEHICLE_PREFAB");string p=AssetDatabase.GetAssetPath(vehicle.Prefab);Require(dependencies.Contains(p),"S4_BUILD_CENSUS_VEHICLE_DEPENDENCY");var model=models.Single(m=>m.Id==vehicle.ModelId);vehicle.Validate(model);S4VehicleVisiblePartsCatalog.ValidatePrefab(vehicle.Prefab);var rig=vehicle.Prefab.GetComponent<S4VehicleBallisticRig>();Require(rig!=null,"S4_BUILD_CENSUS_BALLISTIC_RIG");rig.Validate(model);prefabRows.Add(new JObject{{"model",vehicle.ModelId},{"path",p},{"guid",AssetDatabase.AssetPathToGUID(p)},{"sha256",Hash(p)}});}
            Require(Hash(author)=="f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4","S4_BUILD_CENSUS_AUTHOR_FINAL");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var result=new JObject{{"schema","devgame-s4-build-input-census-v1"},{"profile","s4.0.0-dev"},{"networkProtocol",205},{"scene",S4Builder.ScenePath},{"sceneSha256",Hash(S4Builder.ScenePath)},{"manifest",manifest},{"manifestSha256",Hash(manifest)},{"evidence",evidence},{"evidenceSha256",evidenceSha},{"buildScenes",JArray.FromObject(scenes)},{"dependencies",JArray.FromObject(dependencies.Concat(new[]{S4VehicleVisiblePartsCatalog.DamageShaderAsset}).Distinct(StringComparer.Ordinal).OrderBy(p=>p,StringComparer.Ordinal))},{"evidenceInputs",pinned},{"prefabs",prefabRows},{"status","manufactured inputs; runtime/game/T4 not verified"}};
            using var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write);using var writer=new StreamWriter(file);writer.Write(result.ToString(Newtonsoft.Json.Formatting.Indented));
            Debug.Log("S4_BUILD_CENSUS_CREATED scenes="+scenes.Length+" dependencies="+dependencies.Length);
        }
    }
}
