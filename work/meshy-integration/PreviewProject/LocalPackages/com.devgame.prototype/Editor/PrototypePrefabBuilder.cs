using System;
using DevGame.Prototype.Core;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace DevGame.Prototype.Editor
{
    public static class PrototypePrefabBuilder
    {
        public static void EnsurePrefabs(string assetFolder, out GameObject avatar, out GameObject world)
        {
            if (string.IsNullOrEmpty(assetFolder) || !assetFolder.StartsWith("Assets/", StringComparison.Ordinal) ||
                assetFolder.Contains("..") || assetFolder.Contains("\\")) throw new ArgumentException("PROTO_ASSET_FOLDER_INVALID");
            EnsureFolder(assetFolder);
            string avatarPath = assetFolder + "/PrototypeAvatar.prefab";
            string worldPath = assetFolder + "/PrototypeWorldState.prefab";
            avatar = AssetDatabase.LoadAssetAtPath<GameObject>(avatarPath);
            world = AssetDatabase.LoadAssetAtPath<GameObject>(worldPath);
            if (avatar == null)
            {
                var root = new GameObject("PrototypeAvatar");
                try
                {
                    var controller = root.AddComponent<CharacterController>();
                    controller.height = 1.8f;
                    controller.radius = 0.35f;
                    controller.center = Vector3.up * 0.9f;
                    controller.skinWidth = 0.03f;
                    controller.stepOffset = 0.35f;
                    root.AddComponent<NetworkObject>();
                    root.AddComponent<PrototypeAvatar>();
                    GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    body.name = "TechnicalBody";
                    UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
                    body.transform.SetParent(root.transform, false);
                    body.transform.localPosition = Vector3.up * 0.9f;
                    body.transform.localScale = new Vector3(0.65f, 0.9f, 0.65f);
                    avatar = PrefabUtility.SaveAsPrefabAsset(root, avatarPath);
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            if (world == null)
            {
                var root = new GameObject("PrototypeWorldState");
                try
                {
                    root.AddComponent<NetworkObject>();
                    root.AddComponent<PrototypeWorldState>();
                    world = PrefabUtility.SaveAsPrefabAsset(root, worldPath);
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            if (avatar == null || avatar.GetComponent<NetworkObject>() == null || avatar.GetComponent<PrototypeAvatar>() == null ||
                world == null || world.GetComponent<NetworkObject>() == null || world.GetComponent<PrototypeWorldState>() == null)
                throw new InvalidOperationException("PROTO_EXISTING_PREFAB_INVALID");
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(avatarPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(worldPath, ImportAssetOptions.ForceUpdate);
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            int separator = folder.LastIndexOf('/');
            string parent = folder.Substring(0, separator);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folder.Substring(separator + 1));
        }
    }
}
