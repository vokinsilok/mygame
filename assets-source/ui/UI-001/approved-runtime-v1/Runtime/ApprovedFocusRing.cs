using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace DevGame.Presentation
{
    public sealed class ApprovedFocusRing : MonoBehaviour, ISelectHandler, IDeselectHandler
    {
        Outline outline;
        public void OnSelect(BaseEventData data)
        {
            if (outline == null) { outline = gameObject.AddComponent<Outline>(); outline.effectColor = PresentationTheme.Amber; outline.effectDistance = new Vector2(3, -3); outline.useGraphicAlpha = false; }
            outline.enabled = true;
        }
        public void OnDeselect(BaseEventData data) { if (outline != null) outline.enabled = false; }
    }
}
