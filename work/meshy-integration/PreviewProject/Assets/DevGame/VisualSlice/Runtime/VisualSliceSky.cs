using UnityEngine;

namespace DevGame.VisualSlice
{
    public sealed class VisualSliceSky : MonoBehaviour
    {
        private Material instance;
#if !UNITY_SERVER
        private void Start()
        {
            // Только локальный художественный образец; это не контракт погоды/времени сервера.
            if (!PresentationPolicy.CanCreateInterface || RenderSettings.skybox == null) return;
            instance = new Material(RenderSettings.skybox);
            RenderSettings.skybox = instance;
        }
        private void Update()
        {
            if (instance != null) instance.SetVector("_CloudOffset", new Vector4(Time.realtimeSinceStartup * .0012f, Time.realtimeSinceStartup * .00035f, 0, 0));
        }
        private void OnDestroy() { if (instance != null) Destroy(instance); }
#endif
    }
}
