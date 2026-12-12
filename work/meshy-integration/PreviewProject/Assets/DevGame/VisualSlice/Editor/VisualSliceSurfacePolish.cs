using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DevGame.VisualSlice.EditorTools
{
    public static class VisualSliceSurfacePolish
    {
        private static MeshCollider terrain;
        public static void Apply()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("VIS_POLISH_EDIT_MODE_REQUIRED");
            Scene scene = EditorSceneManager.OpenScene(VisualSliceBuilder.ScenePath, OpenSceneMode.Single);
            Scene loaded = EditorSceneManager.OpenScene("Assets/Extensions/Zone/Blockout/Generated/Scenes/Chunk_x27_z2.unity", OpenSceneMode.Additive);
            try
            {
                terrain = loaded.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshCollider>()).Single(c => c.name == "Рельеф 500 × 500 м");
                Transform root = scene.GetRootGameObjects().Single(g => g.name == "Поселение 100×100 / v1").transform;
                foreach (Transform placement in root)
                {
                    if (!placement.name.StartsWith("road_asphalt")) continue;
                    int index = 0;
                    foreach (MeshFilter filter in placement.GetComponentsInChildren<MeshFilter>())
                    {
                        MeshFilter source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(filter);
                        Mesh mesh = Tessellate(source.sharedMesh, filter.transform);
                        string path = VisualSliceBuilder.Root + "/Content/environment/Road_" + placement.position.z.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + "_" + index++ + ".asset";
                        Mesh target = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                        if (target != null) { CopyMesh(mesh, target); UnityEngine.Object.DestroyImmediate(mesh); mesh = target; EditorUtility.SetDirty(mesh); }
                        else AssetDatabase.CreateAsset(mesh, path);
                        filter.sharedMesh = mesh;
                    }
                }
                Transform clay = root.Find("cottage_clay"); if (clay != null) clay.rotation = Quaternion.Euler(0, 90, 0);
                AddVegetation(root);
                RenderSettings.sun.transform.rotation = Quaternion.Euler(34, -35, 0);
                CreateGround(root);
                var finish = root.GetComponent<VisualSliceBlockoutFinish>() ?? root.gameObject.AddComponent<VisualSliceBlockoutFinish>();
                string materials = VisualSliceBuilder.Root + "/Materials/Environment/";
                finish.plaster = AssetDatabase.LoadAssetAtPath<Material>(materials + "PlasterSage.mat");
                finish.secondaryPlaster = AssetDatabase.LoadAssetAtPath<Material>(materials + "PlasterClay.mat");
                finish.roof = AssetDatabase.LoadAssetAtPath<Material>(materials + "SlateWeathered.mat");
                finish.stone = AssetDatabase.LoadAssetAtPath<Material>(materials + "FoundationStone.mat");
                finish.wood = AssetDatabase.LoadAssetAtPath<Material>(materials + "WoodGrey.mat");
                finish.glass = AssetDatabase.LoadAssetAtPath<Material>(materials + "GlassDusty.mat");
                finish.trim = AssetDatabase.LoadAssetAtPath<Material>(materials + "PaintTeal.mat");
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube); finish.cubeMesh = cube.GetComponent<MeshFilter>().sharedMesh; UnityEngine.Object.DestroyImmediate(cube);
                if (root.GetComponent<VisualSliceDiagnosticLabels>() == null) root.gameObject.AddComponent<VisualSliceDiagnosticLabels>();
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            }
            finally { terrain = null; EditorSceneManager.CloseScene(loaded, true); }
        }
        private static void AddVegetation(Transform root)
        {
            if (root.Find("Растительность / второй проход") != null) return;
            var group = new GameObject("Растительность / второй проход"); group.transform.SetParent(root, false);
            var random = new System.Random(220026);
            for (int i = 0; i < 90; i++)
            {
                float side = i % 2 == 0 ? -1 : 1;
                float x = side * (4.8f + (float)random.NextDouble() * 1.6f);
                float z = -40 + (float)random.NextDouble() * 80;
                if (!RouteClear(x, z, .65f)) continue;
                Place("grass_verge", x, z, .8f + (float)random.NextDouble() * .5f, random, group.transform);
            }
            for (int i = 0; i < 18; i++)
            {
                float x = (i % 2 == 0 ? -1 : 1) * (7.5f + (float)random.NextDouble() * 3);
                float z = -39 + (float)random.NextDouble() * 78;
                if (!RouteClear(x, z, 1.2f)) continue;
                Place("shrub_wild", x, z, .8f + (float)random.NextDouble() * .4f, random, group.transform);
            }
            for (int i = 0; i < 8; i++)
            {
                float x = (i % 2 == 0 ? -1 : 1) * (20 + (float)random.NextDouble() * 8);
                float z = -38 + (float)random.NextDouble() * 76;
                if (!RouteClear(x, z, 2)) continue;
                Place("birch_young", x, z, .85f + (float)random.NextDouble() * .3f, random, group.transform);
            }
        }
        private static bool RouteClear(float x, float z, float radius)
        {
            float along = -x * .517f + z * .856f;
            float across = Mathf.Abs(x * .856f + z * .517f);
            return Mathf.Abs(x) > 4 + radius && (along < 0 || across > 1.25f + radius);
        }
        private static void Place(string id, float x, float z, float scale, System.Random random, Transform parent)
        {
            Vector3 point = new Vector3(780 + x, 2000, -1380 + z);
            if (!terrain.Raycast(new Ray(point, Vector3.down), out RaycastHit hit, 4000)) throw new InvalidOperationException("VIS_VEGETATION_TERRAIN_MISSING");
            // Не сажаем растительность внутри прежних/новых физических построек.
            if (Physics.OverlapSphere(hit.point + Vector3.up * .7f, id == "birch_young" ? 1.2f : .6f).Any(c => c != terrain && c is not CharacterController)) return;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VisualSliceBuilder.Root + "/Prefabs/Environment/" + id + ".prefab");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.transform.SetPositionAndRotation(hit.point, Quaternion.Euler(0, (float)random.NextDouble() * 360, 0));
            instance.transform.localScale = Vector3.one * scale;
        }
        private static void CreateGround(Transform root)
        {
            const string meshPath = VisualSliceBuilder.Root + "/Content/environment/SampleGround.asset";
            const string materialPath = VisualSliceBuilder.Root + "/Materials/SampleGround.mat";
            Mesh source = terrain.sharedMesh;
            Vector3[] vertices = source.vertices;
            var points = new List<Vector3>(); var triangles = new List<int>();
            int[] indices = source.triangles;
            for (int i = 0; i < indices.Length; i += 3)
            {
                Vector3 a = terrain.transform.TransformPoint(vertices[indices[i]]);
                Vector3 b = terrain.transform.TransformPoint(vertices[indices[i + 1]]);
                Vector3 c = terrain.transform.TransformPoint(vertices[indices[i + 2]]);
                Vector3 center = (a + b + c) / 3;
                if (Mathf.Abs(center.x - 780) > 55 || Mathf.Abs(center.z + 1380) > 55) continue;
                foreach (Vector3 point in new[] { a, b, c }) { triangles.Add(points.Count); points.Add(point + Vector3.up * .015f); }
            }
            var mesh = new Mesh { name = "Визуальный грунт / прежняя геометрия" };
            mesh.SetVertices(points); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            Mesh target = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (target != null) { CopyMesh(mesh, target); UnityEngine.Object.DestroyImmediate(mesh); mesh = target; EditorUtility.SetDirty(mesh); }
            else AssetDatabase.CreateAsset(mesh, meshPath);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null) { material = new Material(Shader.Find("DevGame/VisualSlice/SampleGround")); AssetDatabase.CreateAsset(material, materialPath); }
            material.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(VisualSliceBuilder.Root + "/Content/environment/v1/textures/EarthDry_BaseColor.png"));
            EditorUtility.SetDirty(material);
            Transform existing = root.Find("Визуальный грунт / без коллизии");
            GameObject overlay = existing != null ? existing.gameObject : new GameObject("Визуальный грунт / без коллизии", typeof(MeshFilter), typeof(MeshRenderer));
            overlay.transform.SetParent(root, false); overlay.GetComponent<MeshFilter>().sharedMesh = mesh;
            overlay.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
        private static void CopyMesh(Mesh source, Mesh target)
        {
            target.Clear(); target.indexFormat = source.indexFormat;
            target.vertices = source.vertices; target.uv = source.uv; target.normals = source.normals; target.tangents = source.tangents;
            target.subMeshCount = source.subMeshCount;
            for (int i = 0; i < source.subMeshCount; i++) target.SetTriangles(source.GetTriangles(i), i);
            target.RecalculateBounds();
        }
        private static Mesh Tessellate(Mesh source, Transform transform)
        {
            var points = new List<Vector3>(); var uv = new List<Vector2>(); var submeshes = new List<int[]>();
            Vector3[] vertices = source.vertices; Vector2[] texcoords = source.uv;
            for (int submesh = 0; submesh < source.subMeshCount; submesh++)
            {
                var indices = new List<int>(); int[] triangles = source.GetTriangles(submesh);
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    Split(vertices[a], vertices[b], vertices[c], texcoords[a], texcoords[b], texcoords[c], 0, transform, points, uv, indices);
                }
                submeshes.Add(indices.ToArray());
            }
            var mesh = new Mesh { name = "Road conformed to original collision", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(points); mesh.SetUVs(0, uv); mesh.subMeshCount = submeshes.Count;
            for (int i = 0; i < submeshes.Count; i++) mesh.SetTriangles(submeshes[i], i);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;
        }
        private static void Split(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc, int depth,
            Transform transform, List<Vector3> points, List<Vector2> uv, List<int> indices)
        {
            float longest = Mathf.Max((a - b).sqrMagnitude, (b - c).sqrMagnitude, (c - a).sqrMagnitude);
            if (depth < 6 && longest > .64f)
            {
                Vector3 ab = (a + b) / 2, bc = (b + c) / 2, ca = (c + a) / 2;
                Vector2 uab = (ua + ub) / 2, ubc = (ub + uc) / 2, uca = (uc + ua) / 2;
                Split(a, ab, ca, ua, uab, uca, depth + 1, transform, points, uv, indices);
                Split(ab, b, bc, uab, ub, ubc, depth + 1, transform, points, uv, indices);
                Split(ca, bc, c, uca, ubc, uc, depth + 1, transform, points, uv, indices);
                Split(ab, bc, ca, uab, ubc, uca, depth + 1, transform, points, uv, indices);
                return;
            }
            foreach (Vector3 point in new[] { a, b, c })
            {
                Vector3 world = transform.TransformPoint(point);
                if (!terrain.Raycast(new Ray(new Vector3(world.x, 2000, world.z), Vector3.down), out RaycastHit hit, 4000)) throw new InvalidOperationException("VIS_ROAD_TERRAIN_MISSING");
                world.y = hit.point.y + .045f;
                indices.Add(points.Count); points.Add(transform.InverseTransformPoint(world));
            }
            uv.Add(ua); uv.Add(ub); uv.Add(uc);
        }
    }
}
