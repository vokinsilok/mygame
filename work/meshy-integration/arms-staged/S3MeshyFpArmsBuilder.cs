using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace DevGame.S1.Editor
{
    // Только Editor: перенос исходного статического хвата, без оружия и actions M700.
    public static class S3MeshyFpArmsBuilder
    {
        public const string SourcePrefab = "Packages/com.devgame.realism-sample/Ready/Prefabs/FirstPerson.prefab";
        const string SourcePrefabSha = "27d2cc611cd7cd992678ec9fa5bd748089b68ab87a4464151f711ca17248961a";
        const string SourceModel = "Packages/com.devgame.realism-sample/Content/first-person/realism-fp-v4.fbx";
        const string SourceModelSha = "acb7d78a7b23f508d18df66ba7546d932d3f465fa02a973c36cb1941a244eb3d";
        static readonly Vector3 SourceWeaponAnchor = new Vector3(.16f, -.17f, .42f);
        static readonly string[] SkinNames = { "FP_L_Sleeve_Glove_LOD0", "FP_R_Sleeve_Glove_LOD0" };

        // Offset относится к camera-mounted RifleGameplay, а не к geometry Y90.
        // Это начальная примерка: AK pivot ещё не является подтверждённым grip socket.
        public static Vector3 RifleLocalOffset(Vector3 akHeldPosition) => akHeldPosition - SourceWeaponAnchor;

        public static GameObject CreateForRifle(Transform rifleRoot, Vector3 akHeldPosition, int layer = 30)
        {
            if (rifleRoot == null || !rifleRoot.gameObject.scene.IsValid()) throw new ArgumentException("MESHY_FP_ARMS_RIFLE_ROOT", nameof(rifleRoot));
            var root = CreateStaticArms(layer);
            try
            {
                if (root.scene != rifleRoot.gameObject.scene)
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, rifleRoot.gameObject.scene);
                root.transform.SetParent(rifleRoot, false);
                root.transform.localPosition = RifleLocalOffset(akHeldPosition);
                return root;
            }
            catch { UnityEngine.Object.DestroyImmediate(root); throw; }
        }

        public static GameObject SaveNewStaticArmsPrefab(string assetPath, int layer = 30)
        {
            if (string.IsNullOrEmpty(assetPath) || !assetPath.StartsWith("Assets/", StringComparison.Ordinal) ||
                !assetPath.EndsWith(".prefab", StringComparison.Ordinal) || assetPath.Contains("..") || assetPath.Contains('\\'))
                throw new ArgumentException("MESHY_FP_ARMS_OUTPUT_PATH", nameof(assetPath));
            if (File.Exists(assetPath) || AssetDatabase.LoadMainAssetAtPath(assetPath) != null)
                throw new IOException("MESHY_FP_ARMS_OUTPUT_EXISTS " + assetPath);
            string folder = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder))
                throw new DirectoryNotFoundException("MESHY_FP_ARMS_OUTPUT_FOLDER " + folder);
            var root = CreateStaticArms(layer);
            try
            {
                var saved = PrefabUtility.SaveAsPrefabAsset(root, assetPath);
                if (saved == null) throw new IOException("MESHY_FP_ARMS_SAVE_FAILED " + assetPath);
                return saved;
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        // Чтение prefab-asset без Instantiate/LoadPrefabContents исходного M700.
        // Создаются только Transform и два SkinnedMeshRenderer из явного whitelist.
        public static GameObject CreateStaticArms(int layer = 30)
        {
            if (layer < 0 || layer > 31) throw new ArgumentOutOfRangeException(nameof(layer));
            RequireHash(SourcePrefab, SourcePrefabSha); RequireHash(SourceModel, SourceModelSha);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefab);
            if (source == null) throw new InvalidOperationException("MESHY_FP_ARMS_SOURCE_MISSING");
            var basis = source.transform.Find("FirstPerson");
            var rig = basis != null ? basis.Find("FP_ArmsRig") : null;
            if (basis == null || rig == null || source.transform.childCount != 1 ||
                source.transform.localPosition != Vector3.zero || Quaternion.Angle(source.transform.localRotation, Quaternion.identity) > .001f ||
                source.transform.localScale != Vector3.one)
                throw new InvalidOperationException("MESHY_FP_ARMS_SOURCE_BASIS_CHANGED");
            foreach (var node in rig.GetComponentsInChildren<Transform>(true))
                if (node.GetComponents<Component>().Any(component => !(component is Transform)))
                    throw new InvalidOperationException("MESHY_FP_ARMS_RIG_COMPONENT " + node.name);
            var skins = SkinNames.Select(name =>
            {
                var node = basis.Find(name);
                var skin = node != null ? node.GetComponent<SkinnedMeshRenderer>() : null;
                if (node == null || node.childCount != 0 || skin == null || skin.sharedMesh == null ||
                    node.GetComponents<Component>().Any(component => !(component is Transform) && !(component is SkinnedMeshRenderer)) ||
                    skin.bones.Length != 48 || skin.sharedMesh.bindposes.Length != 48 ||
                    skin.rootBone == null || !skin.rootBone.IsChildOf(rig) || skin.sharedMaterials.Length != 4 || skin.sharedMaterials.Any(material => material == null) ||
                    skin.bones.Any(bone => bone == null || !bone.IsChildOf(rig)))
                    throw new InvalidOperationException("MESHY_FP_ARMS_SKIN_CHANGED " + name);
                return skin;
            }).ToArray();

            var root = new GameObject("Meshy_FP_Arms_Static") { layer = layer };
            try
            {
                var map = new Dictionary<Transform, Transform>();
                var newBasis = CopyTransform(basis, root.transform, map, layer);
                CopyRig(rig, newBasis, map, layer);
                foreach (var skin in skins)
                {
                    var target = CopyTransform(skin.transform, newBasis, map, layer).gameObject.AddComponent<SkinnedMeshRenderer>();
                    target.sharedMesh = skin.sharedMesh;
                    target.sharedMaterials = skin.sharedMaterials;
                    target.bones = skin.bones.Select(bone => map[bone]).ToArray();
                    target.rootBone = map[skin.rootBone];
                    target.localBounds = skin.localBounds;
                    target.quality = skin.quality;
                    target.updateWhenOffscreen = skin.updateWhenOffscreen;
                    target.skinnedMotionVectors = skin.skinnedMotionVectors;
                    target.shadowCastingMode = skin.shadowCastingMode;
                    target.receiveShadows = skin.receiveShadows;
                    target.lightProbeUsage = skin.lightProbeUsage;
                    target.reflectionProbeUsage = skin.reflectionProbeUsage;
                    target.motionVectorGenerationMode = skin.motionVectorGenerationMode;
                    target.allowOcclusionWhenDynamic = skin.allowOcclusionWhenDynamic;
                    target.enabled = skin.enabled;
                    if (skin.probeAnchor != null)
                    {
                        if (!map.TryGetValue(skin.probeAnchor, out var anchor))
                            throw new InvalidOperationException("MESHY_FP_ARMS_EXTERNAL_PROBE_ANCHOR");
                        target.probeAnchor = anchor;
                    }
                    for (int i = 0; i < skin.sharedMesh.blendShapeCount; i++) target.SetBlendShapeWeight(i, skin.GetBlendShapeWeight(i));
                }
                return root;
            }
            catch { UnityEngine.Object.DestroyImmediate(root); throw; }
        }

        static Transform CopyTransform(Transform source, Transform parent, Dictionary<Transform, Transform> map, int layer)
        {
            var target = new GameObject(source.name) { layer = layer }.transform;
            target.SetParent(parent, false);
            target.localPosition = source.localPosition;
            target.localRotation = source.localRotation;
            target.localScale = source.localScale;
            target.gameObject.SetActive(source.gameObject.activeSelf);
            map.Add(source, target);
            return target;
        }

        static void CopyRig(Transform source, Transform parent, Dictionary<Transform, Transform> map, int layer)
        {
            var target = CopyTransform(source, parent, map, layer);
            foreach (Transform child in source) CopyRig(child, target, map, layer);
        }

        static void RequireHash(string assetPath, string expected)
        {
            string physicalPath = Path.GetFullPath(assetPath);
            if (assetPath.StartsWith("Packages/", StringComparison.Ordinal))
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(assetPath);
                if (package == null) throw new FileNotFoundException("MESHY_FP_ARMS_PACKAGE_MISSING", assetPath);
                string prefix = "Packages/" + package.name + "/";
                if (!assetPath.StartsWith(prefix, StringComparison.Ordinal)) throw new InvalidOperationException("MESHY_FP_ARMS_PACKAGE_PATH");
                physicalPath = Path.Combine(package.resolvedPath, assetPath.Substring(prefix.Length));
            }
            using var sha = SHA256.Create();
            string actual = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(physicalPath))).Replace("-", "").ToLowerInvariant();
            if (!string.Equals(actual, expected, StringComparison.Ordinal)) throw new InvalidOperationException("MESHY_FP_ARMS_SOURCE_HASH_CHANGED " + assetPath);
        }
    }
}
