using UnityEngine;

namespace DevGame.VisualSlice
{
    public sealed class VisualSliceAvatarPresentation : MonoBehaviour
    {
#if !UNITY_SERVER
        private void Awake()
        {
            if (PresentationPolicy.CanCreateInterface) return;
            RemoveVisual();
        }
#else
        private void Awake() => RemoveVisual();
#endif
        private void RemoveVisual()
        {
            Transform visual = transform.Find("CharacterVisual");
            if (visual != null) Destroy(visual.gameObject);
        }
    }
}
