using UnityEngine;
using UnityEngine.UI;

namespace DevGame.Presentation
{
    // Авторская условная схема, не портрет/модель персонажа и не отображение надетого контента.
    public sealed class EquipmentDiagram : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            for (int i = 1; i < 8; i++)
                Quad(mesh, i / 8f - .001f, .05f, i / 8f + .001f, .95f, new Color(.2f, .23f, .23f, .5f));
            var ink = new Color(.44f, .47f, .44f, .7f);
            var edge = new Color(.59f, .56f, .46f, .8f);
            Ellipse(mesh, .5f, .85f, .066f, .085f, ink);
            Polygon(mesh, ink, new Vector2(.41f, .74f), new Vector2(.59f, .74f), new Vector2(.63f, .52f), new Vector2(.57f, .40f), new Vector2(.43f, .40f), new Vector2(.37f, .52f));
            Polygon(mesh, ink, new Vector2(.39f, .73f), new Vector2(.34f, .69f), new Vector2(.27f, .41f), new Vector2(.32f, .38f), new Vector2(.40f, .58f));
            Polygon(mesh, ink, new Vector2(.61f, .73f), new Vector2(.66f, .69f), new Vector2(.73f, .41f), new Vector2(.68f, .38f), new Vector2(.60f, .58f));
            Polygon(mesh, ink, new Vector2(.43f, .39f), new Vector2(.49f, .39f), new Vector2(.48f, .08f), new Vector2(.38f, .08f));
            Polygon(mesh, ink, new Vector2(.51f, .39f), new Vector2(.57f, .39f), new Vector2(.62f, .08f), new Vector2(.52f, .08f));
            Quad(mesh, .44f, .49f, .56f, .70f, edge);
            Quad(mesh, .39f, .44f, .61f, .455f, edge);
        }
        void Quad(VertexHelper mesh, float x0, float y0, float x1, float y1, Color tint)
        { Polygon(mesh, tint, new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1)); }
        void Ellipse(VertexHelper mesh, float cx, float cy, float rx, float ry, Color tint)
        {
            var points = new Vector2[20];
            for (int i = 0; i < points.Length; i++) { float a = i * Mathf.PI * 2 / points.Length; points[i] = new Vector2(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry); }
            Polygon(mesh, tint, points);
        }
        void Polygon(VertexHelper mesh, Color tint, params Vector2[] points)
        {
            var rect = rectTransform.rect; int start = mesh.currentVertCount;
            foreach (var point in points) mesh.AddVert(new Vector3(rect.xMin + point.x * rect.width, rect.yMin + point.y * rect.height), tint, Vector2.zero);
            for (int i = 1; i < points.Length - 1; i++) mesh.AddTriangle(start, start + i, start + i + 1);
        }
    }
}
