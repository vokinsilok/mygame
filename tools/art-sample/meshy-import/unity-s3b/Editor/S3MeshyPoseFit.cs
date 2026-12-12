using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DevGame.S1.Editor
{
    public static class S3MeshyPoseFit
    {
        const string Folder = "Assets/DevGame/S3/Content/Meshy/ak74m-v1/Generated/Prefabs/";
        [Serializable] sealed class Settings
        {
            public float armsRootRaise;
            public float[] rightWristCamera, leftWristCamera;
            public float[] rightElbowCamera, leftElbowCamera;
            public float[] rightHandEuler, leftHandEuler;
        }
        static Vector3 V(float[] v) => new Vector3(v[0], v[1], v[2]);
        public static void Run()
        {
            if (Path.GetFullPath(Application.dataPath + "/..") != "/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject") throw new InvalidOperationException("ISOLATED_PROJECT_REQUIRED");
            var settings = JsonUtility.FromJson<Settings>(File.ReadAllText("MESHY_FP_POSE.json"));
            var visual = PrefabUtility.LoadPrefabContents(Folder + "Visual.prefab");
            try
            {
                visual.transform.Find("GeometryPose").localRotation = Quaternion.Euler(0, -90, 0);
                PrefabUtility.SaveAsPrefabAsset(visual, Folder + "Visual.prefab");
            }
            finally { PrefabUtility.UnloadPrefabContents(visual); }
            var rifle = PrefabUtility.LoadPrefabContents(Folder + "RifleGameplay.prefab");
            try
            {
                var prior = rifle.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Meshy_FP_Arms_Static");
                UnityEngine.Object.DestroyImmediate(prior.gameObject);
                var arms = S3MeshyFpArmsBuilder.CreateForRifle(rifle.transform, new Vector3(0, -.155f, .408f), rifle.layer);
                arms.transform.localPosition += Vector3.up * settings.armsRootRaise;
                var mount = new Vector3(.22f, -.25f, .5f);
                Pose(arms.transform, rifle.transform, "r", V(settings.rightWristCamera) - mount, V(settings.rightElbowCamera) - mount, V(settings.rightHandEuler));
                Pose(arms.transform, rifle.transform, "l", V(settings.leftWristCamera) - mount, V(settings.leftElbowCamera) - mount, V(settings.leftHandEuler));
                var carrier = rifle.transform.Find("Meshy recoil carrier");
                if (carrier == null)
                {
                    carrier = new GameObject("Meshy recoil carrier").transform;
                    carrier.SetParent(rifle.transform, false);
                }
                var geometry = rifle.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Meshy weapon geometry");
                geometry.SetParent(carrier, false);
                arms.transform.SetParent(carrier, false);
                PrefabUtility.SaveAsPrefabAsset(rifle, Folder + "RifleGameplay.prefab");
            }
            finally { PrefabUtility.UnloadPrefabContents(rifle); }
            AssetDatabase.SaveAssets();
            S3MeshyFpPosePreview.Run();
        }
        static void Pose(Transform rig, Transform frame, string side, Vector3 targetLocal, Vector3 elbowLocal, Vector3 handEuler)
        {
            var bones = rig.GetComponentsInChildren<Transform>(true);
            var arm = bones.Single(t => t.name == "jnt_" + side + "_arm");
            var fore = bones.Single(t => t.name == "jnt_" + side + "_fore_arm");
            var hand = bones.Single(t => t.name == "jnt_" + side + "_hand");
            var handRotation = Quaternion.Euler(handEuler) * hand.rotation;
            var start = arm.position; var target = frame.TransformPoint(targetLocal);
            float upper = Vector3.Distance(start, fore.position), lower = Vector3.Distance(fore.position, hand.position);
            var direction = (target - start).normalized;
            float requested = Vector3.Distance(start, target), distance = Mathf.Clamp(requested, Mathf.Abs(upper - lower) + .0001f, upper + lower - .0001f);
            float along = (upper * upper - lower * lower + distance * distance) / (2 * distance);
            float height = Mathf.Sqrt(Mathf.Max(0, upper * upper - along * along));
            var bend = Vector3.ProjectOnPlane(frame.TransformPoint(elbowLocal) - start, direction).normalized;
            var elbow = start + direction * along + bend * height;
            arm.rotation = Quaternion.FromToRotation(fore.position - start, elbow - start) * arm.rotation;
            fore.rotation = Quaternion.FromToRotation(hand.position - fore.position, target - fore.position) * fore.rotation;
            hand.rotation = handRotation;
            Debug.Log("MESHY_ARM_POSE " + side + " target=" + targetLocal + " actual=" + frame.InverseTransformPoint(hand.position) + " reachRequested=" + requested + " max=" + (upper + lower));
        }
    }
}
