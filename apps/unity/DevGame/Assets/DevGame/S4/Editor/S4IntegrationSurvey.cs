using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

namespace DevGame.S4.Editor
{
    // Читает авторскую S3; не сохраняет сцену и не меняет игровые данные.
    public static class S4IntegrationSurvey
    {
        const string Scene = "Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
        const string Expected = "f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4";
        [Serializable] sealed class Row
        {
            public string hierarchy, type, mesh, globalId;
            public bool active, enabled, trigger, networkAncestor, rigidbodyAncestor, readable;
            public Vector3 position, boundsCenter, boundsSize, scale;
        }
        [Serializable] sealed class Report
        {
            public string purpose = "S4_READONLY_LEGACY_SUPPORT_SURVEY", sourceScene, sourceBefore, sourceAfter;
            public Row[] colliders;
            public string[] roots;
            public bool authoredSceneSaved, gameplayOrDatabaseRun;
        }
        static string Hash(string path)
        {
            using var f = File.OpenRead(path);
            using var s = SHA256.Create();
            return BitConverter.ToString(s.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        }
        static string Hierarchy(Transform t) => t.parent == null ? t.name : Hierarchy(t.parent) + "/" + t.name;
        [Serializable] sealed class RendererCoverage
        {
            public string sourceScene,sourceSha256;public int captureAttempts,meshes,texts;
            public string[] sourcePaths,capturedPaths,textPaths;public bool coverageExact,authorSceneSaved,gameplayOrDatabaseRun;
        }
        public static void RendererCoverageSurvey()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||Hash(Scene)!=Expected)throw new InvalidOperationException("S4_RENDERER_SURVEY_INPUT");
            for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("S4_RENDERER_SURVEY_DIRTY");
            var scene=EditorSceneManager.OpenScene(Scene,OpenSceneMode.Single);
            var all=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Renderer>(false)).Where(r=>r.enabled&&r.GetComponentInParent<NetworkObject>()==null&&r.GetComponentInParent<Rigidbody>()==null).ToArray();
            var meshes=all.Where(r=>r is SkinnedMeshRenderer sk&&sk.sharedMesh!=null||r is MeshRenderer&&r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh!=null).Select(r=>"visual/"+Hierarchy(r.transform)).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            var texts=all.Where(r=>r.GetComponent<TextMesh>()!=null).Select(r=>Hierarchy(r.transform)).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            var captured=new[]{"LegacyGround.prefab","LegacyStructures.prefab"}.SelectMany(n=>AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/S4/AuthoringInputs/world-v4/"+n).GetComponentsInChildren<Renderer>(true)).Where(r=>r.name.StartsWith("visual/",StringComparison.Ordinal)).Select(r=>r.name).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            var report=new RendererCoverage{sourceScene=Scene,sourceSha256=Expected,captureAttempts=all.Length,meshes=meshes.Length,texts=texts.Length,sourcePaths=meshes,capturedPaths=captured,textPaths=texts,coverageExact=meshes.SequenceEqual(captured),authorSceneSaved=false,gameplayOrDatabaseRun=false};
            string output=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../../work/s4-integration/renderer-coverage43.json"));using(var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write))using(var w=new StreamWriter(f))w.Write(JsonUtility.ToJson(report,true));
            if(Hash(Scene)!=Expected||!report.coverageExact)throw new InvalidOperationException("S4_RENDERER_COVERAGE_MISMATCH");Debug.Log("S4_RENDERER_COVERAGE_EXACT meshes="+meshes.Length+" texts="+texts.Length);
        }
        public static void VisiblePartsSurvey()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||Hash(Scene)!=Expected)throw new InvalidOperationException("S4_VISIBLE_SURVEY_INPUT");
            var rows=new Newtonsoft.Json.Linq.JArray();
            foreach(var model in DevGame.S1.S4VehicleSettings.Initial(Guid.Parse("627b1fae-7420-4177-9128-3ad5e7bab657")).Models)
            {
                string path="Assets/DevGame/S4/Content/ActorsVehicles/v5/Prefabs/Vehicles/"+model.Id+".prefab";var root=AssetDatabase.LoadAssetAtPath<GameObject>(path);var binding=DevGame.S1.S4VehicleVisiblePartsCatalog.Bind(root);
                if(binding.ModelId!=model.Id)throw new InvalidOperationException("S4_VISIBLE_SURVEY_MODEL");rows.Add(new Newtonsoft.Json.Linq.JObject{{"model",model.Id},{"renderers",binding.Renderers.Length},{"slots",binding.Slots.Length},{"prefabSha256",Hash(path)}});
            }
            var shader=DevGame.S1.S4VehicleVisiblePartsCatalog.RequireDamageShader();if(ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException("S4_VISIBLE_SURVEY_SHADER");
            string output=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../../work/s4-integration/vehicle-visible46-survey.json"));using(var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write))using(var w=new StreamWriter(f))w.Write(new Newtonsoft.Json.Linq.JObject{{"models",rows},{"shader",AssetDatabase.GetAssetPath(shader)},{"shaderSha256",Hash(AssetDatabase.GetAssetPath(shader))},{"status","exact binding and shader import checked; actual renderer/game not verified"}}.ToString());Debug.Log("S4_VISIBLE_PARTS_SURVEY_EXACT9");
        }
        public static void SceneSaveLifecycle58()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||Hash(Scene)!=Expected)throw new InvalidOperationException("S4_LIFECYCLE_SURVEY_INPUT");
            for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("S4_LIFECYCLE_DIRTY");
            const string folder="Assets/DevGame/S4/EditorDiagnostics/save-lifecycle058";if(Directory.Exists(folder))throw new InvalidOperationException("S4_LIFECYCLE_EXISTS");Directory.CreateDirectory(folder);AssetDatabase.Refresh();
            var rows=new Newtonsoft.Json.Linq.JArray();var entry=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);EditorSceneManager.SaveScene(entry,folder+"/target.unity");
            var scratch=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);EditorSceneManager.SaveScene(scratch,folder+"/scratch.unity");
            var derivative=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);EditorSceneManager.SaveScene(derivative,folder+"/source.unity");string before=Hash(folder+"/source.unity");string guid=AssetDatabase.AssetPathToGUID(folder+"/target.unity");
            rows.Add(new Newtonsoft.Json.Linq.JObject{{"phase","initial"},{"setActive1",SceneManager.SetActiveScene(derivative)},{"setActive2",SceneManager.SetActiveScene(derivative)},{"derivativeLoaded",derivative.isLoaded},{"activeMatches",SceneManager.GetActiveScene().handle==derivative.handle}});
            bool closed=EditorSceneManager.CloseScene(entry,true);rows.Add(new Newtonsoft.Json.Linq.JObject{{"phase","afterClose"},{"closedEntry",closed},{"derivativeValid",derivative.IsValid()},{"derivativeLoaded",derivative.isLoaded},{"setActive",SceneManager.SetActiveScene(derivative)},{"activeMatches",SceneManager.GetActiveScene().handle==derivative.handle},{"sourcePath",derivative.path}});
            bool saved=EditorSceneManager.SaveScene(derivative,folder+"/target.unity",false);rows.Add(new Newtonsoft.Json.Linq.JObject{{"phase","saveAs"},{"saved",saved},{"targetGuidPreserved",guid==AssetDatabase.AssetPathToGUID(folder+"/target.unity")},{"ownDummySourceUnchanged",before==Hash(folder+"/source.unity")},{"authorUnchanged",Hash(Scene)==Expected}});
            string output=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../../work/s4-integration/scene-lifecycle58.json"));using(var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write))using(var w=new StreamWriter(f))w.Write(rows.ToString());
            if(!saved||Hash(Scene)!=Expected)throw new InvalidOperationException("S4_LIFECYCLE_SAVE_FAILED");Debug.Log("S4_LIFECYCLE_DUMMY_SAVE_PROVED");
        }
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("S4_SURVEY_EDITOR_ONLY");
            string before = Hash(Scene);
            if (before != Expected) throw new InvalidOperationException("S4_SURVEY_AUTHOR_SCENE_CHANGED");
            for (int i=0; i<SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("S4_SURVEY_UNSAVED_SCENE");
            var scene = EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            var all = roots.SelectMany(r => r.GetComponentsInChildren<Collider>(true)).ToArray();
            if (all.Length > 20000) throw new InvalidOperationException("S4_SURVEY_COLLIDER_BOUND");
            var rows = all.Select(c => {
                var mesh = c is MeshCollider mc ? mc.sharedMesh :
                    c.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                return new Row { hierarchy=Hierarchy(c.transform), type=c.GetType().Name,
                    globalId=GlobalObjectId.GetGlobalObjectIdSlow(c).ToString(),
                    active=c.gameObject.activeInHierarchy, enabled=c.enabled, trigger=c.isTrigger,
                    networkAncestor=c.GetComponentInParent<NetworkObject>()!=null,
                    rigidbodyAncestor=c.attachedRigidbody!=null, readable=mesh!=null&&mesh.isReadable,
                    mesh=mesh==null?"":AssetDatabase.GetAssetPath(mesh), position=c.transform.position,
                    scale=c.transform.lossyScale, boundsCenter=c.bounds.center, boundsSize=c.bounds.size };
            }).OrderBy(r=>r.hierarchy,StringComparer.Ordinal).ToArray();
            string after = Hash(Scene);
            if (after != before) throw new InvalidOperationException("S4_SURVEY_AUTHOR_SCENE_WRITE");
            var report = new Report { sourceScene=Scene, sourceBefore=before, sourceAfter=after,
                colliders=rows, roots=roots.Select(r=>r.name).ToArray(), authoredSceneSaved=false, gameplayOrDatabaseRun=false };
            string output=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../../work/s4-integration/legacy-support-survey.json"));
            using (var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write))
            using (var w=new StreamWriter(f)) w.Write(JsonUtility.ToJson(report,true));
            Debug.Log("S4_LEGACY_READONLY_SURVEY_COMPLETE colliders="+rows.Length);
        }
    }
}
