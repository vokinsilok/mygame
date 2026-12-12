using System;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.S3.Presentation
{
    // Схема разрешённых NAV отметок. Не читает сцену, чужие тела, лут или скрытые данные.
    sealed class S3OwnerMapTexture : IDisposable
    {
        const int Width = 256, Height = 192;
        const float HalfRange = 60;
        readonly Color32[] pixels = new Color32[Width * Height];
        float next;
        public Texture2D Texture { get; private set; }
        public void Update(JObject map, Vector3 own, float heading)
        {
            if (map == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1;
            if (Texture == null) Texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
                { name = "S3 разрешённая NAV схема", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var ground = new Color32(28, 31, 27, 255); var grid = new Color32(47, 51, 43, 255);
            for (int y = 0; y < Height; ++y) for (int x = 0; x < Width; ++x)
                pixels[y * Width + x] = x % 32 == 0 || y % 32 == 0 ? grid : ground;
            foreach (string field in new[] { "places", "notes", "groupMarks", "members" })
            {
                var rows = map[field] as JArray; if (rows == null) continue;
                var color = field == "members" ? new Color32(105, 160, 106, 255) : field == "places" ? new Color32(161, 153, 117, 255) : new Color32(202, 169, 91, 255);
                foreach (var row in rows)
                {
                    float? px = (float?)row["x"], pz = (float?)row["z"];
                    if (!px.HasValue || !pz.HasValue || !float.IsFinite(px.Value) || !float.IsFinite(pz.Value)) continue;
                    int x = Mathf.RoundToInt(Width * (.5f + (px.Value - own.x) / (HalfRange * 2)));
                    int y = Mathf.RoundToInt(Height * (.5f + (pz.Value - own.z) / (HalfRange * 2)));
                    if (x < 3 || x >= Width - 3 || y < 3 || y >= Height - 3) continue;
                    Dot(x, y, color, 2);
                }
            }
            var self = new Color32(228, 223, 195, 255);
            Dot(Width / 2, Height / 2, self, 3);
            float radians = heading * Mathf.Deg2Rad;
            for (int i = 4; i <= 13; i++) Dot(Width / 2 + Mathf.RoundToInt(Mathf.Sin(radians) * i), Height / 2 + Mathf.RoundToInt(Mathf.Cos(radians) * i), self, 1);
            Texture.SetPixels32(pixels); Texture.Apply(false, false);
        }
        void Dot(int x, int y, Color32 color, int radius)
        {
            for (int yy = y - radius; yy <= y + radius; yy++) for (int xx = x - radius; xx <= x + radius; xx++)
                if (xx >= 0 && xx < Width && yy >= 0 && yy < Height) pixels[yy * Width + xx] = color;
        }
        public void Dispose() { if (Texture != null) UnityEngine.Object.Destroy(Texture); Texture = null; }
    }
}
