using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace DevGame.Presentation
{
    public sealed class ApprovedItemGrid : MonoBehaviour
    {
        void OnEnable() => Resize();
        void OnRectTransformDimensionsChange() => Resize();
        void Resize()
        {
            var layout = GetComponent<GridLayoutGroup>(); if (layout == null) return;
            float width = ((RectTransform)transform).rect.width;
            layout.cellSize = new Vector2(Mathf.Max(100, (width - 32) / 3), 228);
        }
    }
}
