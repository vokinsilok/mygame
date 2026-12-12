using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S4.Editor
{
    // Адресная проверка API после двух реальных Editor отказов; никаких authored open/save.
    public static class S4EditorPhysicsCapability77
    {
        public static void Probe()
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
            string output = Path.Combine(repo, "work/s4-integration/editor-physics-probe77/PROOF.json");
            if (File.Exists(output)) throw new IOException("S4_PHYSICS_CAPABILITY_CREATE_ONLY");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var scene = EditorSceneManager.NewPreviewScene();
            var result = new JObject { ["purpose"] = "editor-api-capability-only-not-game-pass", ["sceneValid"] = scene.IsValid(), ["preview"] = EditorSceneManager.IsPreviewScene(scene) };
            try
            {
                var physics = scene.GetPhysicsScene();
                result["physicsValid"] = physics.IsValid();
                result["separatePhysics"] = physics != Physics.defaultPhysicsScene;
                var center = new Vector3(100000, 100000, 100000);
                var cube = new GameObject("Temporary editor capability collider");
                SceneManager.MoveGameObjectToScene(cube, scene);
                cube.transform.position = center;
                cube.AddComponent<BoxCollider>().size = Vector3.one * 2;
                Physics.SyncTransforms();
                result["previewRayHit"] = physics.Raycast(center + Vector3.up * 3, Vector3.down, out _, 5, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                result["defaultRayHit"] = Physics.defaultPhysicsScene.Raycast(center + Vector3.up * 3, Vector3.down, out _, 5, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                result["isolatedQueriesConfirmed"] = (bool)result["physicsValid"] && (bool)result["separatePhysics"] && (bool)result["previewRayHit"] && !(bool)result["defaultRayHit"];
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                result["previewClosed"] = !scene.IsValid() || !scene.isLoaded;
                using var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write);
                using var writer = new StreamWriter(file);
                writer.WriteLine(result.ToString());
            }
            Debug.Log("S4_PHYSICS_CAPABILITY_RECORDED");
        }
    }
}
