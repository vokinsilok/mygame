using System.Collections.Generic;
using UnityEngine;

namespace DevGame.S1
{
    /// <summary>Камерный профиль только производной VIS-сцены, без влияния на симуляцию.</summary>
    public sealed class S3ApprovedRenderProfile : MonoBehaviour
    {
        Camera applied;

#if !UNITY_SERVER
        const float WorkshopPointShadowBias = .15f;
        readonly Dictionary<Light,float> originalWorkshopBias = new Dictionary<Light,float>();

        void Update()
        {
            var game = GetComponent<S1Game>();
            if (game == null || game.IsDedicated || game.LocalPlayer == null) return;
            var camera = game.LocalPlayer.GetComponentInChildren<Camera>();
            if (camera == null || camera == applied) return;

            CorrectWorkshopPointShadows(game);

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

        void CorrectWorkshopPointShadows(S1Game game)
        {
            if(!game.S4WorldProfile)return;
            // These two authored local lights produced depth acne on the workshop
            // plaster on Metal. Keep their light and shadow settings; raise only
            // the measured insufficient depth bias. No source scene is edited.
            foreach(var root in game.gameObject.scene.GetRootGameObjects())
                foreach(var light in root.GetComponentsInChildren<Light>(true))
                {
                    if(light.type!=LightType.Point || (light.name!="Workshop light" && light.name!="Door daylight bounce") ||
                        light.shadowBias>=WorkshopPointShadowBias)continue;
                    if(!originalWorkshopBias.ContainsKey(light))originalWorkshopBias.Add(light,light.shadowBias);
                    light.shadowBias=WorkshopPointShadowBias;
                }
        }

        void OnDisable()
        {
            foreach(var pair in originalWorkshopBias)
                if(pair.Key!=null && Mathf.Approximately(pair.Key.shadowBias,WorkshopPointShadowBias))pair.Key.shadowBias=pair.Value;
            originalWorkshopBias.Clear();applied=null;
        }
#endif
    }
}
