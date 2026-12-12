using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.VisualSlice.EditorTools
{
    public static class VisualSliceMeshChecks
    {
        public static void Run()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("VIS_CHECKS_EDIT_MODE_REQUIRED");
            Scene scene = EditorSceneManager.OpenScene(VisualSliceBuilder.ScenePath, OpenSceneMode.Single);
            var records = new List<object>(); int triangles = 0;
            foreach (MeshFilter filter in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshFilter>(true)))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) throw new InvalidOperationException("VIS_MESH_MISSING");
                Vector3[] vertices = mesh.vertices; int[] indices = mesh.triangles;
                if (indices.Length % 3 != 0 || indices.Any(i => i < 0 || i >= vertices.Length)) throw new InvalidOperationException("VIS_MESH_INDEX_INVALID");
                if (vertices.Any(v => !Finite(v))) throw new InvalidOperationException("VIS_MESH_VERTEX_NONFINITE");
                Bounds bounds = mesh.bounds;
                if (!Finite(bounds.center) || !Finite(bounds.size) || bounds.size.magnitude > 180) throw new InvalidOperationException("VIS_MESH_BOUNDS_INVALID");
                triangles += indices.Length / 3;
                records.Add(new { path = AssetDatabase.GetAssetPath(mesh), vertices = vertices.Length, triangles = indices.Length / 3,
                    indexFormat = mesh.indexFormat.ToString(), boundsCenter = bounds.center.ToString("F4"), boundsSize = bounds.size.ToString("F4") });
            }
            var characters = new List<object>();
            foreach (string variant in new[] { "VisualMale", "VisualFemale" })
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VisualSliceBuilder.Root + "/Prefabs/" + variant + ".prefab");
                GameObject instance = UnityEngine.Object.Instantiate(prefab);
                var baked = new Mesh();
                try
                {
                    CharacterController capsule = instance.GetComponent<CharacterController>();
                    if (capsule.height != 1.8f || capsule.radius != .35f || capsule.center != Vector3.up * .9f) throw new InvalidOperationException("VIS_CAPSULE_CHANGED");
                    SkinnedMeshRenderer renderer = instance.GetComponentInChildren<SkinnedMeshRenderer>(); renderer.BakeMesh(baked, true);
                    Vector3[] points = baked.vertices.Select(v => renderer.transform.TransformPoint(v)).ToArray();
                    if (points.Any(p => !Finite(p))) throw new InvalidOperationException("VIS_CHARACTER_NONFINITE");
                    Bounds bounds = new Bounds(points[0], Vector3.zero); foreach (Vector3 point in points) bounds.Encapsulate(point);
                    if (Mathf.Abs(bounds.min.y) > .03f || bounds.size.y < 1.6f || bounds.size.y > 1.9f) throw new InvalidOperationException("VIS_CHARACTER_SCALE_OR_FEET_INVALID " + variant + " " + bounds);
                    characters.Add(new { variant, boundsMin = bounds.min.ToString("F4"), boundsMax = bounds.max.ToString("F4"),
                        bones = renderer.bones.Length, materials = renderer.sharedMaterials.Length, height = bounds.size.y,
                        rootScale = instance.transform.localScale.ToString(), colliderHeight = capsule.height, colliderRadius = capsule.radius });
                }
                finally { UnityEngine.Object.DestroyImmediate(baked); UnityEngine.Object.DestroyImmediate(instance); }
            }
            foreach (Transform collision in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Where(t => t.name == "Collision"))
                if (collision.GetComponentsInChildren<Renderer>(true).Length != 0) throw new InvalidOperationException("VIS_COLLISION_RENDERER_PRESENT");
            string output = Path.GetFullPath("../../../work/visual-slice-unity/mesh-checks-v3.json");
            File.WriteAllText(output, JsonConvert.SerializeObject(new { valid = true, meshInstances = records.Count, trianglesIncludingBothLodsAndCollision = triangles,
                meshes = records, characters }, Formatting.Indented));
            Debug.Log("VIS_MESH_CHECKS_PASSED instances=" + records.Count);
        }
        private static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    }
}
