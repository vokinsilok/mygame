using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.VisualSlice.EditorTools
{
    public static class VisualSlicePreview
    {
        public static void Capture()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("VIS_PREVIEW_EDIT_MODE_REQUIRED");
            Scene sample = EditorSceneManager.OpenScene(VisualSliceBuilder.ScenePath, OpenSceneMode.Single);
            Scene terrainScene = EditorSceneManager.OpenScene("Assets/Extensions/Zone/Blockout/Generated/Scenes/Chunk_x27_z2.unity", OpenSceneMode.Additive);
            var cameraObject = new GameObject("Temporary preview camera");
            Camera camera = cameraObject.AddComponent<Camera>(); camera.fieldOfView = 65;
            camera.nearClipPlane = .1f; camera.farClipPlane = 1500;
            var texture = new RenderTexture(1600, 900, 24);
            camera.targetTexture = texture;
            string output = Path.GetFullPath("../../../work/visual-slice-unity");
            Directory.CreateDirectory(output);
            try
            {
                MeshCollider terrain = terrainScene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshCollider>()).Single(c => c.name == "Рельеф 500 × 500 м");
                foreach (TextMesh label in terrainScene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TextMesh>())) label.GetComponent<Renderer>().enabled = false;
                UnityEngine.Object.FindFirstObjectByType<VisualSliceBlockoutFinish>()?.Apply(terrainScene);
                Vector3 eye = new Vector3(780, 0, -1380); eye.y = Height(terrain, eye) + 1.6f;
                camera.transform.position = eye;
                camera.transform.rotation = Quaternion.Euler(-2, 0, 0);
                Save(camera, texture, output + "/editor-eye-level-v4.png");
                Vector3 street = new Vector3(780, 0, -1362); street.y = Height(terrain, street) + 1.6f;
                camera.transform.position = street; camera.transform.rotation = Quaternion.Euler(5, 180, 0);
                Save(camera, texture, output + "/editor-street-v4.png");
                camera.transform.position = new Vector3(818, eye.y + 35, -1416);
                camera.transform.LookAt(new Vector3(780, eye.y, -1374));
                Save(camera, texture, output + "/editor-overview-v4.png");
                var models = new GameObject[2];
                try
                {
                    for (int i = 0; i < 2; i++)
                    {
                        string variant = i == 0 ? "VisualMale" : "VisualFemale";
                        models[i] = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VisualSliceBuilder.Root + "/Prefabs/" + variant + ".prefab"));
                        Vector3 position = eye + new Vector3(i == 0 ? -1.1f : 1.1f, 0, 4);
                        position.y = Height(terrain, position);
                        models[i].transform.SetPositionAndRotation(position, Quaternion.Euler(0, 180, 0));
                        Animator animator = models[i].GetComponentInChildren<Animator>();
                        if (animator != null && animator.runtimeAnimatorController != null)
                            animator.runtimeAnimatorController.animationClips.First().SampleAnimation(animator.gameObject, 0);
                    }
                    camera.transform.position = eye; camera.transform.rotation = Quaternion.Euler(4, 0, 0);
                    Save(camera, texture, output + "/editor-characters-v4.png");
                }
                finally { foreach (GameObject model in models) if (model != null) UnityEngine.Object.DestroyImmediate(model); }
            }
            finally
            {
                camera.targetTexture = null; UnityEngine.Object.DestroyImmediate(cameraObject);
                texture.Release(); UnityEngine.Object.DestroyImmediate(texture);
                EditorSceneManager.CloseScene(terrainScene, true);
            }
            Debug.Log("VIS_EDITOR_PREVIEWS_CAPTURED");
        }
        private static float Height(MeshCollider terrain, Vector3 point)
        {
            if (!terrain.Raycast(new Ray(new Vector3(point.x, 2000, point.z), Vector3.down), out RaycastHit hit, 4000)) throw new InvalidOperationException("VIS_PREVIEW_TERRAIN_MISSING");
            return hit.point.y;
        }
        private static void Save(Camera camera, RenderTexture texture, string path)
        {
            bool previousAsync = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            try { camera.Render(); } finally { ShaderUtil.allowAsyncCompilation = previousAsync; }
            RenderTexture previous = RenderTexture.active; RenderTexture.active = texture;
            var pixels = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
            try { pixels.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0); pixels.Apply(); File.WriteAllBytes(path, pixels.EncodeToPNG()); }
            finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(pixels); }
        }
    }
}
