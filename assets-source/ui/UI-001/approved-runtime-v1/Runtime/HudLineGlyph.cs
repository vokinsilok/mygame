using UnityEngine;
using UnityEngine.UI;

namespace DevGame.Presentation
{
    // Малые линейные пиктограммы HUD; не заменяют изображения предметов.
    public sealed class HudLineGlyph : MaskableGraphic
    {
        public int Kind;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); Vector2[] points;
            switch (Kind)
            {
                case 0: points = new[] { new Vector2(2, 13), new Vector2(14, 13), new Vector2(12, 7), new Vector2(4, 7), new Vector2(2, 13) }; break;
                case 1: points = new[] { new Vector2(8, 15), new Vector2(3, 6), new Vector2(4, 2), new Vector2(8, 0), new Vector2(12, 2), new Vector2(13, 6), new Vector2(8, 15) }; break;
                case 2: points = new[] { new Vector2(10, 15), new Vector2(3, 6), new Vector2(8, 6), new Vector2(6, 0), new Vector2(13, 10), new Vector2(8, 10), new Vector2(10, 15) }; break;
                default: points = new[] { new Vector2(5, 15), new Vector2(10, 15), new Vector2(10, 10), new Vector2(15, 10), new Vector2(15, 5), new Vector2(10, 5), new Vector2(10, 0), new Vector2(5, 0), new Vector2(5, 5), new Vector2(0, 5), new Vector2(0, 10), new Vector2(5, 10), new Vector2(5, 15) }; break;
            }
            var rect = rectTransform.rect;
            for (int i = 0; i < points.Length - 1; i++)
            {
                Vector2 a = rect.min + Vector2.Scale(points[i] / 16, rect.size), b = rect.min + Vector2.Scale(points[i + 1] / 16, rect.size);
                var n = (b - a).normalized; n = new Vector2(-n.y, n.x) * .6f;
                int start = mesh.currentVertCount; mesh.AddVert(a + n, color, Vector2.zero); mesh.AddVert(b + n, color, Vector2.zero); mesh.AddVert(b - n, color, Vector2.zero); mesh.AddVert(a - n, color, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
            }
        }
    }
}
