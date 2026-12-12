using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;

namespace DevGame.Presentation
{
    [Serializable] public sealed class NavigationHudSnapshot
    {
        public NavigationSnapshot Map = new NavigationSnapshot();
        public bool Visible = true, HasHeading, HasTarget, TargetFresh, TargetRequiresGroup;
        public string TargetCaption = "", TargetGroupScope = "";
        public float HeadingDegrees, TargetBearingDegrees, TargetDistanceMeters;
    }
    // Дополнительный неинтерактивный HUD, не меняет замороженный GameplayPresentation.
    public sealed class NavigationHudPresentation : MonoBehaviour
    {
        RectTransform root, mini; AspectRatioFitter mapFit; MapGraphic map; TextMeshProUGUI heading, target;
        NavigationHudSnapshot model = new NavigationHudSnapshot();
        bool occluded, expired;
        public void Initialize(RectTransform canvas, TMP_FontAsset cyrillicFont)
        {
            if (root != null) throw new InvalidOperationException("Navigation HUD already initialized.");
            if (canvas == null || canvas.GetComponentInParent<Canvas>() == null || cyrillicFont == null) throw new ArgumentException("Navigation HUD requires gameplay canvas and font.");
            root = T.Rect("NavigationHUD", canvas, Vector2.zero, Vector2.one);
            mini = T.Rect("MiniMap", root, new Vector2(.83f, .73f), new Vector2(.98f, .965f));
            T.Panel(mini, T.Back).raycastTarget = false; mini.gameObject.AddComponent<RectMask2D>();
            var mapRect = T.Rect("Map", mini, Vector2.zero, Vector2.one, new Vector2(8, 8), new Vector2(8, 8));
            mapFit = mapRect.gameObject.AddComponent<AspectRatioFitter>(); mapFit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            map = mapRect.gameObject.AddComponent<MapGraphic>(); map.raycastTarget = false;
            heading = T.Text(T.Rect("Heading", root, new Vector2(.42f, .955f), new Vector2(.58f, .99f)), cyrillicFont, "", 20); heading.alignment = TextAlignmentOptions.Center;
            target = T.Text(T.Rect("Target", root, new Vector2(.32f, .91f), new Vector2(.68f, .952f)), cyrillicFont, "", 20); target.alignment = TextAlignmentOptions.Center;
            root.SetAsFirstSibling(); Apply(model);
        }
        public void Apply(NavigationHudSnapshot snapshot)
        {
            if (root == null) throw new InvalidOperationException("Initialize navigation HUD first.");
            model = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
            if (model.Map == null) throw new ArgumentException("Navigation HUD snapshot requires a map.");
            float width = model.Map.MaxX - model.Map.MinX, height = model.Map.MaxZ - model.Map.MinZ;
            mapFit.aspectRatio = MapGraphic.Finite(width) && MapGraphic.Finite(height) && width > 0 && height > 0 && MapGraphic.Finite(width / height) ? width / height : 1;
            map.Apply(model.Map); expired = !Fresh(); Render();
        }
        public void SetOccluded(bool value) { occluded = value; if (root != null) Render(); }
        void OnDisable() { if (root != null) root.gameObject.SetActive(false); }
        void OnEnable() { if (root != null) Render(); }
        void Update() { if (root == null || expired || Fresh()) return; expired = true; Render(); }
        void Render()
        {
            bool visible = !occluded && model.Visible && model.Map.MiniMapVisible;
            root.gameObject.SetActive(visible); if (!visible) return;
            heading.text = model.HasHeading && Fresh() && MapGraphic.Finite(model.HeadingDegrees) ? "АЗИМУТ  " + Mathf.Repeat(model.HeadingDegrees, 360).ToString("0") + "°" : "АЗИМУТ  Н/Д";
            bool groupAllowed = !model.TargetRequiresGroup || model.Map.GroupAccess && model.TargetGroupScope == model.Map.GroupScope;
            bool validTarget = model.HasTarget && model.TargetFresh && groupAllowed && Fresh() && MapGraphic.Finite(model.TargetDistanceMeters) && model.TargetDistanceMeters >= 0 && MapGraphic.Finite(model.TargetBearingDegrees);
            target.text = validTarget ? model.TargetCaption + "   " + model.TargetDistanceMeters.ToString("0") + " м   " + Mathf.Repeat(model.TargetBearingDegrees, 360).ToString("0") + "°" : "";
        }
        bool Fresh() => model.Map.PositionsFresh && DraftUi.Writable(model.Map.State) && MapGraphic.Finite(model.Map.PositionsValidUntilUnscaledTime) && Time.unscaledTime <= model.Map.PositionsValidUntilUnscaledTime;
    }
}
