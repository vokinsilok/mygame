using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

namespace DevGame.S1.Editor
{
    public static class S3MeshySceneContractAudit
    {
        const string Author = "Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity";
        const string Candidate = "Assets/DevGame/S3/Scenes/S3_Meshy.unity";
        [Serializable] sealed class Snapshot
        {
            public string scene, playerPrefab, playerPrefabSHA, gunPrefab, m700Prefab;
            public string[] anchors, colliders, networkObjects;
        }
        [Serializable] sealed class Report
        {
            public string createdUtc, scope = "Editor scene contract comparison; not runtime or performance proof";
            public bool physicsUnchanged, anchorsUnchanged, playerPrefabUnchanged, networkObjectsUnchanged, m700Unchanged, authorSceneUnchanged, passed;
            public Snapshot before, after;
        }
        [Serializable] sealed class Shape
        {
            public string path, type, physicsMaterial, mesh, terrain;
            public bool enabled, trigger, convex;
            public int layer, cookingOptions, direction;
            public Vector3 position, scale, center, size;
            public Quaternion rotation;
            public float radius, height, contactOffset;
        }
        static string Hash(string path)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }
        static string PathOf(Transform node)
        {
            if (node == null) return "<null>";
            string value = node.name;
            while (node.parent != null) { node = node.parent; value = node.name + "/" + value; }
            return value;
        }
        static string Asset(UnityEngine.Object value) => value == null ? "" : GlobalObjectId.GetGlobalObjectIdSlow(value).ToString();
        static string Anchor(Transform node) => node == null ? "<null>" : PathOf(node) + ":" + JsonUtility.ToJson(new Shape { position = node.position, rotation = node.rotation, scale = node.lossyScale });
        static Snapshot Read(string path)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            var game = roots.SelectMany(r => r.GetComponentsInChildren<S1Game>(true)).Single();
            var rows = roots.SelectMany(r => r.GetComponentsInChildren<Collider>(true)).Select(c =>
            {
                var shape = new Shape { path = PathOf(c.transform), type = c.GetType().FullName,
                    enabled = c.enabled, trigger = c.isTrigger, layer = c.gameObject.layer,
                    position = c.transform.position, rotation = c.transform.rotation, scale = c.transform.lossyScale,
                    contactOffset = c.contactOffset, physicsMaterial = Asset(c.sharedMaterial) };
                if (c is BoxCollider box) { shape.center = box.center; shape.size = box.size; }
                if (c is SphereCollider sphere) { shape.center = sphere.center; shape.radius = sphere.radius; }
                if (c is CapsuleCollider capsule) { shape.center = capsule.center; shape.radius = capsule.radius; shape.height = capsule.height; shape.direction = capsule.direction; }
                if (c is MeshCollider mesh) { shape.mesh = Asset(mesh.sharedMesh); shape.convex = mesh.convex; shape.cookingOptions = (int)mesh.cookingOptions; }
                if (c is TerrainCollider terrain) shape.terrain = Asset(terrain.terrainData);
                return JsonUtility.ToJson(shape);
            }).OrderBy(v => v, StringComparer.Ordinal).ToArray();
            return new Snapshot { scene = path, playerPrefab = Asset(game.playerPrefab), playerPrefabSHA = Hash(AssetDatabase.GetAssetPath(game.playerPrefab)),
                gunPrefab = AssetDatabase.GetAssetPath(game.gunPrefab), m700Prefab = Asset(game.m700Prefab),
                anchors = new[] { Anchor(game.trader), Anchor(game.stash), Anchor(game.artifact), Anchor(game.mutantSpawn), Anchor(game.spawnA), Anchor(game.spawnB) },
                colliders = rows, networkObjects = roots.SelectMany(r => r.GetComponentsInChildren<NetworkObject>(true))
                    .Select(n => PathOf(n.transform) + ":" + EditorJsonUtility.ToJson(n)).OrderBy(v => v, StringComparer.Ordinal).ToArray() };
        }
        public static void Run(){RunPair(Author,Candidate,"MeshyPreviewEvidence/SCENE_CONTRACT.json");}
        public static void RunS3B(){RunPair("Assets/DevGame/S3/Scenes/S3_Meshy.unity","Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity","MeshyPreviewEvidence/S3B/SCENE_CONTRACT.json");}
        static void RunPair(string author,string candidate,string reportPath)
        {
            string root = System.IO.Path.GetFullPath(Application.dataPath + "/..");
            if (root != "/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject" || !File.Exists("MESHY_ISOLATED_PREVIEW.json")) throw new InvalidOperationException("ISOLATED_PROJECT_REQUIRED");
            string beforeHash = Hash(author), afterHash = Hash(candidate);
            var before = Read(author); var after = Read(candidate);
            var report = new Report { createdUtc = DateTime.UtcNow.ToString("O"), before = before, after = after,
                physicsUnchanged = before.colliders.SequenceEqual(after.colliders), anchorsUnchanged = before.anchors.SequenceEqual(after.anchors),
                playerPrefabUnchanged = before.playerPrefab == after.playerPrefab && before.playerPrefabSHA == after.playerPrefabSHA,
                networkObjectsUnchanged = before.networkObjects.SequenceEqual(after.networkObjects), m700Unchanged = before.m700Prefab == after.m700Prefab,
                authorSceneUnchanged = Hash(author) == beforeHash && Hash(candidate) == afterHash };
            report.passed = report.physicsUnchanged && report.anchorsUnchanged && report.playerPrefabUnchanged && report.networkObjectsUnchanged && report.m700Unchanged && report.authorSceneUnchanged;
            Directory.CreateDirectory("MeshyPreviewEvidence");
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true) + "\n");
            Debug.Log("MESHY_SCENE_CONTRACT passed=" + report.passed + " colliders=" + before.colliders.Length + "/" + after.colliders.Length + " anchors=" + report.anchorsUnchanged + " player=" + report.playerPrefabUnchanged);
            if (!report.passed) throw new InvalidOperationException("MESHY_SCENE_CONTRACT_DIFFERENCE");
        }
    }
}
