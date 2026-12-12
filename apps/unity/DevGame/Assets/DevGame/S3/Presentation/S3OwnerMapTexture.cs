using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S3.Presentation
{
    // Renders only the map projection already authorised for this owner.
    // The grid is a distance reference, not invented terrain or discovered objects.
    sealed class S3OwnerMapTexture : IDisposable
    {
        const int Width = 320, Height = 220;
        const float MetresAcross = 120;
        readonly Color32[] pixels = new Color32[Width * Height];
        Texture2D texture;
        struct PublicShape { public Bounds Bounds; public bool Building; }
        PublicShape[] publicShapes;
        float nextUpdate;
        double mapNow;
        float mapSample;
        public Texture Texture => texture;
        public string Label { get; private set; } = "Север ↑ · 120 м";

        public void Update(JObject projection, Vector3 position, float heading)
        {
            long updated = Unix(projection?["updated"]);
            if (projection == null || updated <= 0) { Dispose(); return; }
            // Advance from server UTC using elapsed local time, never from the client's wall clock.
            // An older/replayed snapshot cannot restart a visible countdown.
            mapNow = Math.Max(updated, mapNow + Math.Max(0, Time.unscaledTime - mapSample));
            mapSample = Time.unscaledTime;
            if (Time.unscaledTime < nextUpdate && texture != null) return;
            nextUpdate = Time.unscaledTime + .25f;
            if (texture == null)
            {
                texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
                { name = "Owner authorised map", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            }
            float scale = Width / MetresAcross;
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    float worldX = position.x + (x - Width * .5f) / scale;
                    float worldZ = position.z + (y - Height * .5f) / scale;
                    bool line = Mathf.Repeat(worldX, 20) < .45f || Mathf.Repeat(worldZ, 20) < .45f;
                    pixels[y * Width + x] = line ? new Color32(66, 77, 64, 245) : new Color32(36, 46, 37, 245);
                }
            PublicGeometry(position, scale);
            LifeGeometry(projection, position, scale, (long)mapNow);
            Points(projection["places"] as JArray, position, scale, new Color32(207, 195, 142, 255), 4);
            Points(projection["notes"] as JArray, position, scale, new Color32(192, 185, 154, 255), 3);
            Points(projection["groupMarks"] as JArray, position, scale, new Color32(176, 194, 128, 255), 4);
            Points(projection["members"] as JArray, position, scale, new Color32(133, 184, 121, 255), 3);
            DeathPoint(projection["lastDeath"] as JObject, position, scale);
            float radians = heading * Mathf.Deg2Rad;
            Vector2 forward = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            Vector2 right = new Vector2(forward.y, -forward.x);
            Vector2 centre = new Vector2(Width * .5f, Height * .5f);
            Vector2 tip = centre + forward * 8, left = centre - forward * 5 - right * 5, rear = centre - forward * 5 + right * 5;
            for (int y = Height / 2 - 10; y <= Height / 2 + 10; y++)
                for (int x = Width / 2 - 10; x <= Width / 2 + 10; x++)
                    if (Inside(new Vector2(x, y), tip, left, rear)) Put(x, y, new Color32(239, 231, 190, 255));
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
        }

        void LifeGeometry(JObject projection, Vector3 origin, float scale, long now)
        {
            var zones = projection["nlrZones"] as JArray;
            int active = 0;
            if (zones != null)
                for (int i = 0; i < Math.Min(zones.Count, 64); i++)
                {
                    var zone = zones[i] as JObject;
                    if (zone == null || Unix(zone["active"]) > now || Unix(zone["expires"]) <= now) continue;
                    ++active;
                    Zone(zone, origin, scale, new Color32(191, 92, 75, 255), true);
                }
            var death = projection["lastDeath"] as JObject;
            bool pending = death?["state"]?.ToString() == "pending";
            long remaining = Math.Max(0, Unix(death?["expires"]) - now);
            if (death != null && (pending || remaining == 0))
                Zone(death, origin, scale, pending ? new Color32(218, 174, 98, 255) : new Color32(142, 139, 128, 255), false);
            string status = death == null ? "120 м" : pending ? "† NLR: ожидание" : remaining > 0 ? "† " + TimeLeft(remaining) : "† NLR истёк";
            Label = "С ↑ · " + status + (active > 0 ? " · NLR " + active : "");
            if ((bool?)projection["lastDeathHasMore"] == true || (bool?)projection["pages"]?["nlrZones"]?["hasMore"] == true) Label += " · неполно";
        }

        void Zone(JObject zone, Vector3 origin, float scale, Color32 colour, bool active)
        {
            if (!Coordinate(zone["x"], out float worldX) || !Coordinate(zone["z"], out float worldZ)
                || !Coordinate(zone["radius"], out float radius) || radius <= 0 || radius > 300) return;
            float cx = Width * .5f + (worldX - origin.x) * scale, cy = Height * .5f + (worldZ - origin.z) * scale;
            float radiusPixels = radius * scale, squared = radiusPixels * radiusPixels;
            int minX = Mathf.Max(0, Mathf.FloorToInt(cx - radiusPixels - 2)), maxX = Mathf.Min(Width - 1, Mathf.CeilToInt(cx + radiusPixels + 2));
            int minY = Mathf.Max(0, Mathf.FloorToInt(cy - radiusPixels - 2)), maxY = Mathf.Min(Height - 1, Mathf.CeilToInt(cy + radiusPixels + 2));
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    float dx = x - cx, dy = y - cy, distance = dx * dx + dy * dy;
                    int index = y * Width + x;
                    if (active && distance < squared)
                    {
                        var old = pixels[index];
                        pixels[index] = new Color32((byte)((old.r * 7 + colour.r) / 8), (byte)((old.g * 7 + colour.g) / 8), (byte)((old.b * 7 + colour.b) / 8), 245);
                    }
                    if (Mathf.Abs(distance - squared) <= radiusPixels * 2 && (active || (x + y) % 8 < 4)) pixels[index] = colour;
                }
        }

        void DeathPoint(JObject death, Vector3 origin, float scale)
        {
            if (death == null || !Coordinate(death["x"], out float worldX) || !Coordinate(death["z"], out float worldZ)) return;
            int x = Mathf.Clamp(Mathf.RoundToInt(Width * .5f + (worldX - origin.x) * scale), 7, Width - 8);
            int y = Mathf.Clamp(Mathf.RoundToInt(Height * .5f + (worldZ - origin.z) * scale), 7, Height - 8);
            var colour = new Color32(246, 205, 166, 255);
            for (int d = -5; d <= 5; d++) Put(x, y + d, colour);
            for (int d = -3; d <= 3; d++) Put(x + d, y + 2, colour);
        }

        static long Unix(JToken value) => long.TryParse(value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long seconds) ? seconds : 0;
        static string TimeLeft(long seconds) => (seconds / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (seconds % 60).ToString("00", CultureInfo.InvariantCulture);

        void PublicGeometry(Vector3 origin, float scale)
        {
            if (publicShapes == null)
            {
                var yard = GameObject.Find("S3 · одобренный участок VIS-v1");
                if (yard == null) return;
                var shapes = new System.Collections.Generic.List<PublicShape>();
                foreach (var renderer in yard.GetComponentsInChildren<MeshRenderer>(true))
                {
                    bool building = renderer.name.StartsWith("GEO_Building_Wall", StringComparison.Ordinal);
                    bool road = renderer.name == "GEO_Ground_Road" || renderer.name == "GEO_Ground_GateApproach";
                    if (building || road) shapes.Add(new PublicShape { Bounds = renderer.bounds, Building = building });
                }
                publicShapes = shapes.ToArray();
            }
            // Only the fixed public yard geometry enters the basemap; no NPCs,
            // resources, characters, corpses or dynamic hidden objects.
            foreach (var shape in publicShapes)
            {
                int minX = Mathf.Clamp(Mathf.FloorToInt(Width * .5f + (shape.Bounds.min.x - origin.x) * scale), 0, Width);
                int maxX = Mathf.Clamp(Mathf.CeilToInt(Width * .5f + (shape.Bounds.max.x - origin.x) * scale), 0, Width);
                int minY = Mathf.Clamp(Mathf.FloorToInt(Height * .5f + (shape.Bounds.min.z - origin.z) * scale), 0, Height);
                int maxY = Mathf.Clamp(Mathf.CeilToInt(Height * .5f + (shape.Bounds.max.z - origin.z) * scale), 0, Height);
                Color32 colour = shape.Building ? new Color32(132, 129, 112, 255) : new Color32(91, 86, 68, 255);
                for (int y = minY; y < maxY; y++) for (int x = minX; x < maxX; x++) Put(x, y, colour);
            }
        }

        void Points(JArray points, Vector3 origin, float scale, Color32 colour, int radius)
        {
            if (points == null) return;
            int count = Math.Min(points.Count, 200);
            for (int i = 0; i < count; i++)
            {
                var point = points[i] as JObject;
                if (point == null || !Coordinate(point["x"], out float worldX) || !Coordinate(point["z"], out float worldZ)) continue;
                int x = Mathf.RoundToInt(Width * .5f + (worldX - origin.x) * scale);
                int y = Mathf.RoundToInt(Height * .5f + (worldZ - origin.z) * scale);
                if (x < -radius || x >= Width + radius || y < -radius || y >= Height + radius) continue;
                for (int dy = -radius; dy <= radius; dy++)
                    for (int dx = -radius; dx <= radius; dx++)
                        if (Math.Abs(dx) + Math.Abs(dy) <= radius) Put(x + dx, y + dy, colour);
            }
        }

        static bool Coordinate(JToken token, out float value)
        {
            value = 0;
            return token != null && float.TryParse(token.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !float.IsNaN(value) && !float.IsInfinity(value) && Mathf.Abs(value) < 1000000;
        }
        static float Side(Vector2 p, Vector2 a, Vector2 b) => (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
        static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float x = Side(p, a, b), y = Side(p, b, c), z = Side(p, c, a);
            return !((x < 0 || y < 0 || z < 0) && (x > 0 || y > 0 || z > 0));
        }
        void Put(int x, int y, Color32 colour)
        { if (x >= 0 && x < Width && y >= 0 && y < Height) pixels[y * Width + x] = colour; }
        public void Dispose()
        {
            if (texture != null) UnityEngine.Object.Destroy(texture);
            texture = null;
            publicShapes = null;
            nextUpdate = 0;
            mapNow = 0;
            mapSample = Time.unscaledTime;
            Label = "Север ↑ · 120 м";
        }
    }
}
