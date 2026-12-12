using System;
using System.Collections.Generic;
using UnityEngine;

namespace DevGame.S4.WorldContent.Editor
{
    internal sealed class S4WorldLandform
    {
        public const float Origin = -10240, TileMeters = 640, Step = 5, RiverY = -7;
        public const int Count = 32, Cells = 128;
        public readonly HorizontalLayout Layout;
        public readonly Rect LegacyRect;
        public readonly List<WorldRoad> Roads = new List<WorldRoad>();
        readonly int seed;
        readonly float[,] legacy;
        readonly int legacyColumns, legacyRows;
        readonly Dictionary<string, float> placeHeights = new Dictionary<string, float>(StringComparer.Ordinal);
        readonly Dictionary<long, List<RoadSegment>> roadCells = new Dictionary<long, List<RoadSegment>>();
        readonly struct RoadSegment
        {
            public readonly Vector3 A, B;
            public RoadSegment(Vector3 a, Vector3 b) { A = a; B = b; }
        }

        public S4WorldLandform(HorizontalLayout layout, S4WorldAuthoringSettings settings, float[,] surveyedLegacy)
        {
            Layout = layout; seed = settings.Seed; LegacyRect = settings.LegacyGroundRect; legacy = surveyedLegacy;
            legacyRows = legacy.GetLength(0); legacyColumns = legacy.GetLength(1);
            foreach (var p in Layout.pois) placeHeights.Add(p.id, Raw(p.x, p.z));
            // Свой граф дорог: сквозные связи, петля промзоны и самостоятельные ответвления.
            string[] edges = {
                "zastava:farm", "farm:gas-station", "gas-station:warehouses", "warehouses:depot",
                "depot:rail-crossing", "rail-crossing:farm", "depot:quarry", "quarry:factory",
                "factory:canal", "canal:river-bridge", "river-bridge:station", "station:relay",
                "relay:laboratory", "laboratory:helipad", "helipad:earthworks", "earthworks:station",
                "zastava:sawmill", "sawmill:substation", "substation:camp", "camp:station",
                "sawmill:village", "village:ravine", "ravine:laboratory", "zastava:checkpoint",
                "checkpoint:water-tower", "water-tower:pump", "pump:gas-station", "pump:chapel"
            };
            foreach (string edge in edges)
            {
                string[] ids = edge.Split(':'); var a = Place(ids[0]); var b = Place(ids[1]);
                Vector2 from = new Vector2(a.x, a.z), to = new Vector2(b.x, b.z);
                // Новый мир начинается за сохранённым S3 маршрутом; сам маршрут не сплющивается.
                if (a.id == "zastava") from = new Vector2(0, 500);
                if (b.id == "zastava") to = new Vector2(0, 500);
                float fromY = a.kind == "bridge" ? placeHeights[a.id] : BaseShape(from.x, from.y);
                float toY = b.kind == "bridge" ? placeHeights[b.id] : BaseShape(to.x, to.y);
                Vector2 mainFrom = a.kind == "bridge" ? from + Vector2.right * Mathf.Sign(to.x - from.x) * 300 : from;
                Vector2 mainTo = b.kind == "bridge" ? to + Vector2.right * Mathf.Sign(from.x - to.x) * 300 : to;
                var points = new List<Vector3>();
                void AddRun(Vector2 start, Vector2 end, float startY, float endY, float bend)
                {
                    Vector2 direction = end - start, perpendicular = new Vector2(-direction.y, direction.x).normalized;
                    int segments = Mathf.Max(2, Mathf.CeilToInt(direction.magnitude / 8));
                    for (int i = points.Count == 0 ? 0 : 1; i <= segments; i++)
                    {
                        float t = i / (float)segments;
                        Vector2 p = Vector2.Lerp(start, end, t) + perpendicular * (Mathf.Sin(t * Mathf.PI) * bend);
                        points.Add(new Vector3(p.x, Mathf.Max(Mathf.Lerp(startY, endY, Smooth(t)), RiverY + 3.5f), p.y));
                    }
                }
                if (a.kind == "bridge") AddRun(from, mainFrom, fromY, fromY, 0);
                float bendAmount = Mathf.Min(140, (mainTo - mainFrom).magnitude * .12f) * (Hash(ids[0].Length * 31, ids[1].Length) * 2 - 1);
                AddRun(mainFrom, mainTo, fromY, toY, bendAmount);
                if (b.kind == "bridge") AddRun(mainTo, to, toY, toY, 0);
                Roads.Add(new WorldRoad { Id = "road-" + ids[0] + "-" + ids[1], Points = points.ToArray(),
                    Width = a.kind == "hub" || b.kind == "hub" ? 7 : 5 });
            }
            foreach (var road in Roads) for (int i = 1; i < road.Points.Length; i++)
            {
                var segment = new RoadSegment(road.Points[i - 1], road.Points[i]);
                for (int x = Mathf.FloorToInt((Mathf.Min(segment.A.x, segment.B.x) - 20) / 128); x <= Mathf.FloorToInt((Mathf.Max(segment.A.x, segment.B.x) + 20) / 128); x++)
                    for (int z = Mathf.FloorToInt((Mathf.Min(segment.A.z, segment.B.z) - 20) / 128); z <= Mathf.FloorToInt((Mathf.Max(segment.A.z, segment.B.z) + 20) / 128); z++)
                    {
                        long key = CellKey(x, z);
                        if (!roadCells.TryGetValue(key, out var list)) roadCells.Add(key, list = new List<RoadSegment>());
                        list.Add(segment);
                    }
            }
        }
        public HorizontalPlace Place(string id)
        {
            foreach (var p in Layout.pois) if (p.id == id) return p;
            throw new InvalidOperationException("S4_UNKNOWN_PLACE " + id);
        }
        public float PlaceY(string id) => placeHeights[id];
        public float Height(float x, float z)
        {
            if (x >= LegacyRect.xMin && x <= LegacyRect.xMax && z >= LegacyRect.yMin && z <= LegacyRect.yMax) return LegacySample(x, z);
            float y = BaseShape(x, z), bestDistance = 18, roadY = y;
            if (roadCells.TryGetValue(CellKey(Mathf.FloorToInt(x / 128), Mathf.FloorToInt(z / 128)), out var candidates))
            {
                foreach (var segment in candidates)
                {
                    Vector3 a = segment.A, b = segment.B;
                    if (x < Mathf.Min(a.x, b.x) - 18 || x > Mathf.Max(a.x, b.x) + 18 ||
                        z < Mathf.Min(a.z, b.z) - 18 || z > Mathf.Max(a.z, b.z) + 18) continue;
                    float t = SegmentT(x, z, a, b);
                    Vector3 p = Vector3.Lerp(a, b, t);
                    float distance = Vector2.Distance(new Vector2(x, z), new Vector2(p.x, p.z));
                    if (distance < bestDistance) { bestDistance = distance; roadY = RoadGrade(x, z, p.y); }
                }
            }
            float channel = 1 - Smooth(Mathf.InverseLerp(20, 220, Mathf.Abs(x - RiverCenter(z))));
            if (bestDistance < 18) y = Mathf.Lerp(y, roadY, (1 - Smooth(Mathf.InverseLerp(4.5f, 18, bestDistance))) * (1 - channel));
            return y;
        }
        float BaseShape(float x, float z)
        {
            float y = Plateau(x, z);
            foreach (var p in Layout.pois)
            {
                if (p.kind == "ravine")
                {
                    float across = 1 - Smooth(Mathf.InverseLerp(8, 42, Mathf.Abs(x - p.x)));
                    float along = 1 - Smooth(Mathf.InverseLerp(60, 150, Mathf.Abs(z - p.z)));
                    y -= 13 * across * along;
                }
                if (p.kind == "canal")
                {
                    float across = 1 - Smooth(Mathf.InverseLerp(6, 19, Mathf.Abs(x - p.x)));
                    float along = 1 - Smooth(Mathf.InverseLerp(35, 55, Mathf.Abs(z - p.z)));
                    y = Mathf.Lerp(y, placeHeights[p.id] - 4, across * along);
                }
            }
            float dx = Mathf.Max(LegacyRect.xMin - x, 0, x - LegacyRect.xMax);
            float dz = Mathf.Max(LegacyRect.yMin - z, 0, z - LegacyRect.yMax);
            float distanceToLegacy = Mathf.Sqrt(dx * dx + dz * dz);
            if (distanceToLegacy < 800)
            {
                float sourceY = LegacySample(Mathf.Clamp(x, LegacyRect.xMin, LegacyRect.xMax), Mathf.Clamp(z, LegacyRect.yMin, LegacyRect.yMax));
                y = Mathf.Lerp(sourceY, y, Smooth(distanceToLegacy / 800));
            }
            float riverDistance = Mathf.Abs(x - RiverCenter(z));
            // Русло прорезано ниже дороги: мост/эстакада имеют собственную настоящую коллизию.
            float riverWeight = 1 - Smooth(Mathf.InverseLerp(20, 220, riverDistance));
            float bed = RiverY - 3 + Noise(x / 36, z / 36) * .65f;
            y = Mathf.Lerp(y, bed, riverWeight);
            return y;
        }
        public Vector3 Normal(float x, float z)
        {
            const float d = .25f;
            return new Vector3(Height(x - d, z) - Height(x + d, z), 2 * d,
                Height(x, z - d) - Height(x, z + d)).normalized;
        }
        public float RoadSurface(Vector3 point)
        {
            // Непрерывная инженерная отметка из road graph, в том числе над руслом и береговыми скатами.
            return RoadGrade(point.x, point.z, point.y);
        }
        float RoadGrade(float x, float z, float y)
        {
            float dx = Mathf.Max(LegacyRect.xMin - x, 0, x - LegacyRect.xMax), dz = Mathf.Max(LegacyRect.yMin - z, 0, z - LegacyRect.yMax);
            float distance = Mathf.Sqrt(dx * dx + dz * dz);
            if (distance >= 25) return y;
            return Mathf.Lerp(LegacySample(Mathf.Clamp(x, LegacyRect.xMin, LegacyRect.xMax), Mathf.Clamp(z, LegacyRect.yMin, LegacyRect.yMax)), y, Smooth(distance / 25));
        }
        public bool InLegacy(float x, float z) => x > LegacyRect.xMin && x < LegacyRect.xMax && z > LegacyRect.yMin && z < LegacyRect.yMax;
        // Собственный плавный изгиб обходит сохранённую дорогу S3 до Z440; мост Z7200 остаётся на прежней оси.
        public static float RiverCenter(float z) => 560 * Mathf.Sin((z - 7200) / 1850) + 210 * Mathf.Sin((z - 7200) / 720)
            + 120 * Mathf.Exp(-Mathf.Pow((z - 200) / 900, 2));
        public bool SuitableVegetation(float x, float z)
        {
            if (Mathf.Abs(x - RiverCenter(z)) < 90 || Height(x, z) < RiverY + 2 || Normal(x, z).y < .87f) return false;
            foreach (var p in Layout.pois) if (Vector2.Distance(new Vector2(x, z), new Vector2(p.x, p.z)) < 115) return false;
            if (roadCells.TryGetValue(CellKey(Mathf.FloorToInt(x / 128), Mathf.FloorToInt(z / 128)), out var candidates)) foreach (var segment in candidates)
            {
                var a = segment.A; var b = segment.B;
                if (x < Mathf.Min(a.x, b.x) - 12 || x > Mathf.Max(a.x, b.x) + 12 || z < Mathf.Min(a.z, b.z) - 12 || z > Mathf.Max(a.z, b.z) + 12) continue;
                var q = Vector3.Lerp(a, b, SegmentT(x, z, a, b));
                if (Vector2.Distance(new Vector2(x, z), new Vector2(q.x, q.z)) < 12) return false;
            }
            return !LegacyRect.Overlaps(new Rect(x - 8, z - 8, 16, 16));
        }
        public float Hash(int x, int z)
        {
            unchecked { uint h = (uint)(x * 374761393 + z * 668265263 + seed * 1442695041); h = (h ^ (h >> 13)) * 1274126177u; return (h ^ (h >> 16)) / (float)uint.MaxValue; }
        }
        public float Biome(float x, float z) => Noise(x / 460 + 90, z / 460 - 40);
        float Raw(float x, float z)
        {
            float warpedX = x + (Noise(x / 1800, z / 1800) - .5f) * 420;
            float warpedZ = z + (Noise(x / 1800 + 31, z / 1800 - 16) - .5f) * 420;
            float broad = Noise(warpedX / 3200, warpedZ / 3200) * 108 + Noise(warpedX / 970, warpedZ / 970) * 31;
            float ridge = Mathf.Pow(1 - Mathf.Abs(Noise(x / 650 + 80, z / 650) * 2 - 1), 3) * 18;
            return 10 + broad + ridge + (Noise(x / 150, z / 150) - .5f) * 7 + (Noise(x / 26, z / 26) - .5f) * 1.2f;
        }
        float Plateau(float x, float z)
        {
            float y = Raw(x, z);
            foreach (var p in Layout.pois)
            {
                if (p.id == "zastava" || p.kind == "bridge" || p.kind == "ravine" || p.kind == "canal") continue;
                float d = Vector2.Distance(new Vector2(x, z), new Vector2(p.x, p.z));
                float radius = p.kind == "hub" ? 95 : p.kind == "factory" || p.kind == "village" ? 85 : 65;
                if (d < radius + 100) y = Mathf.Lerp(placeHeights[p.id], y, Smooth(Mathf.InverseLerp(radius, radius + 100, d)));
                if (p.kind == "quarry" && d < 64)
                {
                    // Три широкие добычные террасы с плавными скатами; подъезд идёт снаружи чаши.
                    float terrace = Mathf.Floor(d / 18) * 3;
                    y -= Mathf.Lerp(12 - terrace, 0, Smooth(Mathf.InverseLerp(52, 64, d)));
                }
                if (p.kind == "earthworks" && d < 60) y += Mathf.Sin((x - p.x) * .11f) * 1.6f * (1 - Smooth(d / 60));
            }
            return y;
        }
        float Noise(float x, float z)
        {
            int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z); float tx = Smooth(x - ix), tz = Smooth(z - iz);
            return Mathf.Lerp(Mathf.Lerp(Hash(ix, iz), Hash(ix + 1, iz), tx), Mathf.Lerp(Hash(ix, iz + 1), Hash(ix + 1, iz + 1), tx), tz);
        }
        float LegacySample(float x, float z)
        {
            float gx = (x - LegacyRect.xMin) / Step, gz = (z - LegacyRect.yMin) / Step;
            int ix = Mathf.Clamp(Mathf.FloorToInt(gx), 0, legacyColumns - 2), iz = Mathf.Clamp(Mathf.FloorToInt(gz), 0, legacyRows - 2);
            return Mathf.Lerp(Mathf.Lerp(legacy[iz, ix], legacy[iz, ix + 1], gx - ix),
                Mathf.Lerp(legacy[iz + 1, ix], legacy[iz + 1, ix + 1], gx - ix), gz - iz);
        }
        static float SegmentT(float x, float z, Vector3 a, Vector3 b)
        {
            float dx = b.x - a.x, dz = b.z - a.z;
            return Mathf.Clamp01(((x - a.x) * dx + (z - a.z) * dz) / Mathf.Max(.0001f, dx * dx + dz * dz));
        }
        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }
        static long CellKey(int x, int z) => ((long)x << 32) ^ (uint)z;
    }
}
