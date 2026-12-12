using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.S4.WorldContent.Editor
{
    internal static class S4WorldMesh
    {
        internal struct Vertex
        {
            public Vector3 P, N; public Vector2 U;
            public static Vertex Lerp(Vertex a, Vertex b, float t) => new Vertex { P = Vector3.Lerp(a.P, b.P, t), N = Vector3.Lerp(a.N, b.N, t).normalized, U = Vector2.Lerp(a.U, b.U, t) };
        }
        internal sealed class Data
        {
            public readonly List<Vector3> P = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector2> U = new List<Vector2>();
            public readonly List<int> T = new List<int>();
            public int Add(Vertex v) { int i = P.Count; P.Add(v.P); N.Add(v.N); U.Add(v.U); return i; }
            public void Triangle(Vertex a, Vertex b, Vertex c)
            {
                if (Vector3.Cross(b.P - a.P, c.P - a.P).sqrMagnitude < .000000001f) return;
                int i = Add(a); Add(b); Add(c); T.Add(i); T.Add(i + 1); T.Add(i + 2);
            }
            public Mesh Finish(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = P.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(P); mesh.SetNormals(N); mesh.SetUVs(0, U); mesh.SetTriangles(T, 0); mesh.RecalculateBounds();
                if (P.Count > 0) mesh.RecalculateTangents();
                return mesh;
            }
        }
        public static Mesh Land(Rect tile, int stride, S4WorldLandform field, float textureMeters)
        {
            if (tile.Overlaps(field.LegacyRect)) stride = 1; // точный вырез S3; дальний LOD не расширяет его.
            var data = new Data(); var vertices = new Dictionary<long, int>();
            Func<int, int, int> vertex = (gx2, gz2) => {
                long key = ((long)gx2 << 32) ^ (uint)gz2;
                if (vertices.TryGetValue(key, out int result)) return result;
                float x = tile.xMin + gx2 * 2.5f, z = tile.yMin + gz2 * 2.5f;
                result = data.Add(new Vertex { P = new Vector3(x - tile.xMin, field.Height(x, z), z - tile.yMin),
                    N = field.Normal(x, z), U = new Vector2(x, z) / textureMeters });
                vertices.Add(key, result); return result;
            };
            for (int z = 0; z < S4WorldLandform.Cells; z += stride) for (int x = 0; x < S4WorldLandform.Cells; x += stride)
            {
                float centerX = tile.xMin + (x + stride * .5f) * 5, centerZ = tile.yMin + (z + stride * .5f) * 5;
                if (field.InLegacy(centerX, centerZ)) continue;
                bool edge = stride > 1 && (x == 0 || z == 0 || x + stride == 128 || z + stride == 128);
                if (!edge)
                {
                    int a = vertex(x * 2, z * 2), b = vertex(x * 2, (z + stride) * 2), c = vertex((x + stride) * 2, (z + stride) * 2), d = vertex((x + stride) * 2, z * 2);
                    data.T.Add(a); data.T.Add(b); data.T.Add(c); data.T.Add(a); data.T.Add(c); data.T.Add(d);
                    continue;
                }
                // Только внешняя кромка содержит ВСЕ 5м вершины на каждом LOD; соседний LOD не даёт щели.
                var outline = new List<int>();
                int stepLeft = x == 0 ? 1 : stride, stepTop = z + stride == 128 ? 1 : stride;
                int stepRight = x + stride == 128 ? 1 : stride, stepBottom = z == 0 ? 1 : stride;
                for (int i = 0; i < stride; i += stepLeft) outline.Add(vertex(x * 2, (z + i) * 2));
                for (int i = 0; i < stride; i += stepTop) outline.Add(vertex((x + i) * 2, (z + stride) * 2));
                for (int i = 0; i < stride; i += stepRight) outline.Add(vertex((x + stride) * 2, (z + stride - i) * 2));
                for (int i = 0; i < stride; i += stepBottom) outline.Add(vertex((x + stride - i) * 2, z * 2));
                int center = vertex(x * 2 + stride, z * 2 + stride);
                for (int i = 0; i < outline.Count; i++) { data.T.Add(center); data.T.Add(outline[i]); data.T.Add(outline[(i + 1) % outline.Count]); }
            }
            var mesh = data.Finish("terrain-lod-" + stride);
            var earth = new List<int>(); var rock = new List<int>(); var forest = new List<int>();
            for (int i = 0; i < data.T.Count; i += 3)
            {
                int a = data.T[i], b = data.T[i + 1], c = data.T[i + 2];
                Vector3 center = (data.P[a] + data.P[b] + data.P[c]) / 3;
                var group = (data.N[a].y + data.N[b].y + data.N[c].y) / 3 < .78f ? rock :
                    field.Biome(center.x + tile.xMin, center.z + tile.yMin) > .43f ? forest : earth;
                group.Add(a); group.Add(b); group.Add(c);
            }
            mesh.subMeshCount = 3; mesh.SetTriangles(earth, 0); mesh.SetTriangles(rock, 1); mesh.SetTriangles(forest, 2);
            return mesh;
        }
        public static Mesh Box(Vector3 size, float meters)
        {
            var d = new Data(); Vector3 h = size * .5f;
            Face(d, new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x, h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(h.x, -h.y, -h.z), Vector3.back, size.x, size.y, meters);
            Face(d, new Vector3(h.x, -h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z), new Vector3(-h.x, -h.y, h.z), Vector3.forward, size.x, size.y, meters);
            Face(d, new Vector3(-h.x, -h.y, h.z), new Vector3(-h.x, h.y, h.z), new Vector3(-h.x, h.y, -h.z), new Vector3(-h.x, -h.y, -h.z), Vector3.left, size.z, size.y, meters);
            Face(d, new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(h.x, h.y, h.z), new Vector3(h.x, -h.y, h.z), Vector3.right, size.z, size.y, meters);
            Face(d, new Vector3(-h.x, h.y, -h.z), new Vector3(-h.x, h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(h.x, h.y, -h.z), Vector3.up, size.x, size.z, meters);
            Face(d, new Vector3(-h.x, -h.y, h.z), new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, -h.y, h.z), Vector3.down, size.x, size.z, meters);
            return d.Finish("metric-box");
        }
        static void Face(Data d, Vector3 a, Vector3 b, Vector3 c, Vector3 e, Vector3 n, float width, float height, float meters)
        {
            var va = new Vertex { P = a, N = n, U = Vector2.zero };
            var vb = new Vertex { P = b, N = n, U = new Vector2(0, height / meters) };
            var vc = new Vertex { P = c, N = n, U = new Vector2(width, height) / meters };
            var ve = new Vertex { P = e, N = n, U = new Vector2(width / meters, 0) };
            d.Triangle(va, vb, vc); d.Triangle(va, vc, ve);
        }
        public static Mesh Cylinder(Vector3 size, float meters)
        {
            var d = new Data(); float rx = size.x * .5f, rz = size.z * .5f, h = size.y * .5f;
            for (int i = 0; i < 32; i++)
            {
                float a = i * Mathf.PI / 16, b = (i + 1) * Mathf.PI / 16;
                Vector3 pa = new Vector3(Mathf.Cos(a) * rx, -h, Mathf.Sin(a) * rz), pb = new Vector3(Mathf.Cos(b) * rx, -h, Mathf.Sin(b) * rz);
                Vector3 na = new Vector3(Mathf.Cos(a) / rx, 0, Mathf.Sin(a) / rz).normalized, nb = new Vector3(Mathf.Cos(b) / rx, 0, Mathf.Sin(b) / rz).normalized;
                var va = new Vertex { P = pa, N = na, U = new Vector2(a * rx, 0) / meters };
                var vb = new Vertex { P = pb, N = nb, U = new Vector2(b * rx, 0) / meters };
                var vc = new Vertex { P = pb + Vector3.up * size.y, N = nb, U = new Vector2(b * rx, size.y) / meters };
                var ve = new Vertex { P = pa + Vector3.up * size.y, N = na, U = new Vector2(a * rx, size.y) / meters };
                d.Triangle(va, ve, vc); d.Triangle(va, vc, vb);
                d.Triangle(new Vertex { P = Vector3.up * h, N = Vector3.up }, new Vertex { P = vc.P, N = Vector3.up, U = new Vector2(pb.x, pb.z) / meters }, new Vertex { P = ve.P, N = Vector3.up, U = new Vector2(pa.x, pa.z) / meters });
                d.Triangle(new Vertex { P = Vector3.down * h, N = Vector3.down }, new Vertex { P = pa, N = Vector3.down, U = new Vector2(pa.x, pa.z) / meters }, new Vertex { P = pb, N = Vector3.down, U = new Vector2(pb.x, pb.z) / meters });
            }
            return d.Finish("metric-cylinder");
        }
        public static Mesh Gable(Vector3 size, float meters)
        {
            var d = new Data(); Vector3 a = new Vector3(-size.x * .5f, 0, -size.z * .5f), b = new Vector3(0, size.y, -size.z * .5f), c = new Vector3(size.x * .5f, 0, -size.z * .5f);
            Vector3 shift = Vector3.forward * size.z;
            d.Triangle(new Vertex { P = a, N = Vector3.back }, new Vertex { P = b, N = Vector3.back, U = new Vector2(size.x * .5f, size.y) / meters }, new Vertex { P = c, N = Vector3.back, U = new Vector2(size.x, 0) / meters });
            d.Triangle(new Vertex { P = c + shift, N = Vector3.forward, U = new Vector2(size.x, 0) / meters }, new Vertex { P = b + shift, N = Vector3.forward, U = new Vector2(size.x * .5f, size.y) / meters }, new Vertex { P = a + shift, N = Vector3.forward, U = Vector2.zero });
            Vector3[] edge = { a, c, b };
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = edge[i], q = edge[(i + 1) % 3], normal = Vector3.Cross(q - p, shift).normalized;
                Face(d, p, q, q + shift, p + shift, normal, size.z, Vector3.Distance(p, q), meters);
            }
            return d.Finish("metric-gable");
        }
        public static Mesh Clip(Mesh source, int submesh, Matrix4x4 matrix, Rect rect, Vector3 outputOrigin, string name)
        {
            var d = new Data(); var vertices = source.vertices; var normals = source.normals; var uv = source.uv; var triangles = source.GetTriangles(submesh);
            Matrix4x4 normalMatrix = matrix.inverse.transpose;
            Func<int, Vertex> v = index => new Vertex { P = matrix.MultiplyPoint3x4(vertices[index]),
                N = normals.Length == vertices.Length ? normalMatrix.MultiplyVector(normals[index]).normalized : Vector3.up,
                U = uv.Length == vertices.Length ? uv[index] : Vector2.zero };
            bool mirrored = matrix.determinant < 0;
            for (int i = 0; i < triangles.Length; i += 3)
                AddClipped(d, v(triangles[i]), v(triangles[i + (mirrored ? 2 : 1)]), v(triangles[i + (mirrored ? 1 : 2)]), rect, outputOrigin);
            return d.Finish(name);
        }
        public static void AddClipped(Data d, Vertex a, Vertex b, Vertex c, Rect rect, Vector3 outputOrigin)
        {
            if (Mathf.Max(a.P.x, b.P.x, c.P.x) < rect.xMin || Mathf.Min(a.P.x, b.P.x, c.P.x) > rect.xMax ||
                Mathf.Max(a.P.z, b.P.z, c.P.z) < rect.yMin || Mathf.Min(a.P.z, b.P.z, c.P.z) > rect.yMax) return;
            var polygon = new List<Vertex> { a, b, c };
            for (int edge = 0; edge < 4 && polygon.Count > 0; edge++)
            {
                var next = new List<Vertex>(); Vertex previous = polygon[polygon.Count - 1]; float pd = EdgeDistance(previous.P, rect, edge);
                foreach (Vertex current in polygon)
                {
                    float cd = EdgeDistance(current.P, rect, edge);
                    if ((cd >= 0) != (pd >= 0)) next.Add(Vertex.Lerp(previous, current, pd / (pd - cd)));
                    if (cd >= 0) next.Add(current);
                    previous = current; pd = cd;
                }
                polygon = next;
            }
            for (int i = 1; i + 1 < polygon.Count; i++)
            {
                Vertex p = polygon[0], q = polygon[i], r = polygon[i + 1]; p.P -= outputOrigin; q.P -= outputOrigin; r.P -= outputOrigin;
                d.Triangle(p, q, r);
            }
        }
        static float EdgeDistance(Vector3 p, Rect r, int edge) => edge == 0 ? p.x - r.xMin : edge == 1 ? r.xMax - p.x : edge == 2 ? p.z - r.yMin : r.yMax - p.z;
        public static List<Rect> OutsideLegacy(Rect tile, Rect legacy)
        {
            if (!tile.Overlaps(legacy)) return new List<Rect> { tile };
            float x0 = Mathf.Max(tile.xMin, legacy.xMin), x1 = Mathf.Min(tile.xMax, legacy.xMax), z0 = Mathf.Max(tile.yMin, legacy.yMin), z1 = Mathf.Min(tile.yMax, legacy.yMax);
            var result = new List<Rect>();
            AddRect(result, tile.xMin, tile.yMin, tile.xMax, z0); AddRect(result, tile.xMin, z1, tile.xMax, tile.yMax);
            AddRect(result, tile.xMin, z0, x0, z1); AddRect(result, x1, z0, tile.xMax, z1); return result;
        }
        static void AddRect(List<Rect> list, float x0, float z0, float x1, float z1) { if (x1 > x0 && z1 > z0) list.Add(Rect.MinMaxRect(x0, z0, x1, z1)); }
        public static Mesh Ribbons(S4WorldLandform field, Rect tile, bool water, float textureMeters)
        {
            var d = new Data(); var allowed = OutsideLegacy(tile, field.LegacyRect); Vector3 origin = new Vector3(tile.xMin, 0, tile.yMin);
            if (water)
            {
                var points = new List<Vector3>();
                int start = Mathf.FloorToInt((tile.yMin - 50) / 10), end = Mathf.CeilToInt((tile.yMax + 50) / 10);
                for (int i = start; i <= end; i++) points.Add(new Vector3(S4WorldLandform.RiverCenter(i * 10), S4WorldLandform.RiverY, i * 10));
                Ribbon(d, points.ToArray(), 38, field, true, textureMeters, allowed, origin);
                foreach (var place in field.Layout.pois) if (place.kind == "canal")
                {
                    float y = field.PlaceY(place.id) - 1.8f;
                    var a = new Vertex { P = new Vector3(place.x - 6, y, place.z - 34), N = Vector3.up, U = Vector2.zero };
                    var b = new Vertex { P = new Vector3(place.x - 6, y, place.z + 34), N = Vector3.up, U = Vector2.up * 68 / textureMeters };
                    var c = new Vertex { P = new Vector3(place.x + 6, y, place.z + 34), N = Vector3.up, U = new Vector2(12, 68) / textureMeters };
                    var e = new Vertex { P = new Vector3(place.x + 6, y, place.z - 34), N = Vector3.up, U = Vector2.right * 12 / textureMeters };
                    foreach (var rect in allowed) { AddClipped(d, a, b, c, rect, origin); AddClipped(d, a, c, e, rect, origin); }
                }
            }
            else foreach (var road in field.Roads) Ribbon(d, road.Points, road.Width, field, false, textureMeters, allowed, origin);
            return d.Finish(water ? "river-surface" : "road-surface");
        }
        static void Ribbon(Data d, Vector3[] points, float width, S4WorldLandform field, bool water, float meters, List<Rect> allowed, Vector3 origin)
        {
            for (int i = 1; i < points.Length; i++)
            {
                Vector3 a = points[i - 1], b = points[i];
                Vector3 ta = points[Mathf.Min(i, points.Length - 1)] - points[Mathf.Max(0, i - 2)], tb = points[Mathf.Min(i + 1, points.Length - 1)] - points[i - 1];
                Vector3 pa = new Vector3(-ta.z, 0, ta.x).normalized * width * .5f, pb = new Vector3(-tb.z, 0, tb.x).normalized * width * .5f;
                Vertex va = RibbonVertex(a - pa, field, water, meters), vb = RibbonVertex(b - pb, field, water, meters), vc = RibbonVertex(b + pb, field, water, meters), ve = RibbonVertex(a + pa, field, water, meters);
                if (!water) va.N = vb.N = vc.N = ve.N = Vector3.Cross(vc.P - va.P, vb.P - va.P).normalized;
                foreach (Rect rect in allowed)
                {
                    AddClipped(d, va, vc, vb, rect, origin); AddClipped(d, va, ve, vc, rect, origin);
                    if (!water)
                    {
                        Vertex ba = va, bb = vb, bc = vc, be = ve;
                        ba.P.y -= .35f; bb.P.y -= .35f; bc.P.y -= .35f; be.P.y -= .35f;
                        ba.N = bb.N = bc.N = be.N = Vector3.down;
                        AddClipped(d, ba, bb, bc, rect, origin); AddClipped(d, ba, bc, be, rect, origin);
                        AddClipped(d, va, vb, bb, rect, origin); AddClipped(d, va, bb, ba, rect, origin);
                        AddClipped(d, ve, be, bc, rect, origin); AddClipped(d, ve, bc, vc, rect, origin);
                    }
                }
            }
        }
        static Vertex RibbonVertex(Vector3 p, S4WorldLandform field, bool water, float meters)
        {
            p.y = water ? S4WorldLandform.RiverY : field.RoadSurface(p) + .025f;
            return new Vertex { P = p, N = water ? Vector3.up : field.Normal(p.x, p.z), U = new Vector2(p.x, p.z) / meters };
        }
        public static Bounds WorldBounds(Mesh mesh, Matrix4x4 matrix)
        {
            Bounds b = mesh.bounds; Vector3 center = matrix.MultiplyPoint3x4(b.center);
            Vector3 x = matrix.MultiplyVector(new Vector3(b.extents.x, 0, 0)), y = matrix.MultiplyVector(new Vector3(0, b.extents.y, 0)), z = matrix.MultiplyVector(new Vector3(0, 0, b.extents.z));
            return new Bounds(center, new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z)) * 2);
        }
    }
}
