using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    public static class S5FistsPreview87
    {
        public static void Render()
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
            string output = Path.Combine(repo, "work/s5-completion/fists-presentation87/preview-r3");
            if (Directory.Exists(output)) throw new InvalidOperationException("S5_FISTS_PREVIEW_CREATE_ONLY");
            Directory.CreateDirectory(output);
            var scene = EditorSceneManager.NewPreviewScene();
            RenderTexture texture = null;
            var frames = new JArray();
            try
            {
                var cameraObject = new GameObject("Isolated fists preview camera");
                SceneManager.MoveGameObjectToScene(cameraObject, scene);
                var camera = cameraObject.AddComponent<Camera>(); camera.scene = scene;
                camera.fieldOfView = 75; camera.nearClipPlane = .025f; camera.farClipPlane = 5;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.16f, .19f, .22f);
                camera.cullingMask = 1 << 30;
                texture = new RenderTexture(1600, 900, 24); texture.Create(); camera.targetTexture = texture;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/S3/Content/Approved/M700Gameplay.prefab");
                if (prefab == null) throw new InvalidOperationException("S5_FISTS_EXISTING_RIG_REQUIRED");
                var rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                foreach (var node in rig.GetComponentsInChildren<Transform>(true))
                {
                    node.gameObject.layer = 30;
                    if (node.name == "WeaponRoot") node.gameObject.SetActive(false);
                }
                var lightObject = new GameObject("Isolated preview key light");
                SceneManager.MoveGameObjectToScene(lightObject, scene);
                lightObject.transform.rotation = Quaternion.Euler(35, -25, 0);
                var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 2;
                var fillObject = new GameObject("Isolated preview fill light");
                SceneManager.MoveGameObjectToScene(fillObject, scene);
                fillObject.transform.rotation = Quaternion.Euler(25, 145, 0);
                var fill = fillObject.AddComponent<Light>(); fill.type = LightType.Directional; fill.intensity = 1;
                var arms = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.name.StartsWith("FP_L_Sleeve_Glove", StringComparison.Ordinal) || r.name.StartsWith("FP_R_Sleeve_Glove", StringComparison.Ordinal)).ToArray();
                if (arms.Length != 2) throw new InvalidOperationException("S5_FISTS_ARM_RENDERERS_REQUIRED");
                foreach (var renderer in rig.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                var baked = arms.Select(skin => {
                    var node = new GameObject("Preview CPU skin " + skin.name); node.layer = 30; node.transform.SetParent(skin.transform, false);
                    var mesh = new Mesh(); node.AddComponent<MeshFilter>().sharedMesh = mesh; node.AddComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
                    return (skin, mesh);
                }).ToArray();
                File.WriteAllText(Path.Combine(output,"DIAGNOSTICS.json"),JArray.FromObject(arms.Select(a => new {name=a.name, bones=a.bones.Length, meshVertices=a.sharedMesh.vertexCount})).ToString());
                var driver = new S5MeleePoseDriver(camera.transform, rig.transform, true);
                foreach (var frame in new[] { ("guard", -1f, false), ("right-contact", .165f, false), ("right-return", .38f, false), ("left-contact", .165f, true) })
                {
                    driver.Sample(frame.Item2, frame.Item3);
                    foreach (var pair in baked) pair.skin.BakeMesh(pair.mesh);
                    camera.Render();
                    var previous = RenderTexture.active; RenderTexture.active = texture;
                    var pixels = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
                    try
                    {
                        pixels.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0); pixels.Apply();
                        string file = Path.Combine(output, frame.Item1 + ".png"); File.WriteAllBytes(file, pixels.EncodeToPNG());
                        frames.Add(new JObject { ["name"] = frame.Item1, ["elapsed"] = frame.Item2, ["leftStrike"] = frame.Item3,
                            ["sha256"] = Hash(file), ["hands"] = JArray.FromObject(rig.GetComponentsInChildren<Transform>(true).Where(t => t.name == "jnt_l_hand" || t.name == "jnt_r_hand").Select(t => new { name = t.name, position = new { x = t.position.x, y = t.position.y, z = t.position.z } })) });
                    }
                    finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(pixels); }
                }
                if (frames.Select(f => (string)f["sha256"]).Distinct().Count() < 3) throw new InvalidOperationException("S5_FISTS_RENDER_VARIATION_REQUIRED");
                var result = new JObject { ["scope"] = "ISOLATED_EDITOR_POSE_RENDER_NOT_ACTIVE_WEAPON_OR_NETWORK_GAME", ["frames"] = frames,
                    ["sourceRigChanged"] = false, ["authorSceneChanged"] = false, ["networkOrDatabaseStarted"] = false, ["visualReviewRequired"] = true, ["editorCpuSkinBake"] = true };
                File.WriteAllText(Path.Combine(output, "RESULT.json"), result.ToString());
                Debug.Log("S5_FISTS_PREVIEW87_RENDERED_REVIEW_REQUIRED");
            }
            finally
            {
                if (texture != null) { texture.Release(); UnityEngine.Object.DestroyImmediate(texture); }
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
        static string Hash(string path)
        {
            using (var algorithm = SHA256.Create()) using (var input = File.OpenRead(path))
                return BitConverter.ToString(algorithm.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
        }
    }
}
