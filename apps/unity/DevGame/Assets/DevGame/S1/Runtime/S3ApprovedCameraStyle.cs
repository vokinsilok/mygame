using UnityEngine;

namespace DevGame.S1
{
    // Только визуальный профиль одобренного участка; владельцем gameplay остаётся dedicated.
    public sealed class S3ApprovedCameraStyle : MonoBehaviour
    {
        public string DesignId = "VIS-2026-10-30-v1";
        public Shader ToneShader, WorldTextShader;
        public float Exposure = .85f;
#if !UNITY_SERVER
        Camera applied;
        void Update()
        {
            var game = GetComponent<S1Game>();
            if (game == null || game.IsDedicated || game.LocalPlayer == null) return;
            var camera = game.LocalPlayer.GetComponentInChildren<Camera>();
            if (camera == null || camera == applied) return;
            if (ToneShader != null)
            {
                var tone = camera.GetComponent<S3ApprovedCameraTone>();
                if (tone == null) tone = camera.gameObject.AddComponent<S3ApprovedCameraTone>();
                tone.Shader = ToneShader; tone.Exposure = Exposure;
            }
            applied = camera;
        }
#endif
    }
    [RequireComponent(typeof(Camera))]
    public sealed class S3ApprovedCameraTone : MonoBehaviour
    {
        public Shader Shader;
        public float Exposure = .85f;
        Material material;
        void OnRenderImage(RenderTexture source, RenderTexture target)
        {
            if (Shader == null) { Graphics.Blit(source, target); return; }
            if (material == null) material = new Material(Shader) { hideFlags = HideFlags.HideAndDontSave };
            material.SetFloat("_Exposure", Exposure); Graphics.Blit(source, target, material);
        }
        void OnDisable() { if (material != null) Destroy(material); material = null; }
    }
}
