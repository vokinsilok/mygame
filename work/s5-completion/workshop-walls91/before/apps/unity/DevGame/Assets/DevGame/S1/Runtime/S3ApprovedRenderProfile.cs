using UnityEngine;

namespace DevGame.S1
{
    /// <summary>Камерный профиль только производной VIS-сцены, без влияния на симуляцию.</summary>
    public sealed class S3ApprovedRenderProfile : MonoBehaviour
    {
        Camera applied;

#if !UNITY_SERVER
        void Update()
        {
            var game = GetComponent<S1Game>();
            if (game == null || game.IsDedicated || game.LocalPlayer == null) return;
            var camera = game.LocalPlayer.GetComponentInChildren<Camera>();
            if (camera == null || camera == applied) return;

            // На маленьком участке 250м тени расходовали разрешение каскадов
            // на пустую даль. Профиль не является заявлением о целевом FPS.
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
            QualitySettings.shadowDistance = 70;
            QualitySettings.shadowCascades = 4;
            QualitySettings.shadowCascade4Split = new Vector3(.10f, .28f, .56f);
            QualitySettings.shadowProjection = ShadowProjection.StableFit;
            QualitySettings.antiAliasing = 4;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.realtimeReflectionProbes = true;
            QualitySettings.pixelLightCount = Mathf.Max(4, QualitySettings.pixelLightCount);
            camera.allowHDR = true;
            camera.allowMSAA = true;
            applied = camera;
        }
#endif
    }
}
