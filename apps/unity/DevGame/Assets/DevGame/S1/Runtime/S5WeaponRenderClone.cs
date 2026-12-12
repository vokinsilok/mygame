using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DevGame.S1
{
    // Builds only the existing weapon geometry and its required bones/anchors. No source
    // script, camera, audio, particles, collider, network object, or first-person arms is instantiated.
    public static class S5WeaponRenderClone
    {
        public static GameObject Create(GameObject template, Transform parent, int layer)
        {
            if (template == null || parent == null) throw new ArgumentNullException();
            var sources = template.GetComponentsInChildren<Renderer>(true).Where(r =>
                r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer) &&
                !r.name.StartsWith("FP_", StringComparison.Ordinal) &&
                !r.name.StartsWith("Carbine_", StringComparison.Ordinal)).ToArray();
            if (sources.Length == 0 || sources.Length > 24) throw new InvalidOperationException("S5_REMOTE_WEAPON_GEOMETRY_REQUIRED");
            var needed = new HashSet<Transform>();
            void Keep(Transform node)
            {
                while (node != null && (node == template.transform || node.IsChildOf(template.transform)))
                { needed.Add(node); if (node == template.transform) break; node = node.parent; }
            }
            foreach (var renderer in sources)
            {
                Keep(renderer.transform);
                if (renderer is SkinnedMeshRenderer skin)
                {
                    if (skin.sharedMesh == null || skin.bones.Length > 128) throw new InvalidOperationException("S5_REMOTE_WEAPON_SKIN_INVALID");
                    foreach (var bone in skin.bones) { if (bone == null || !bone.IsChildOf(template.transform)) throw new InvalidOperationException("S5_REMOTE_WEAPON_BONE_OUTSIDE_TEMPLATE"); Keep(bone); }
                    Keep(skin.rootBone);
                }
            }
            foreach (var anchor in template.GetComponentsInChildren<Transform>(true))
                if (anchor.name is "RightHandGrip" or "LeftHandGrip" or "Muzzle" or "MagazineSocket") Keep(anchor);
            var map = new Dictionary<Transform, Transform>();
            Transform Copy(Transform source, Transform destination)
            {
                var target = new GameObject(source.name).transform; target.SetParent(destination, false);
                target.localPosition = source.localPosition; target.localRotation = source.localRotation; target.localScale = source.localScale;
                target.gameObject.layer = layer; map.Add(source, target);
                foreach (Transform child in source) if (needed.Contains(child)) Copy(child, target);
                return target;
            }
            GameObject root = null;
            try
            {
                root = Copy(template.transform, parent).gameObject;
                root.name = "Оружие другого персонажа";
                var projected = new Dictionary<Renderer, Renderer>();
                foreach (var source in sources)
                {
                    var node = map[source.transform].gameObject;
                    Renderer renderer;
                    if (source is SkinnedMeshRenderer skin)
                    {
                        var target = node.AddComponent<SkinnedMeshRenderer>();
                        target.bones = skin.bones.Select(b => map[b]).ToArray();
                        target.rootBone = skin.rootBone != null ? map[skin.rootBone] : null;
                        target.sharedMesh = skin.sharedMesh; target.localBounds = skin.localBounds;
                        target.quality = skin.quality; target.updateWhenOffscreen = false;
                        for (int i = 0; i < skin.sharedMesh.blendShapeCount; i++) target.SetBlendShapeWeight(i, skin.GetBlendShapeWeight(i));
                        renderer = target;
                    }
                    else
                    {
                        var filter = source.GetComponent<MeshFilter>();
                        if (filter?.sharedMesh == null) throw new InvalidOperationException("S5_REMOTE_WEAPON_MESH_REQUIRED");
                        node.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                        renderer = node.AddComponent<MeshRenderer>();
                    }
                    renderer.sharedMaterials = source.sharedMaterials;
                    renderer.shadowCastingMode = source.shadowCastingMode; renderer.receiveShadows = source.receiveShadows;
                    projected.Add(source, renderer);
                }
                foreach (var source in template.GetComponentsInChildren<LODGroup>(true))
                {
                    if (!map.TryGetValue(source.transform, out var node)) continue;
                    var levels = source.GetLODs().Select(l => new LOD(l.screenRelativeTransitionHeight,
                        l.renderers.Where(r => r != null && projected.ContainsKey(r)).Select(r => projected[r]).ToArray())).ToArray();
                    if (levels.Length == 0 || levels[0].renderers.Length == 0) continue;
                    var target = node.gameObject.AddComponent<LODGroup>(); target.SetLODs(levels); target.RecalculateBounds();
                }
                return root;
            }
            catch { if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } throw; }
        }
    }
}
