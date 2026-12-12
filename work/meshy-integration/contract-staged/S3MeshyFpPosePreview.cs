using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    public static class S3MeshyFpPosePreview
    {
        public static void Run()
        {
            if (Path.GetFullPath(Application.dataPath + "/..") != "/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject") throw new InvalidOperationException("ISOLATED_PROJECT_REQUIRED");
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) throw new InvalidOperationException("GRAPHICS_REQUIRED");
            var scene = EditorSceneManager.NewPreviewScene();
            RenderTexture target = null; Texture2D pixels = null; var previous = RenderTexture.active;
            try
            {
                var go = new GameObject("FP pose preview camera"); SceneManager.MoveGameObjectToScene(go, scene);
                var camera = go.AddComponent<Camera>(); camera.scene = scene; camera.nearClipPlane = .1f; camera.farClipPlane = 20;
                camera.fieldOfView = 60; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.22f, .25f, .27f);
                camera.allowHDR = false; camera.allowMSAA = true;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/S3/Content/Meshy/ak74m-v1/Generated/Prefabs/RifleGameplay.prefab");
                var rifle = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                rifle.transform.SetParent(camera.transform, false); rifle.transform.localPosition = new Vector3(.22f, -.25f, .5f);
                rifle.transform.localRotation = Quaternion.identity;
                for (int i = 0; i < 3; i++)
                {
                    var lightObject = new GameObject("FP inspection light " + i); SceneManager.MoveGameObjectToScene(lightObject, scene);
                    var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional;
                    light.intensity = i == 0 ? 1.5f : .7f; light.shadows = LightShadows.None;
                    light.transform.rotation = Quaternion.Euler(i == 0 ? new Vector3(35, -25, 0) : i == 1 ? new Vector3(10, 120, 0) : new Vector3(0, 180, 0));
                }
                target = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; target.Create();
                camera.targetTexture = target; camera.aspect = 1600f / 900;
                camera.Render(); RenderTexture.active = target;
                pixels = new Texture2D(1600, 900, TextureFormat.RGBA32, false); pixels.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); pixels.Apply();
                Directory.CreateDirectory("MeshyPreviewEvidence");
                File.WriteAllBytes("MeshyPreviewEvidence/FP_EDITOR_POSE.png", pixels.EncodeToPNG());
                File.WriteAllText("MeshyPreviewEvidence/FP_EDITOR_POSE.txt", "Editor-only pose inspection. No running game, network, UI or runtime animation proof. FOV60, near0.1, camera-local Rifle mount(.22,-.25,.5).\n");
                Debug.Log("MESHY_FP_EDITOR_POSE_WRITTEN_NOT_GAME");
            }
            finally
            {
                RenderTexture.active = previous;
                if (target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
                if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
