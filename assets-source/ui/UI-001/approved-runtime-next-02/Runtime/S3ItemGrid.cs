using UnityEngine;
using UnityEngine.UI;

namespace DevGame.Presentation
{
    // Сетка утверждённых reward/storage карточек; не содержит предметных правил.
    public sealed class S3ItemGrid : MonoBehaviour
    {
        float cellHeight = 232;
        public void Configure(float height) { cellHeight = height; Resize(); }
        void OnEnable() => Resize();
        void OnRectTransformDimensionsChange() => Resize();
        void Resize()
        {
            var layout = GetComponent<GridLayoutGroup>(); if (layout == null) return;
            layout.cellSize = new Vector2(Mathf.Max(100, (((RectTransform)transform).rect.width - 16) / 2), cellHeight);
        }
    }
}
