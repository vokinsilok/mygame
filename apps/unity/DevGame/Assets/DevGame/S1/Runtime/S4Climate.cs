using System;
using System.Collections.Generic;

namespace DevGame.S1
{
    public enum S4Weather { Clear, Cloudy, Rain, Fog, Wind, Thunderstorm, Snow, Frost }

    [Serializable]
    public sealed class S4WeatherValues
    {
        public float Cloud, Rain, Snow, Fog, WindMetersPerSecond, WindDegrees, AirCelsius;
        public S4WeatherValues Copy() => (S4WeatherValues)MemberwiseClone();
    }
    [Serializable]
    public sealed class S4ClimateRegion
    {
        public string Id;
        public int Priority;
        public float MinimumX, MaximumX, MinimumZ, MaximumZ, ReferenceAltitude, TemperatureOffset, PrecipitationScale = 1, WindScale = 1;
    }
    [Serializable]
    public sealed class S4ClimateSettings
    {
        public long DayMilliseconds = 10800000, NightMilliseconds = 3600000;
        public long WeatherTransitionMilliseconds = 120000, MinimumWeatherMilliseconds = 600000, MaximumWeatherMilliseconds = 1200000;
        public float NightCoolingCelsius = 8, AltitudeCoolingPerMeter = .0065f, WaterCelsius = 6;
        public Dictionary<S4Weather, S4WeatherValues> Weather = InitialWeather();
        public List<S4ClimateRegion> Regions = new List<S4ClimateRegion>();
        static Dictionary<S4Weather, S4WeatherValues> InitialWeather() => new Dictionary<S4Weather, S4WeatherValues>
        {
            [S4Weather.Clear] = new S4WeatherValues { AirCelsius = 15, WindMetersPerSecond = 2 },
            [S4Weather.Cloudy] = new S4WeatherValues { AirCelsius = 12, Cloud = .8f, WindMetersPerSecond = 4 },
            [S4Weather.Rain] = new S4WeatherValues { AirCelsius = 10, Cloud = 1, Rain = .7f, Fog = .2f, WindMetersPerSecond = 6 },
            [S4Weather.Fog] = new S4WeatherValues { AirCelsius = 8, Cloud = .6f, Fog = .9f, WindMetersPerSecond = 1 },
            [S4Weather.Wind] = new S4WeatherValues { AirCelsius = 11, Cloud = .5f, WindMetersPerSecond = 14 },
            [S4Weather.Thunderstorm] = new S4WeatherValues { AirCelsius = 9, Cloud = 1, Rain = 1, Fog = .4f, WindMetersPerSecond = 12 },
            [S4Weather.Snow] = new S4WeatherValues { AirCelsius = -4, Cloud = .9f, Snow = .8f, Fog = .35f, WindMetersPerSecond = 5 },
            [S4Weather.Frost] = new S4WeatherValues { AirCelsius = -12, Cloud = .2f, Fog = .1f, WindMetersPerSecond = 3 }
        };
    }
    [Serializable]
    public sealed class S4ClimateState
    {
        public const int Format = 1;
        public Guid ServerId;
        public long RunningMilliseconds, CycleMilliseconds = 1800000, TransitionStartedMilliseconds, TransitionEndsMilliseconds, NextWeatherMilliseconds;
        public long WeatherIntervalMilliseconds; // 0 мигрирует из исходного transition start/deadline.
        public uint RandomState;
        public S4Weather Weather;
        public S4WeatherValues From;
        public S4ClimateState Copy() { var result = (S4ClimateState)MemberwiseClone(); result.From = From?.Copy(); return result; }
    }
    public sealed class S4ClimateFrame
    {
        public Guid ServerId;
        public long RunningMilliseconds;
        public S4Weather Weather;
        public double Hour;
        public float Daylight, Cloud, Rain, Snow, Fog, WindMetersPerSecond, WindDegrees, AirCelsius, WaterCelsius;
    }

    // Календарное время МСК не ускоряется вместе с этим clock. Стоп мира замораживает климат.
    public static class S4ClimateRules
    {
        public static S4ClimateState Create(Guid world, uint seed, S4ClimateSettings settings)
        {
            Validate(settings);
            if (world == Guid.Empty || seed == 0) throw new ArgumentException("S4_CLIMATE_IDENTITY");
            var state = new S4ClimateState { ServerId = world, RandomState = seed, Weather = S4Weather.Clear,
                From = settings.Weather[S4Weather.Clear].Copy(), CycleMilliseconds = settings.DayMilliseconds / 6 };
            state.WeatherIntervalMilliseconds=Interval(state,settings);state.NextWeatherMilliseconds = state.WeatherIntervalMilliseconds; return state;
        }

        // Дельта только от dedicated monotonic simulation clock, не от клиентского wall-clock или офлайн-догонки.
        public static S4ClimateState Advance(S4ClimateState current, long elapsedMilliseconds, S4ClimateSettings settings)
        {
            Validate(settings); ValidateState(current, settings);
            if (elapsedMilliseconds < 0 || elapsedMilliseconds > 60000) throw new ArgumentOutOfRangeException(nameof(elapsedMilliseconds));
            var state = current.Copy(); long end = checked(state.RunningMilliseconds + elapsedMilliseconds);
            long cycle = checked(settings.DayMilliseconds + settings.NightMilliseconds);
            state.CycleMilliseconds = (state.CycleMilliseconds % cycle + elapsedMilliseconds) % cycle;
            while (state.NextWeatherMilliseconds <= end)
            {
                long at = state.NextWeatherMilliseconds;
                state.From = ValuesAt(state, at, settings);
                int next = (int)(Random(state) % 7); if (next >= (int)state.Weather) next++;
                state.Weather = (S4Weather)next;
                state.TransitionStartedMilliseconds = at;
                state.TransitionEndsMilliseconds = checked(at + settings.WeatherTransitionMilliseconds);
                state.WeatherIntervalMilliseconds=Interval(state,settings);state.NextWeatherMilliseconds = checked(at + state.WeatherIntervalMilliseconds);
            }
            state.RunningMilliseconds = end; return state;
        }

        public static S4ClimateState SetWeather(S4ClimateState current, S4Weather weather, S4ClimateSettings settings)
        {
            Validate(settings); ValidateState(current, settings);
            if (!Enum.IsDefined(typeof(S4Weather), weather)) throw new ArgumentException("S4_CLIMATE_WEATHER");
            var state = current.Copy(); state.From = ValuesAt(state, state.RunningMilliseconds, settings);
            state.Weather = weather; state.TransitionStartedMilliseconds = state.RunningMilliseconds;
            state.TransitionEndsMilliseconds = checked(state.RunningMilliseconds + settings.WeatherTransitionMilliseconds);
            state.WeatherIntervalMilliseconds=Interval(state,settings);state.NextWeatherMilliseconds = checked(state.RunningMilliseconds + state.WeatherIntervalMilliseconds); return state;
        }

        public static S4ClimateState SetTime(S4ClimateState current,double hour,S4ClimateSettings settings)
        {
            Validate(settings);ValidateState(current,settings);
            if(double.IsNaN(hour)||double.IsInfinity(hour)||hour<0||hour>=24)throw new ArgumentException("S4_CLIMATE_HOUR");
            var state=current.Copy();
            state.CycleMilliseconds=hour>=6&&hour<18?(long)((hour-6)/12*settings.DayMilliseconds):
                checked(settings.DayMilliseconds+(long)(((hour+6)%24)/12*settings.NightMilliseconds));return state;
        }
        public static S4ClimateState Reconfigure(S4ClimateState current,S4ClimateSettings previous,S4ClimateSettings next)
        {
            Validate(previous);Validate(next);ValidateState(current,previous);var state=current.Copy();
            long phase=state.CycleMilliseconds%checked(previous.DayMilliseconds+previous.NightMilliseconds);
            state.CycleMilliseconds=phase<previous.DayMilliseconds?(long)((decimal)phase*next.DayMilliseconds/previous.DayMilliseconds):
                checked(next.DayMilliseconds+(long)((decimal)(phase-previous.DayMilliseconds)*next.NightMilliseconds/previous.NightMilliseconds));
            long sampled=state.WeatherIntervalMilliseconds>0?state.WeatherIntervalMilliseconds:state.NextWeatherMilliseconds-state.TransitionStartedMilliseconds;
            state.NextWeatherMilliseconds=checked(state.RunningMilliseconds+S4ZoneClimateConfiguration.RetimedInterval(state.NextWeatherMilliseconds-state.RunningMilliseconds,sampled,
                previous.MinimumWeatherMilliseconds,previous.MaximumWeatherMilliseconds,next.MinimumWeatherMilliseconds,next.MaximumWeatherMilliseconds,out long nextSpan));state.WeatherIntervalMilliseconds=nextSpan;
            var before=previous.Weather[state.Weather];var after=next.Weather[state.Weather];
            bool targetChanged=before.Cloud!=after.Cloud||before.Rain!=after.Rain||before.Snow!=after.Snow||before.Fog!=after.Fog||
                before.WindMetersPerSecond!=after.WindMetersPerSecond||before.WindDegrees!=after.WindDegrees||before.AirCelsius!=after.AirCelsius;
            if(targetChanged||previous.WeatherTransitionMilliseconds!=next.WeatherTransitionMilliseconds)
            {
                long remaining=Math.Max(0,state.TransitionEndsMilliseconds-state.RunningMilliseconds);
                // Current sampled value is the new origin; no discontinuity and no new random draw.
                state.From=ValuesAt(current,current.RunningMilliseconds,previous);state.TransitionStartedMilliseconds=state.RunningMilliseconds;
                long duration=remaining>0&&previous.WeatherTransitionMilliseconds>0?
                    S4ZoneClimateConfiguration.Remaining(remaining,previous.WeatherTransitionMilliseconds,next.WeatherTransitionMilliseconds):targetChanged?next.WeatherTransitionMilliseconds:0;
                state.TransitionEndsMilliseconds=checked(state.RunningMilliseconds+duration);
            }
            ValidateState(state,next);return state;
        }
        public static S4ClimateFrame Sample(S4ClimateState state, S4ClimateSettings settings, float x, float y, float z)
        {
            Validate(settings); ValidateState(state, settings);
            if (!Finite(x) || !Finite(y) || !Finite(z)) throw new ArgumentException("S4_CLIMATE_POSITION");
            long day = settings.DayMilliseconds, cycle = checked(day + settings.NightMilliseconds), phase = state.CycleMilliseconds % cycle;
            double hour = phase < day ? 6 + 12d * phase / day : (18 + 12d * (phase - day) / settings.NightMilliseconds) % 24;
            float daylight = (float)Math.Max(0, Math.Sin((hour - 6) * Math.PI / 12));
            var values = ValuesAt(state, state.RunningMilliseconds, settings); S4ClimateRegion region = null;
            foreach (var candidate in settings.Regions)
                if (x >= candidate.MinimumX && x <= candidate.MaximumX && z >= candidate.MinimumZ && z <= candidate.MaximumZ &&
                    (region == null || candidate.Priority > region.Priority || candidate.Priority == region.Priority && string.CompareOrdinal(candidate.Id, region.Id) < 0)) region = candidate;
            float air = values.AirCelsius - settings.NightCoolingCelsius * (1 - daylight) + (region?.TemperatureOffset ?? 0)
                - (y - (region?.ReferenceAltitude ?? 0)) * settings.AltitudeCoolingPerMeter;
            return new S4ClimateFrame { ServerId = state.ServerId, RunningMilliseconds = state.RunningMilliseconds, Weather = state.Weather,
                Hour = hour, Daylight = daylight, Cloud = values.Cloud, Rain = Clamp(values.Rain * (region?.PrecipitationScale ?? 1), 0, 1),
                Snow = Clamp(values.Snow * (region?.PrecipitationScale ?? 1), 0, 1), Fog = values.Fog,
                WindMetersPerSecond = Clamp(values.WindMetersPerSecond * (region?.WindScale ?? 1), 0, 60), WindDegrees = values.WindDegrees,
                AirCelsius = Clamp(air, -60, 60), WaterCelsius = settings.WaterCelsius };
        }

        public static S2Environment SurvivalEnvironment(S4ClimateFrame frame, bool rainCovered, bool sprinting,
            bool swimming, bool submerged, bool heavyLoad, bool sleeping)
        {
            if (frame == null || frame.ServerId == Guid.Empty || submerged && !swimming) throw new ArgumentException("S4_CLIMATE_SURVIVAL_FRAME");
            return new S2Environment { AmbientTemperature = swimming ? frame.WaterCelsius : frame.AirCelsius,
                Raining = !rainCovered && frame.Rain > .01f, Sprinting = sprinting, Swimming = swimming,
                Submerged = submerged, HeavyLoad = heavyLoad, Sleeping = sleeping };
        }

        static S4WeatherValues ValuesAt(S4ClimateState state, long at, S4ClimateSettings settings)
        {
            float t = state.TransitionEndsMilliseconds <= state.TransitionStartedMilliseconds ? 1 :
                Clamp((float)((double)(at - state.TransitionStartedMilliseconds) / (state.TransitionEndsMilliseconds - state.TransitionStartedMilliseconds)), 0, 1);
            t = t * t * (3 - 2 * t); var a = state.From; var b = settings.Weather[state.Weather];
            float windDelta = (b.WindDegrees - a.WindDegrees + 540) % 360 - 180;
            return new S4WeatherValues { Cloud = Lerp(a.Cloud, b.Cloud, t), Rain = Lerp(a.Rain, b.Rain, t), Snow = Lerp(a.Snow, b.Snow, t),
                Fog = Lerp(a.Fog, b.Fog, t), WindMetersPerSecond = Lerp(a.WindMetersPerSecond, b.WindMetersPerSecond, t),
                WindDegrees = (a.WindDegrees + windDelta * t + 360) % 360, AirCelsius = Lerp(a.AirCelsius, b.AirCelsius, t) };
        }
        static long Interval(S4ClimateState state, S4ClimateSettings settings)
        {
            ulong width = (ulong)(settings.MaximumWeatherMilliseconds - settings.MinimumWeatherMilliseconds + 1);
            return checked(settings.MinimumWeatherMilliseconds + (long)(Random(state) % width));
        }
        static uint Random(S4ClimateState state)
        { uint x = state.RandomState; x ^= x << 13; x ^= x >> 17; x ^= x << 5; state.RandomState = x; return x; }
        static float Lerp(float a, float b, float t) => a + (b - a) * t;
        static float Clamp(float value, float min, float max) => Math.Max(min, Math.Min(max, value));
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        static void ValidateState(S4ClimateState state, S4ClimateSettings settings)
        {
            if (state == null || state.ServerId == Guid.Empty || state.RandomState == 0 || state.RunningMilliseconds < 0 ||
                state.CycleMilliseconds < 0 || state.WeatherIntervalMilliseconds<0 || state.WeatherIntervalMilliseconds>604800000 || state.TransitionStartedMilliseconds < 0 ||
                state.TransitionEndsMilliseconds < state.TransitionStartedMilliseconds || state.NextWeatherMilliseconds < state.RunningMilliseconds ||
                !settings.Weather.ContainsKey(state.Weather)) throw new InvalidOperationException("S4_CLIMATE_STATE");
            ValidateValues(state.From);
        }
        public static void Validate(S4ClimateSettings settings)
        {
            if (settings == null || settings.DayMilliseconds < 60000 || settings.NightMilliseconds < 60000 ||
                settings.DayMilliseconds > 604800000 || settings.NightMilliseconds > 604800000 ||
                settings.WeatherTransitionMilliseconds < 0 || settings.MinimumWeatherMilliseconds < 60000 ||
                settings.WeatherTransitionMilliseconds > settings.MinimumWeatherMilliseconds ||
                settings.MaximumWeatherMilliseconds < settings.MinimumWeatherMilliseconds || settings.MaximumWeatherMilliseconds > 604800000 ||
                !Finite(settings.NightCoolingCelsius) || settings.NightCoolingCelsius < 0 || settings.NightCoolingCelsius > 30 ||
                !Finite(settings.AltitudeCoolingPerMeter) || settings.AltitudeCoolingPerMeter < 0 || settings.AltitudeCoolingPerMeter > .05f ||
                !Finite(settings.WaterCelsius) || settings.WaterCelsius < -60 || settings.WaterCelsius > 60 ||
                settings.Weather == null || settings.Weather.Count != 8 || settings.Regions == null)
                throw new InvalidOperationException("S4_CLIMATE_SETTINGS");
            for (int i = 0; i < 8; i++) { if (!settings.Weather.TryGetValue((S4Weather)i, out var values)) throw new InvalidOperationException("S4_CLIMATE_PROFILE"); ValidateValues(values); }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var region in settings.Regions)
                if (region == null || string.IsNullOrWhiteSpace(region.Id) || !ids.Add(region.Id) ||
                    !Finite(region.MinimumX) || !Finite(region.MaximumX) || region.MaximumX <= region.MinimumX ||
                    !Finite(region.MinimumZ) || !Finite(region.MaximumZ) || region.MaximumZ <= region.MinimumZ ||
                    !Finite(region.ReferenceAltitude) || !Finite(region.TemperatureOffset) ||
                    !Finite(region.PrecipitationScale) || region.PrecipitationScale < 0 || region.PrecipitationScale > 2 ||
                    !Finite(region.WindScale) || region.WindScale < 0 || region.WindScale > 2) throw new InvalidOperationException("S4_CLIMATE_REGION");
        }
        static void ValidateValues(S4WeatherValues values)
        {
            if (values == null || !Finite(values.Cloud) || values.Cloud < 0 || values.Cloud > 1 || !Finite(values.Rain) || values.Rain < 0 || values.Rain > 1 ||
                !Finite(values.Snow) || values.Snow < 0 || values.Snow > 1 || !Finite(values.Fog) || values.Fog < 0 || values.Fog > 1 ||
                !Finite(values.WindMetersPerSecond) || values.WindMetersPerSecond < 0 || values.WindMetersPerSecond > 60 ||
                !Finite(values.WindDegrees) || values.WindDegrees < 0 || values.WindDegrees >= 360 ||
                !Finite(values.AirCelsius) || values.AirCelsius < -60 || values.AirCelsius > 60) throw new InvalidOperationException("S4_CLIMATE_VALUES");
        }
    }
}
