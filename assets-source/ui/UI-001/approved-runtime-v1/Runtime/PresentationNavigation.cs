using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DevGame.Presentation
{
    internal static class PresentationNavigation
    {
        internal sealed class State
        {
            public float[] Scrolls;
            public string Focus;
            public int Caret;
        }
        internal static State Capture(Transform root)
        {
            var scrolls = root.GetComponentsInChildren<ScrollRect>();
            var state = new State { Scrolls = new float[scrolls.Length] };
            for (int i = 0; i < scrolls.Length; i++) state.Scrolls[i] = scrolls[i].verticalNormalizedPosition;
            var selected = EventSystem.current == null ? null : EventSystem.current.currentSelectedGameObject;
            if (selected != null && selected.transform.IsChildOf(root))
            {
                state.Focus = selected.name;
                var input = selected.GetComponent<TMP_InputField>(); if (input != null) state.Caret = input.caretPosition;
            }
            return state;
        }
        internal static void Restore(Transform root, State state)
        {
            Canvas.ForceUpdateCanvases();
            var scrolls = root.GetComponentsInChildren<ScrollRect>();
            for (int i = 0; i < Math.Min(scrolls.Length, state.Scrolls.Length); i++) scrolls[i].verticalNormalizedPosition = state.Scrolls[i];
            foreach (var selectable in root.GetComponentsInChildren<Selectable>())
                if (selectable.GetComponent<PresentationScrollFocus>() == null) selectable.gameObject.AddComponent<PresentationScrollFocus>();
            if (state.Focus == null || EventSystem.current == null) return;
            Selectable fallback = null;
            foreach (var selectable in root.GetComponentsInChildren<Selectable>())
            {
                if (!selectable.IsInteractable()) continue;
                if (fallback == null) fallback = selectable;
                if (selectable.name.TrimStart('•', ' ') != state.Focus.TrimStart('•', ' ')) continue;
                EventSystem.current.SetSelectedGameObject(selectable.gameObject);
                var input = selectable.GetComponent<TMP_InputField>();
                if (input != null) { input.ActivateInputField(); input.caretPosition = Mathf.Min(state.Caret, input.text.Length); }
                return;
            }
            EventSystem.current.SetSelectedGameObject(fallback == null ? null : fallback.gameObject);
        }
        internal static void SelectFirst(Transform root)
        {
            if (EventSystem.current == null) return;
            Canvas.ForceUpdateCanvases();
            foreach (var selectable in root.GetComponentsInChildren<Selectable>())
                if (selectable.IsInteractable()) { EventSystem.current.SetSelectedGameObject(selectable.gameObject); return; }
        }
    }
    // uGUI automatic navigation may select a row outside the viewport. Follow selection without reading keys.
    public sealed class PresentationScrollFocus : MonoBehaviour, ISelectHandler
    {
        public void OnSelect(BaseEventData eventData)
        {
            var scroll = GetComponentInParent<ScrollRect>();
            if (scroll == null || scroll.viewport == null || scroll.content == null) return;
            Canvas.ForceUpdateCanvases();
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport, transform);
            var rect = scroll.viewport.rect;
            var position = scroll.content.anchoredPosition;
            if (bounds.max.y > rect.yMax) position.y -= bounds.max.y - rect.yMax;
            else if (bounds.min.y < rect.yMin) position.y += rect.yMin - bounds.min.y;
            scroll.StopMovement(); scroll.content.anchoredPosition = position;
        }
    }
}
