using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.S1.Editor
{
    public static class S3ApprovedSliceBuild
    {
        public static void BuildMac()
        {
            S3ApprovedEnvironmentPolish.Apply();
            S3ApprovedItemImporter.Apply();
            S3ApprovedFpActions.Apply();
            var scene = EditorSceneManager.OpenScene(S3ApprovedVisualBuilder.ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new InvalidOperationException("S3_APPROVED_VIS_SCENE_MISSING");
            // Consumed-item and gear prototypes remain staged until their grip
            // and body fit have been viewed; the M700 uses the approved rig.
            Debug.Log("S3_APPROVED_SLICE_VISUAL_SOURCE_READY environment=v5 items=v2 fp=actions-v1");
            S3Builder.BuildMacClient();
        }
    }
}
