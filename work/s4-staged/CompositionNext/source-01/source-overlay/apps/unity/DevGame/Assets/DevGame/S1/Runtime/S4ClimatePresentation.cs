using System;
using UnityEngine;

namespace DevGame.S1
{
    // Только клиент: подготовленные свет/VFX/звук. Этот компонент не создаёт погоду и не меняет здоровье.
    public sealed class S4ClimatePresentation : MonoBehaviour
    {
        public Light Sun, Lightning;
        public ParticleSystem Rain, Snow;
        public AudioSource RainLoop, WindLoop;
        public bool ControlFog = true, ControlAmbient = true;
        public float MaximumSunIntensity = 1.7f, MaximumFogDensity = .004f, FullRainEmission = 1200, FullSnowEmission = 500;
        public Color DayAmbient = new Color(.45f, .49f, .54f), NightAmbient = new Color(.025f, .035f, .055f);
        public Color ClearFog = new Color(.57f, .64f, .69f), DenseFog = new Color(.37f, .40f, .41f);
        Guid world, admission;
        S4ClimateFrame target, displayed;
        double received;
        bool captured, originalFog;
        float originalFogDensity, originalSunIntensity;
        FogMode originalFogMode;
        Color originalFogColor, originalAmbient, originalSunColor;
        Quaternion originalSunRotation;

        public void Bind(Guid serverId, Guid admissionGeneration)
        {
            if (serverId == Guid.Empty || admissionGeneration == Guid.Empty) throw new ArgumentException("S4_CLIMATE_PRESENTATION_BIND");
            world = serverId; admission = admissionGeneration; target = displayed = null;
            if (captured) return;
            captured = true; originalFog = RenderSettings.fog; originalFogDensity = RenderSettings.fogDensity;
            originalFogMode = RenderSettings.fogMode; originalFogColor = RenderSettings.fogColor; originalAmbient = RenderSettings.ambientLight;
            if (Sun != null) { originalSunIntensity = Sun.intensity; originalSunColor = Sun.color; originalSunRotation = Sun.transform.rotation; }
        }

        // Вызывать только из проверенного server message handler текущего admission, не из клиентской команды.
        public bool Receive(Guid admissionGeneration, S4ClimateFrame frame)
        {
            if (admissionGeneration != admission || admission == Guid.Empty || frame == null || frame.ServerId != world ||
                frame.RunningMilliseconds < 0 || target != null && frame.RunningMilliseconds < target.RunningMilliseconds ||
                !Enum.IsDefined(typeof(S4Weather), frame.Weather) || !Finite((float)frame.Hour) || frame.Hour < 0 || frame.Hour >= 24 ||
                !Unit(frame.Daylight) || !Unit(frame.Cloud) || !Unit(frame.Rain) || !Unit(frame.Snow) || !Unit(frame.Fog) ||
                !Finite(frame.WindDegrees) || frame.WindDegrees < 0 || frame.WindDegrees >= 360 ||
                !Finite(frame.WindMetersPerSecond) || frame.WindMetersPerSecond < 0 || frame.WindMetersPerSecond > 60) return false;
            target = Copy(frame); if (displayed == null) displayed = Copy(frame);
            received = Time.realtimeSinceStartupAsDouble; return true;
        }

        void Update()
        {
            if (target == null || displayed == null) return;
            float t = 1 - Mathf.Exp(-Mathf.Min(Time.unscaledDeltaTime, .25f) * 3);
            displayed.Hour = Mathf.Repeat(Mathf.LerpAngle((float)displayed.Hour * 15, (float)target.Hour * 15, t), 360) / 15;
            displayed.Daylight = Mathf.Lerp(displayed.Daylight, target.Daylight, t);
            displayed.Cloud = Mathf.Lerp(displayed.Cloud, target.Cloud, t); displayed.Fog = Mathf.Lerp(displayed.Fog, target.Fog, t);
            displayed.Rain = Mathf.Lerp(displayed.Rain, target.Rain, t); displayed.Snow = Mathf.Lerp(displayed.Snow, target.Snow, t);
            displayed.WindMetersPerSecond = Mathf.Lerp(displayed.WindMetersPerSecond, target.WindMetersPerSecond, t);
            displayed.WindDegrees = Mathf.LerpAngle(displayed.WindDegrees, target.WindDegrees, t);
            float light = displayed.Daylight * (1 - .55f * displayed.Cloud);
            if (Sun != null)
            {
                Sun.transform.rotation = Quaternion.Euler((float)(displayed.Hour - 6) * 15, 155, 0);
                Sun.intensity = Mathf.Max(0, MaximumSunIntensity) * light;
                Sun.color = Color.Lerp(new Color(1, .63f, .38f), new Color(1, .96f, .88f), Mathf.Clamp01(displayed.Daylight * 3));
            }
            if (ControlAmbient) RenderSettings.ambientLight = Color.Lerp(NightAmbient, DayAmbient, light);
            if (ControlFog)
            {
                RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogDensity = Mathf.Max(0, MaximumFogDensity) * displayed.Fog;
                RenderSettings.fogColor = Color.Lerp(ClearFog, DenseFog, displayed.Cloud) * Mathf.Lerp(.15f, 1, displayed.Daylight);
            }
            Emit(Rain, displayed.Rain, FullRainEmission); Emit(Snow, displayed.Snow, FullSnowEmission);
            Loop(RainLoop, displayed.Rain); Loop(WindLoop, displayed.WindMetersPerSecond / 20);
            float radians = displayed.WindDegrees * Mathf.Deg2Rad;
            Shader.SetGlobalVector("_S4Wind", new Vector4(Mathf.Sin(radians), 0, Mathf.Cos(radians), displayed.WindMetersPerSecond));
            Shader.SetGlobalFloat("_S4WeatherWetness", displayed.Rain); Shader.SetGlobalFloat("_S4WeatherSnow", displayed.Snow);
            if (Lightning != null)
            {
                // Только атмосферная вспышка. Нет случайного gameplay damage.
                double visualMilliseconds = target.RunningMilliseconds + Math.Min(2000, Math.Max(0, Time.realtimeSinceStartupAsDouble - received) * 1000);
                Lightning.enabled = target.Weather == S4Weather.Thunderstorm && displayed.Rain > .4f && visualMilliseconds % 11000 < 90;
            }
        }

        static void Emit(ParticleSystem system, float intensity, float maximum)
        {
            if (system == null) return;
            var emission = system.emission; emission.rateOverTime = new ParticleSystem.MinMaxCurve(Mathf.Max(0, maximum) * intensity);
            if (intensity > .001f && !system.isPlaying) system.Play(true);
            else if (intensity <= .001f && system.isPlaying) system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
        static void Loop(AudioSource source, float intensity)
        {
            if (source == null) return;
            source.volume = Mathf.Clamp01(intensity);
            if (source.volume > .001f && !source.isPlaying) { source.loop = true; source.Play(); }
            else if (source.volume <= .001f && source.isPlaying) source.Stop();
        }
        void OnDisable()
        {
            target = displayed = null; admission = world = Guid.Empty;
            Emit(Rain, 0, 0); Emit(Snow, 0, 0); Loop(RainLoop, 0); Loop(WindLoop, 0);
            if (Lightning != null) Lightning.enabled = false;
            Shader.SetGlobalVector("_S4Wind", Vector4.zero); Shader.SetGlobalFloat("_S4WeatherWetness", 0); Shader.SetGlobalFloat("_S4WeatherSnow", 0);
            if (!captured) return;
            if (ControlFog) { RenderSettings.fog = originalFog; RenderSettings.fogDensity = originalFogDensity; RenderSettings.fogMode = originalFogMode; RenderSettings.fogColor = originalFogColor; }
            if (ControlAmbient) RenderSettings.ambientLight = originalAmbient;
            if (Sun != null) { Sun.intensity = originalSunIntensity; Sun.color = originalSunColor; Sun.transform.rotation = originalSunRotation; }
            captured = false;
        }
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Unit(float value) => Finite(value) && value >= 0 && value <= 1;
        static S4ClimateFrame Copy(S4ClimateFrame value) => new S4ClimateFrame { ServerId = value.ServerId,
            RunningMilliseconds = value.RunningMilliseconds, Weather = value.Weather, Hour = value.Hour, Daylight = value.Daylight,
            Cloud = value.Cloud, Rain = value.Rain, Snow = value.Snow, Fog = value.Fog, WindMetersPerSecond = value.WindMetersPerSecond,
            WindDegrees = value.WindDegrees, AirCelsius = value.AirCelsius, WaterCelsius = value.WaterCelsius };
    }
}
