using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DevGame.S1;
using DevGame.S4.WorldContent.Editor;
using Unity.Netcode;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DevGame.S4.Editor
{
    // Явный запуск производства новых inputs. Авторская сцена и runtime-сохранения не записываются.
    public static class S4WorldInputProduction
    {
        const string Author = "Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
        const string AuthorHash = "f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4";
        const string Output = "Assets/DevGame/S4/AuthoringInputs/world-v4";
        const string Entry = "Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity";
        const string MaterialEvidence = "assets-source/s4/world-materials/PROVENANCE.json";
        const string LegacyEvidence = "work/s4-integration/world-inputs/PROVENANCE.json";
        const string OldMaterialEvidence = "assets-source/art-sample/realism-yard-v1/environment/PROVENANCE.json";
        const string TreeEvidence = "assets-source/art-sample/realism-yard-v1/vegetation-v3/PROVENANCE.json";
        const string MaterialRoot = "Packages/com.devgame.realism-sample/Ready/Materials/";
        static string Repository => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
        static int meshSequence;
        static readonly Dictionary<Mesh, Mesh> readableCopies = new Dictionary<Mesh, Mesh>();
        static readonly Dictionary<Renderer, Renderer> copiedRenderers = new Dictionary<Renderer, Renderer>();
        static readonly List<SourceRow> rows = new List<SourceRow>();
        [Serializable] sealed class SourceRow { public string id, path, kind; public Matrix4x4 matrix; }
        [Serializable] sealed class Receipt
        {
            public string schema = "devgame-s4-world-input-production-v1", sourceScene = Author, sourceBefore, sourceAfter, createdUtc;
            public bool authoredSceneSaved, gameplayOrDatabaseRun;
            public int groundColliders, structureColliders, capsuleDerivatives, staticRenderers, apronTriangles;
            public float capsuleMaximumRadialErrorMeters;
            public SourceRow[] sources;
        }
        static string Hash(string path) { using var sha = SHA256.Create(); using var f = File.OpenRead(path); return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant(); }
        static void Require(bool yes, string code) { if (!yes) throw new InvalidOperationException(code); }
        static string Hierarchy(Transform t) => t.parent == null ? t.name : Hierarchy(t.parent) + "/" + t.name;
        static string Safe(string value) => string.Concat(value.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_'));
        static bool Ground(Transform t)
        {
            var h = Hierarchy(t);
            return h == "ZastavaPump/Ground/Ground_LOD0/default" || h.StartsWith("S3 · одобренный участок VIS-v1/GEO_Ground_", StringComparison.Ordinal)
                || h == "S2 — выживание и мастерская/Продолжение дороги / грунт";
        }
        static bool Static(Component c) => c.gameObject.activeInHierarchy && c.GetComponentInParent<NetworkObject>() == null && c.GetComponentInParent<Rigidbody>() == null;
        static GameObject Node(string name, Transform parent) { var g = new GameObject(name); if (parent != null) g.transform.SetParent(parent, false); return g; }
        static void NewFolder(string path) { Directory.CreateDirectory(path); AssetDatabase.Refresh(); }
        static void SaveMesh(Mesh mesh, string stem) { mesh.name = stem; AssetDatabase.CreateAsset(mesh, Output + "/Meshes/" + (++meshSequence).ToString("D5") + "-" + Safe(stem) + ".asset"); }
        static Mesh Readable(Mesh source)
        {
            Require(source != null, "S4_INPUT_MESH_REQUIRED");
            if (source.isReadable) return source;
            if (readableCopies.TryGetValue(source, out var found)) return found;
            // Editor snapshot разрешён и для non-readable mesh; importer/source GUID не меняется.
            using var snapshot = MeshUtility.AcquireReadOnlyMeshData(source); var data = snapshot[0];
            var copy = new Mesh { indexFormat = source.indexFormat }; using var positions = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp);
            data.GetVertices(positions); copy.vertices = positions.ToArray();
            if (data.HasVertexAttribute(VertexAttribute.Normal)) { using var normals = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp); data.GetNormals(normals); copy.normals = normals.ToArray(); }
            if (data.HasVertexAttribute(VertexAttribute.Tangent)) { using var tangents = new NativeArray<Vector4>(data.vertexCount, Allocator.Temp); data.GetTangents(tangents); copy.tangents = tangents.ToArray(); }
            if (data.HasVertexAttribute(VertexAttribute.Color)) { using var colors = new NativeArray<Color32>(data.vertexCount, Allocator.Temp); data.GetColors(colors); copy.colors32 = colors.ToArray(); }
            for (int channel = 0; channel < 4; channel++) if (data.HasVertexAttribute((VertexAttribute)((int)VertexAttribute.TexCoord0 + channel)))
            { using var uv = new NativeArray<Vector4>(data.vertexCount, Allocator.Temp); data.GetUVs(channel, uv); copy.SetUVs(channel, uv.ToArray()); }
            copy.subMeshCount = data.subMeshCount;
            for (int sub = 0; sub < data.subMeshCount; sub++)
            {
                var desc = data.GetSubMesh(sub); var indices = new int[desc.indexCount];
                if (data.indexFormat == IndexFormat.UInt16) { var raw = data.GetIndexData<ushort>(); for (int i = 0; i < indices.Length; i++) indices[i] = raw[desc.indexStart + i] + desc.baseVertex; }
                else { var raw = data.GetIndexData<int>(); for (int i = 0; i < indices.Length; i++) indices[i] = raw[desc.indexStart + i] + desc.baseVertex; }
                copy.SetIndices(indices, desc.topology, sub, false);
            }
            copy.bounds = source.bounds; Require(copy.isReadable && copy.vertexCount == source.vertexCount, "S4_INPUT_READABLE_DERIVATIVE_FAILED");
            SaveMesh(copy, "readable-" + source.name); readableCopies.Add(source, copy); return copy;
        }
        static void Surface(Component source, GameObject target)
        {
            var old = source.GetComponentInParent<S2BallisticSurface>(); if (old == null) return;
            var value = target.AddComponent<S2BallisticSurface>(); value.Kind = old.Kind; value.ThicknessMetres = old.ThicknessMetres;
        }
        static Transform CopyPhysicsChain(Transform source, Transform parent)
        {
            // PhysX получает ту же иерархию, включая отрицательные scale и non-uniform ancestors.
            // Разложение world matrix в один TRS меняло бы исходную форму столкновений.
            var targetParent = source.parent == null ? parent : CopyPhysicsChain(source.parent, parent);
            var target = Node(source.name, targetParent).transform; target.localPosition = source.localPosition; target.localRotation = source.localRotation; target.localScale = source.localScale; return target;
        }
        static void CopyCollider(Collider source, Transform parent, Receipt receipt)
        {
            var g = Node("collision/" + Hierarchy(source.transform), parent); Collider target;
            if (source is CapsuleCollider capsule)
            {
                var scale = source.transform.lossyScale; scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                float axisScale = capsule.direction == 0 ? scale.x : capsule.direction == 1 ? scale.y : scale.z;
                float radialScale = capsule.direction == 0 ? Mathf.Max(scale.y, scale.z) : capsule.direction == 1 ? Mathf.Max(scale.x, scale.z) : Mathf.Max(scale.x, scale.y);
                float radius = capsule.radius * radialScale, height = Mathf.Max(capsule.height * axisScale, 2 * radius);
                Vector3 axis = source.transform.TransformDirection(capsule.direction == 0 ? Vector3.right : capsule.direction == 1 ? Vector3.up : Vector3.forward).normalized;
                var mesh = Capsule(radius, height); SaveMesh(mesh, "capsule-" + receipt.capsuleDerivatives);
                g.transform.SetPositionAndRotation(source.transform.TransformPoint(capsule.center), Quaternion.FromToRotation(Vector3.up, axis));
                target = g.AddComponent<MeshCollider>(); ((MeshCollider)target).sharedMesh = mesh;
                receipt.capsuleDerivatives++; receipt.capsuleMaximumRadialErrorMeters = Mathf.Max(receipt.capsuleMaximumRadialErrorMeters, radius * (1 - Mathf.Cos(Mathf.PI / 64)));
            }
            else if (source is BoxCollider box)
            { var node = CopyPhysicsChain(source.transform, g.transform); var value = node.gameObject.AddComponent<BoxCollider>(); value.center = box.center; value.size = box.size; target = value; }
            else if (source is MeshCollider mc)
            { var node = CopyPhysicsChain(source.transform, g.transform); var value = node.gameObject.AddComponent<MeshCollider>(); value.sharedMesh = Readable(mc.sharedMesh); value.cookingOptions = mc.cookingOptions; target = value; }
            else throw new InvalidOperationException("S4_INPUT_UNSUPPORTED_COLLIDER:" + source.GetType().Name);
            target.sharedMaterial = source.sharedMaterial; Surface(source, g);
            if (!Ground(source.transform)) g.AddComponent<S4ShelterStructure>().StructureId = "legacy-s3/" + GlobalObjectId.GetGlobalObjectIdSlow(source).ToString();
            rows.Add(new SourceRow { id = GlobalObjectId.GetGlobalObjectIdSlow(source).ToString(), path = Hierarchy(source.transform), kind = source.GetType().Name, matrix = source.transform.localToWorldMatrix });
        }
        static Mesh Capsule(float radius, float height)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); float half = height * .5f - radius;
            // Два независимых полушария и цилиндр; 64 долгот/32 дуги, отличие от PhysX <1 мм при radius<.8.
            for (int j = 0; j <= 33; j++) for (int i = 0; i <= 64; i++)
            {
                float angle = j <= 16 ? -Mathf.PI * .5f + j * Mathf.PI / 32 : (j - 17) * Mathf.PI / 32;
                float h = j <= 16 ? -half : half, a = i * 2 * Mathf.PI / 64;
                v.Add(new Vector3(Mathf.Cos(a) * Mathf.Cos(angle) * radius, h + Mathf.Sin(angle) * radius, Mathf.Sin(a) * Mathf.Cos(angle) * radius)); uv.Add(new Vector2(i / 64f, j / 33f));
            }
            for (int j = 0; j < 33; j++) for (int i = 0; i < 64; i++) { int a = j * 65 + i, b = a + 65; t.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 }); }
            var mesh = new Mesh(); mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }
        static void CopyRenderer(Renderer source, Transform parent)
        {
            var g = Node("visual/" + Hierarchy(source.transform), parent); Mesh mesh;
            if (source is SkinnedMeshRenderer skinned) { mesh = new Mesh(); skinned.BakeMesh(mesh); }
            else { if (!source.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) { Object.DestroyImmediate(g); return; } mesh = Object.Instantiate(Readable(filter.sharedMesh)); }
            // Статическое изображение переносится полной матрицей, включая зеркальные ветки исходного дерева.
            // Нормали/handedness сохраняются; исходный prefab/importer остаётся неизменным.
            var matrix = source.transform.localToWorldMatrix; var normalMatrix = matrix.inverse.transpose;
            mesh.vertices = mesh.vertices.Select(v => matrix.MultiplyPoint3x4(v)).ToArray();
            mesh.normals = mesh.normals.Select(n => normalMatrix.MultiplyVector(n).normalized).ToArray();
            mesh.tangents = mesh.tangents.Select(t => { var v = matrix.MultiplyVector(new Vector3(t.x,t.y,t.z)).normalized; return new Vector4(v.x,v.y,v.z,t.w * (matrix.determinant < 0 ? -1 : 1)); }).ToArray();
            if (matrix.determinant < 0) for (int sub = 0; sub < mesh.subMeshCount; sub++) { var indices = mesh.GetTriangles(sub); for (int i = 0; i < indices.Length; i += 3) (indices[i + 1],indices[i + 2]) = (indices[i + 2],indices[i + 1]); mesh.SetTriangles(indices, sub); }
            mesh.RecalculateBounds(); SaveMesh(mesh, "world-static-" + source.name);
            var renderer = g.AddComponent<MeshRenderer>(); g.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer.sharedMaterials = source.sharedMaterials; renderer.shadowCastingMode = source.shadowCastingMode; renderer.receiveShadows = source.receiveShadows;
            Require(renderer.sharedMaterials.Length == mesh.subMeshCount && renderer.sharedMaterials.All(m => m != null), "S4_INPUT_RENDERER_MATERIAL_BINDING");
            copiedRenderers.Add(source, renderer);
        }
        static void CopyLods(IEnumerable<LODGroup> groups, Transform parent)
        {
            foreach (var source in groups)
            {
                var levels = source.GetLODs().Select(l => new LOD(l.screenRelativeTransitionHeight, l.renderers.Where(r => r != null && copiedRenderers.ContainsKey(r)).Select(r => copiedRenderers[r]).ToArray())).ToArray();
                if (levels.All(l => l.renderers.Length == 0)) continue;
                var g = Node("lod/" + Hierarchy(source.transform), parent);
                foreach (var renderer in levels.SelectMany(l => l.renderers).Distinct()) renderer.transform.SetParent(g.transform, true);
                var target = g.AddComponent<LODGroup>(); target.SetLODs(levels); target.RecalculateBounds();
            }
        }
        static float Support(Collider[] sources, float x, float z)
        {
            var ray = new Ray(new Vector3(x, 8, z), Vector3.down); float y = float.NegativeInfinity;
            foreach (var c in sources) if (c.Raycast(ray, out var h, 16) && h.normal.y >= .7f) y = Mathf.Max(y, h.point.y);
            Require(!float.IsNegativeInfinity(y), "S4_APRON_NEAREST_SOURCE_SUPPORT_MISSING:" + x + ":" + z); return y;
        }
        static float ApronNearest(Collider[] sources, float x, float z)
        {
            var a = new Vector2(Mathf.Clamp(x, -47.999f, 47.999f), Mathf.Clamp(z, -73.999f, 21.999f));
            var b = new Vector2(Mathf.Clamp(x, -44.999f, 44.999f), Mathf.Clamp(z, 20.001f, 439.999f));
            var q = Vector2.SqrMagnitude(new Vector2(x, z) - a) <= Vector2.SqrMagnitude(new Vector2(x, z) - b) ? a : b;
            return Support(sources, q.x, q.y);
        }
        static float EdgeLerp(Collider[] sources, float x, float z)
        {
            bool vertical = x <= -50 || x >= 50; float s = vertical ? z : x, start = Mathf.Floor(s / 5) * 5;
            return Mathf.Lerp(ApronNearest(sources, vertical ? x : start, vertical ? start : z), ApronNearest(sources, vertical ? x : start + 5, vertical ? start + 5 : z), (s - start) / 5);
        }
        static void Apron(Collider[] sources, Transform parent, Material material, Receipt receipt)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int z = -75; z <= 460; z++) for (int x = -50; x <= 50; x++)
            {
                float y = ApronNearest(sources, x, z); if (x == -50 || x == 50 || z == -75 || z == 460) y = EdgeLerp(sources, x, z);
                v.Add(new Vector3(x, y, z)); uv.Add(new Vector2(x, z) / 2);
            }
            for (int z = -75; z < 460; z++) for (int x = -50; x < 50; x++)
            {
                float cx = x + .5f, cz = z + .5f;
                if (cx > -48 && cx < 48 && cz > -74 && cz < 22 || cx > -45 && cx < 45 && cz > 20 && cz < 440) continue;
                int a = (z + 75) * 101 + x + 50; t.AddRange(new[] { a, a + 101, a + 102, a, a + 102, a + 1 });
            }
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds(); SaveMesh(mesh, "gap-free-new-apron");
            var go = Node("New apron / existing ground unchanged", parent); go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = material; go.AddComponent<MeshCollider>().sharedMesh = mesh;
            receipt.apronTriangles = t.Count / 3;
        }
        static Texture2D CopyTexture(string repoPath, string name, bool normal, bool linear)
        {
            var path = Output + "/Textures/" + name + Path.GetExtension(repoPath); File.Copy(Path.Combine(Repository, repoPath), path, false); AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path); importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; importer.sRGBTexture = !linear; importer.mipmapEnabled = true; importer.wrapMode = TextureWrapMode.Repeat; importer.maxTextureSize = 1024; importer.SaveAndReimport(); return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        static Texture2D GeneratedTexture(string name, Color32[] pixels, int size, bool normal, bool linear)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, linear); tex.SetPixels32(pixels); tex.Apply(); string path = Output + "/Textures/" + name + ".png"; File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport); var importer = (TextureImporter)AssetImporter.GetAtPath(path); importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; importer.sRGBTexture = !linear; importer.wrapMode = TextureWrapMode.Repeat; importer.mipmapEnabled = true; importer.SaveAndReimport(); return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        static Material ScannedMaterial(string name, string asset)
        {
            var diffuse = CopyTexture("assets-source/s4/world-materials/" + asset + "/" + asset + "_diff_1k.jpg", name + "-base", false, false);
            var normal = CopyTexture("assets-source/s4/world-materials/" + asset + "/" + asset + "_nor_gl_1k.jpg", name + "-normal", true, true);
            var image = new Texture2D(2, 2, TextureFormat.RGBA32, false, true); ImageConversion.LoadImage(image, File.ReadAllBytes(Path.Combine(Repository, "assets-source/s4/world-materials/" + asset + "/" + asset + "_arm_1k.jpg")));
            var pixels = image.GetPixels32(); var packed = pixels.Select(p => new Color32(p.b, 0, 0, (byte)(255 - p.g))).ToArray(); var ao = pixels.Select(p => new Color32(p.r, p.r, p.r, 255)).ToArray(); int size = image.width; Require(size == image.height, "S4_MATERIAL_SQUARE_MAP_REQUIRED"); Object.DestroyImmediate(image);
            var result = new Material(Shader.Find("Standard")) { name = name, enableInstancing = true }; result.SetTexture("_MainTex", diffuse); result.SetTexture("_BumpMap", normal); result.SetTexture("_MetallicGlossMap", GeneratedTexture(name + "-metal-smooth", packed, size, false, true)); result.SetTexture("_OcclusionMap", GeneratedTexture(name + "-ao", ao, size, false, true)); result.EnableKeyword("_NORMALMAP"); result.EnableKeyword("_METALLICGLOSSMAP"); result.SetFloat("_GlossMapScale", .6f); AssetDatabase.CreateAsset(result, Output + "/Materials/" + name + ".mat"); return result;
        }
        static Material Water()
        {
            const int n = 256; var b = new Color32[n * n]; var normal = new Color32[b.Length]; var surface = new Color32[b.Length];
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) { float a = 2 * Mathf.PI * x / n, c = 2 * Mathf.PI * z / n; int i = z * n + x; float w = .5f + .5f * Mathf.Sin(a * 3 + Mathf.Sin(c * 2)); b[i] = new Color32((byte)(20 + 5 * w), (byte)(33 + 7 * w), (byte)(31 + 7 * w), 255); var v = new Vector3(Mathf.Cos(a * 3 + Mathf.Sin(c * 2)) * .16f, Mathf.Cos(c * 5 + a) * .1f, 1).normalized; normal[i] = new Color32((byte)((v.x * .5f + .5f) * 255), (byte)((v.y * .5f + .5f) * 255), (byte)((v.z * .5f + .5f) * 255), 255); surface[i] = new Color32(0, 0, 0, 221); }
            var m = new Material(Shader.Find("Standard")) { name = "River water", enableInstancing = true }; m.SetTexture("_MainTex", GeneratedTexture("river-base", b, n, false, false)); m.SetTexture("_BumpMap", GeneratedTexture("river-normal", normal, n, true, true)); m.SetTexture("_MetallicGlossMap", GeneratedTexture("river-surface", surface, n, false, true)); m.EnableKeyword("_NORMALMAP"); m.EnableKeyword("_METALLICGLOSSMAP"); m.SetFloat("_GlossMapScale", .85f); AssetDatabase.CreateAsset(m, Output + "/Materials/water.mat"); return m;
        }
        static GameObject Rock(Material material)
        {
            var root = Node("Original fractured boulder", null); var levels = new LOD[3];
            for (int lod = 0; lod < 3; lod++)
            {
                int rings = 24 >> lod, columns = 40 >> lod; var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                for (int j = 0; j <= rings; j++) for (int i = 0; i <= columns; i++) { float a = i * Mathf.PI * 2 / columns, b = j * Mathf.PI / rings; var unit = new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a)); float r = 1 + .14f * Mathf.Sin(unit.x * 9 + unit.z * 7) + .08f * Mathf.Sin(unit.y * 14 + unit.x * 5); v.Add(new Vector3(unit.x * 1.8f, unit.y * 1.35f + .85f, unit.z * 1.45f) * r); uv.Add(new Vector2(a * 1.8f / 2, b * 1.35f / 2)); }
                for (int j = 0; j < rings; j++) for (int i = 0; i < columns; i++) { int a = j * (columns + 1) + i, c = a + columns + 1; t.AddRange(new[] { a, a + 1, c, a + 1, c + 1, c }); }
                var mesh = new Mesh(); mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds(); SaveMesh(mesh, "rock-lod" + lod);
                var g = Node("LOD" + lod, root.transform); g.AddComponent<MeshFilter>().sharedMesh = mesh; var renderer = g.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material; levels[lod] = new LOD(lod == 0 ? .35f : lod == 1 ? .12f : .015f, new Renderer[] { renderer });
                if (lod == 1) root.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
            root.AddComponent<LODGroup>().SetLODs(levels); root.GetComponent<LODGroup>().RecalculateBounds(); var prefab = PrefabUtility.SaveAsPrefabAsset(root, Output + "/Rock.prefab"); Object.DestroyImmediate(root); return prefab;
        }
        static GameObject Tree()
        {
            var yard = AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.devgame.realism-sample/Ready/Prefabs/Yard.prefab"); Require(yard != null, "S4_LICENSED_FIR_SOURCE_MISSING");
            var source = yard.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Photo fir 0"); var root = Node("CC0 fir / normalized S4 derivative", null); copiedRenderers.Clear();
            foreach (var r in source.GetComponentsInChildren<MeshRenderer>(true)) CopyRenderer(r, root.transform); CopyLods(source.GetComponentsInChildren<LODGroup>(true), root.transform);
            var renderers = root.GetComponentsInChildren<Renderer>(); Require(renderers.Length > 1 && root.GetComponentInChildren<LODGroup>() != null, "S4_FIR_REAL_LODS_REQUIRED"); var bounds = renderers[0].bounds; foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
            Vector3 shift = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z); foreach (Transform child in root.transform) child.position -= shift;
            // Простой физический ствол не блокирует проход под плоскостями хвои.
            var trunk = Node("trunk collision", root.transform); var box = trunk.AddComponent<BoxCollider>(); box.center = Vector3.up * bounds.size.y * .38f; box.size = new Vector3(.36f, bounds.size.y * .76f, .36f); var surface = trunk.AddComponent<S2BallisticSurface>(); surface.Kind = S2SurfaceKind.Wood; surface.ThicknessMetres = .36f;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Output + "/Fir.prefab"); Object.DestroyImmediate(root); copiedRenderers.Clear(); return prefab;
        }
        public static void Run()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode && !Directory.Exists(Output), "S4_INPUT_REFUSE_OVERWRITE_OR_PLAY"); Require(Hash(Author) == AuthorHash, "S4_INPUT_AUTHOR_PIN_CHANGED");
            for (int i = 0; i < SceneManager.sceneCount; i++) Require(!SceneManager.GetSceneAt(i).isDirty, "S4_INPUT_UNSAVED_SCENE");
            var receipt = new Receipt { sourceBefore = Hash(Author), createdUtc = DateTime.UtcNow.ToString("O") }; meshSequence = 0; readableCopies.Clear(); copiedRenderers.Clear(); rows.Clear();
            NewFolder(Output + "/Meshes"); NewFolder(Output + "/Materials"); NewFolder(Output + "/Textures");
            var mats = new List<S4MaterialInput>(); var terrain = ScannedMaterial("terrain", "stony_dirt_path"); var rock = ScannedMaterial("rock", "rock_face");
            mats.Add(new S4MaterialInput { Role = "terrain", Material = terrain, ProvenanceFile = MaterialEvidence }); mats.Add(new S4MaterialInput { Role = "rock", Material = rock, ProvenanceFile = MaterialEvidence });
            foreach (var pair in new[] { ("forest", "Forest_DampLeafLitter"), ("road", "Road_WeatheredAsphalt"), ("concrete", "Concrete_Plinth"), ("plaster", "Building_WeatheredPlaster"), ("roof", "Building_RustedGalvanizedRoof"), ("steel", "Prop_OxidizedSteel"), ("timber", "Prop_WeatheredTimber") })
            { var source = AssetDatabase.LoadAssetAtPath<Material>(MaterialRoot + pair.Item2 + ".mat"); Require(source != null, "S4_EXISTING_PBR_MISSING:" + pair.Item2); var clone = new Material(source) { name = pair.Item1, enableInstancing = true }; AssetDatabase.CreateAsset(clone, Output + "/Materials/" + pair.Item1 + ".mat"); mats.Add(new S4MaterialInput { Role = pair.Item1, Material = clone, ProvenanceFile = OldMaterialEvidence }); }
            mats.Add(new S4MaterialInput { Role = "water", Material = Water(), ProvenanceFile = LegacyEvidence });
            var rockPrefab = Rock(rock); var tree = Tree();
            var author = EditorSceneManager.OpenScene(Author, OpenSceneMode.Single); var sources = author.GetRootGameObjects();
            // Сохраняемый новый entry создаётся до untitled scratch: Unity запрещает второй unsaved additive scene.
            Require(!File.Exists(Entry), "S4_ENTRY_REFUSE_OVERWRITE"); Directory.CreateDirectory(Path.GetDirectoryName(Entry)); AssetDatabase.Refresh();
            var entry = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive); Require(EditorSceneManager.SaveScene(entry, Entry), "S4_ENTRY_SAVE_FAILED"); EditorSceneManager.CloseScene(entry, true); SceneManager.SetActiveScene(author);
            var scratch = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive); SceneManager.SetActiveScene(scratch);
            try
            {
                var ground = Node("Original S3 support and new apron", null); var structures = Node("Original S3 static structures", null); copiedRenderers.Clear();
                var colliders = sources.SelectMany(s => s.GetComponentsInChildren<Collider>(false)).Where(c => Static(c) && c.enabled && !c.isTrigger).ToArray();
                foreach (var c in colliders) { bool isGround = Ground(c.transform); CopyCollider(c, isGround ? ground.transform : structures.transform, receipt); if (isGround) receipt.groundColliders++; else receipt.structureColliders++; }
                foreach (var r in sources.SelectMany(s => s.GetComponentsInChildren<Renderer>(false)).Where(r => Static(r) && r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer))) { CopyRenderer(r, Ground(r.transform) ? ground.transform : structures.transform); receipt.staticRenderers++; }
                CopyLods(sources.SelectMany(s => s.GetComponentsInChildren<LODGroup>(false)), structures.transform); Physics.SyncTransforms();
                var captured = ground.GetComponentsInChildren<Collider>(); Apron(captured, ground.transform, terrain, receipt); Physics.SyncTransforms();
                var groundPrefab = PrefabUtility.SaveAsPrefabAsset(ground, Output + "/LegacyGround.prefab"); var structuresPrefab = PrefabUtility.SaveAsPrefabAsset(structures, Output + "/LegacyStructures.prefab");
                Require(groundPrefab != null && structuresPrefab != null, "S4_INPUT_SAVE_FAILED");
                // Entry пока stub; настоящий bootstrap связывается после measured manifest.
                var settings = ScriptableObject.CreateInstance<S4WorldAuthoringSettings>(); settings.WorldId = "627b1fae-7420-4177-9128-3ad5e7bab657"; settings.Revision = "original-001";
                string layout = Output + "/zone-layout.json"; File.Copy(Path.Combine(Repository, "work/s4-staged/WorldContent/zone-layout.json"), layout, false); AssetDatabase.ImportAsset(layout, ImportAssetOptions.ForceSynchronousImport);
                settings.HorizontalLayout = AssetDatabase.LoadAssetAtPath<TextAsset>(layout); settings.Materials = mats.ToArray(); settings.LegacyGroundPatch = groundPrefab; settings.LegacyStaticStructures = structuresPrefab; settings.LegacyGroundRect = new Rect(-50, -75, 100, 535); settings.LegacyProvenanceFile = LegacyEvidence;
                settings.Vegetation = new[] { new S4VegetationInput { Id = "cc0-fir", Kind = "tree", Prefab = tree, ProvenanceFile = TreeEvidence, SpacingMeters = 42, MinimumScale = .8f, MaximumScale = 1.2f }, new S4VegetationInput { Id = "original-rock", Kind = "rock", Prefab = rockPrefab, ProvenanceFile = LegacyEvidence, SpacingMeters = 72, MinimumScale = .6f, MaximumScale = 1.6f } };
                settings.ExistingEntrypointScenes = new[] { Entry }; settings.ProvenanceFiles = new[] { MaterialEvidence, LegacyEvidence, TreeEvidence }; AssetDatabase.CreateAsset(settings, Output + "/WorldInputs.asset"); AssetDatabase.SaveAssets();
                receipt.sourceAfter = Hash(Author); Require(receipt.sourceAfter == receipt.sourceBefore, "S4_INPUT_AUTHOR_WAS_WRITTEN"); receipt.sources = rows.ToArray();
                string report = Path.Combine(Repository, "work/s4-integration/world-inputs/RECEIPT-v4.json"); using var file = new FileStream(report, FileMode.CreateNew, FileAccess.Write); using var writer = new StreamWriter(file); writer.Write(JsonUtility.ToJson(receipt, true));
                Debug.Log("S4_WORLD_INPUTS_CREATED ground=" + receipt.groundColliders + " structures=" + receipt.structureColliders + " capsules=" + receipt.capsuleDerivatives + " renderers=" + receipt.staticRenderers + "; not generated or game-verified");
            }
            finally { EditorSceneManager.CloseScene(scratch, true); SceneManager.SetActiveScene(author); Require(Hash(Author) == AuthorHash, "S4_INPUT_AUTHOR_FINAL_PIN_CHANGED"); }
        }
    }
}
