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
