using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DevGame.Presentation
{
    // Рисует только переданные открытые линии/метки. Никакого поиска персонажей/противников в сцене.
    public sealed class MapGraphic : MaskableGraphic, IPointerClickHandler
    {
        public event Action<Vector2> Picked;
        NavigationSnapshot model;
        bool positionsWereFresh;
        internal void Apply(NavigationSnapshot snapshot) { model = snapshot; positionsWereFresh = model.PositionsFresh && DraftUi.Writable(model.State) && Time.unscaledTime <= model.PositionsValidUntilUnscaledTime; SetVerticesDirty(); }
        void Update()
        {
            if (!positionsWereFresh || model == null || Time.unscaledTime <= model.PositionsValidUntilUnscaledTime) return;
            positionsWereFresh = false; SetVerticesDirty();
        }
        public void OnPointerClick(PointerEventData data)
        {
            if (!ValidBounds() || !RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, data.position, data.pressEventCamera, out var p)) return;
            var rect = rectTransform.rect;
            float x = Mathf.InverseLerp(rect.xMin, rect.xMax, p.x), y = Mathf.InverseLerp(rect.yMin, rect.yMax, p.y);
            Picked?.Invoke(new Vector2(Mathf.Lerp(model.MinX, model.MaxX, x), Mathf.Lerp(model.MinZ, model.MaxZ, y)));
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); if (!ValidBounds()) return;
            var r = rectTransform.rect;
            for (int i = 1; i < 10; i++)
            {
                float u = i / 10f;
                Line(mesh, new Vector2(r.xMin + u * r.width, r.yMin), new Vector2(r.xMin + u * r.width, r.yMax), .65f, new Color(.22f, .27f, .27f, .7f));
                Line(mesh, new Vector2(r.xMin, r.yMin + u * r.height), new Vector2(r.xMax, r.yMin + u * r.height), .65f, new Color(.22f, .27f, .27f, .7f));
            }
            foreach (var road in model.Roads ?? Array.Empty<MapRoadSnapshot>())
            {
                if (road?.Points == null) continue;
                for (int i = 1; i < road.Points.Length; i++)
                    if (Inside(road.Points[i - 1].x, road.Points[i - 1].y) && Inside(road.Points[i].x, road.Points[i].y))
                        Line(mesh, Point(road.Points[i - 1].x, road.Points[i - 1].y), Point(road.Points[i].x, road.Points[i].y), 3, PresentationTheme.Muted);
            }
            foreach (var marker in model.Markers ?? Array.Empty<MapMarkerSnapshot>())
            {
                if (!Visible(marker)) continue; var point = Point(marker.X, marker.Z);
                var tint = marker.Kind == MapMarkerKind.GroupMember ? new Color(.53f, .73f, .64f) : marker.Kind == MapMarkerKind.Place ? PresentationTheme.Ink : PresentationTheme.Amber;
                float size = marker.Destination ? 8 : 5;
                Line(mesh, point + new Vector2(-size, 0), point + new Vector2(size, 0), 3, tint);
                Line(mesh, point + new Vector2(0, -size), point + new Vector2(0, size), 3, tint);
            }
            if (model.HasOwnPosition && model.PositionsFresh && DraftUi.Writable(model.State) && Time.unscaledTime <= model.PositionsValidUntilUnscaledTime && Inside(model.OwnX, model.OwnZ))
            { var p = Point(model.OwnX, model.OwnZ); Line(mesh, p + new Vector2(-7, -7), p + new Vector2(7, 7), 3, PresentationTheme.Ink); Line(mesh, p + new Vector2(-7, 7), p + new Vector2(7, -7), 3, PresentationTheme.Ink); }
        }
        internal bool Visible(MapMarkerSnapshot marker)
        {
            if (marker == null || !Inside(marker.X, marker.Z)) return false;
            if ((marker.Kind == MapMarkerKind.GroupMark || marker.Kind == MapMarkerKind.GroupMember) && !model.GroupAccess) return false;
            return marker.Kind != MapMarkerKind.GroupMember || (DraftUi.Writable(model.State) && model.PositionsFresh && Time.unscaledTime <= model.PositionsValidUntilUnscaledTime);
        }
        bool ValidBounds() => model != null && Finite(model.MinX) && Finite(model.MaxX) && Finite(model.MinZ) && Finite(model.MaxZ) && model.MaxX > model.MinX && model.MaxZ > model.MinZ;
        bool Inside(float x, float z) => ValidBounds() && Finite(x) && Finite(z) && x >= model.MinX && x <= model.MaxX && z >= model.MinZ && z <= model.MaxZ;
        Vector2 Point(float x, float z) { var r = rectTransform.rect; return new Vector2(Mathf.Lerp(r.xMin, r.xMax, Mathf.InverseLerp(model.MinX, model.MaxX, x)), Mathf.Lerp(r.yMin, r.yMax, Mathf.InverseLerp(model.MinZ, model.MaxZ, z))); }
        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static void Line(VertexHelper mesh, Vector2 a, Vector2 b, float thickness, Color tint)
        {
            if (a == b) return;
            var n = new Vector2(-(b - a).y, (b - a).x).normalized * thickness / 2; int i = mesh.currentVertCount;
            mesh.AddVert(a - n, tint, Vector2.zero); mesh.AddVert(a + n, tint, Vector2.zero); mesh.AddVert(b + n, tint, Vector2.zero); mesh.AddVert(b - n, tint, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2); mesh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
