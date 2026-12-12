using UnityEngine;
using UnityEngine.UI;

namespace DevGame.Presentation
{
    // Только публичная геометрия территории. Не текстура карты и не генератор игрового контента.
    public sealed class TerritoryFootprintGraphic : MaskableGraphic
    {
        public bool Box;
        public Color Border = new Color32(37, 184, 121, 255);
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); var rect = GetPixelAdjustedRect();
            if (rect.width <= 0 || rect.height <= 0) return;
            int segments = Box ? 4 : 48;
            Vector2 center = rect.center;
            float innerWidth = Mathf.Max(0, rect.width / 2 - 1.5f), innerHeight = Mathf.Max(0, rect.height / 2 - 1.5f);
            var vertex = UIVertex.simpleVert; vertex.color = color;
            vertex.position = center; mesh.AddVert(vertex);
            for (int i = 0; i <= segments; i++)
            {
                Vector2 point = Point(i, segments);
                vertex.position = center + new Vector2(point.x * rect.width / 2, point.y * rect.height / 2); mesh.AddVert(vertex);
            }
            for (int i = 0; i < segments; i++) mesh.AddTriangle(0, i + 1, i + 2);
            for (int i = 0; i < segments; i++)
            {
                Vector2 a = Point(i, segments), b = Point(i + 1, segments); int index = mesh.currentVertCount;
                vertex.color = Border;
                vertex.position = center + new Vector2(a.x * rect.width / 2, a.y * rect.height / 2); mesh.AddVert(vertex);
                vertex.position = center + new Vector2(b.x * rect.width / 2, b.y * rect.height / 2); mesh.AddVert(vertex);
                vertex.position = center + new Vector2(b.x * innerWidth, b.y * innerHeight); mesh.AddVert(vertex);
                vertex.position = center + new Vector2(a.x * innerWidth, a.y * innerHeight); mesh.AddVert(vertex);
                mesh.AddTriangle(index, index + 1, index + 2); mesh.AddTriangle(index, index + 2, index + 3);
            }
        }
        Vector2 Point(int index, int segments)
        {
            if (Box)
            {
                switch (index % 4) { case 0: return new Vector2(-1, -1); case 1: return new Vector2(-1, 1); case 2: return new Vector2(1, 1); default: return new Vector2(1, -1); }
            }
            float angle = index * Mathf.PI * 2 / segments;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
    }
}
