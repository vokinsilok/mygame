using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace DevGame.S1
{
    [Serializable] public sealed class S4ZoneSettings
    {
        public long WarningMilliseconds=300000,HarmMilliseconds=180000;
        public long MinimumEmissionMilliseconds=5400000,MaximumEmissionMilliseconds=9000000;
        public long MinimumPsiStormMilliseconds=7200000,MaximumPsiStormMilliseconds=10800000;
        public float EmissionDosePerSecond=1,PsiStormDosePerSecond=1;
        public float DetectorMeters=30,RevealMeters=3,WarningMeters=15,BatteryChargePerSecond=6;
        public float ArtifactBenefitScale=1,ArtifactRadiationScale=1,ArtifactDrainPerSecond=1;
        public float MedicineDose=25,MedicineSeconds=60;
        public float FireDamagePerSecond=20,GravityDamagePerSecond=35,AcidDamagePerSecond=12,ElectricDamagePerSecond=45;
        public float AnomalyPreparationScale=1,AnomalyActiveScale=1,AnomalyRecoveryScale=1;
        public S4ZoneSettings Copy()=>(S4ZoneSettings)MemberwiseClone();
        public void Validate()
        {
            if(WarningMilliseconds<1000||WarningMilliseconds>3600000||HarmMilliseconds<1000||HarmMilliseconds>3600000||
                MinimumEmissionMilliseconds<60000||MaximumEmissionMilliseconds<MinimumEmissionMilliseconds||MaximumEmissionMilliseconds>604800000||
                MinimumPsiStormMilliseconds<60000||MaximumPsiStormMilliseconds<MinimumPsiStormMilliseconds||MaximumPsiStormMilliseconds>604800000)
                throw new InvalidOperationException("S4_ZONE_SETTINGS_INTERVAL");
            S4ZoneState.Range(EmissionDosePerSecond,0,10);S4ZoneState.Range(PsiStormDosePerSecond,0,10);
            S4ZoneState.Range(DetectorMeters,1,100);S4ZoneState.Range(RevealMeters,.1f,DetectorMeters);S4ZoneState.Range(WarningMeters,1,100);
            S4ZoneState.Range(BatteryChargePerSecond,.1f,3600);S4ZoneState.Range(ArtifactBenefitScale,0,5);
            S4ZoneState.Range(ArtifactRadiationScale,0,10);S4ZoneState.Range(ArtifactDrainPerSecond,0,10);
            foreach(float damage in new[]{FireDamagePerSecond,GravityDamagePerSecond,AcidDamagePerSecond,ElectricDamagePerSecond})S4ZoneState.Range(damage,0,100);
            foreach(float scale in new[]{AnomalyPreparationScale,AnomalyActiveScale,AnomalyRecoveryScale})S4ZoneState.Range(scale,.1f,10);
            S4ZoneState.Range(MedicineDose,1,100);S4ZoneState.Range(MedicineSeconds,1,3600);
        }
    }
    public enum S4ZoneOperatorAction { Emission, PsiStorm, Reform }
    public enum S4ClimateOperatorAction { Weather, Time }
    public enum S4CalendarOperatorAction { Add, Remove }
    [Serializable] public sealed class S4ZoneCalendarEntry
    {
        public Guid Id;
        public S4ZoneOperatorAction Action;
        public long UnixSeconds;
        public bool Completed;
    }
    public static class S4ZoneClimateConfiguration
    {
        public static readonly S3SettingDefinition[] Definitions=BuildDefinitions();
        static S3SettingDefinition[] BuildDefinitions()
        {
            var result=new List<S3SettingDefinition>();
            Action<string,string,decimal,decimal,decimal,string,bool> add=(key,name,initial,min,max,unit,integer)=>
                result.Add(new S3SettingDefinition(key,name,initial,min,max,unit,S3WorldPermission.World,integer));
            add("zone.warning.seconds","Зона: предупреждение",300,1,3600,"с",true);
            add("zone.harm.seconds","Зона: вредная фаза",180,1,3600,"с",true);
            add("zone.emission.minimum.seconds","Зона: выброс, нижний интервал",5400,60,604800,"с",true);
            add("zone.emission.maximum.seconds","Зона: выброс, верхний интервал",9000,60,604800,"с",true);
            add("zone.psi.minimum.seconds","Зона: пси-буря, нижний интервал",7200,60,604800,"с",true);
            add("zone.psi.maximum.seconds","Зона: пси-буря, верхний интервал",10800,60,604800,"с",true);
            add("zone.emission.dose","Зона: входящая радиация выброса",1,0,10,"доза/с",false);
            add("zone.psi.dose","Зона: входящая пси-доза бури",1,0,10,"доза/с",false);
            add("zone.detector.meters","Зона: поиск детектора",30,1,100,"м",false);
            add("zone.reveal.meters","Зона: проявление артефакта",3,.1m,100,"м",false);
            add("zone.warning.meters","Зона: сигнализатор аномалий",15,1,100,"м",false);
            add("zone.battery.charge.rate","Зона: зарядка батареи",6,.1m,3600,"с ресурса/с",false);
            add("zone.artifact.benefit.scale","Зона: полезный эффект существующих артефактов",1,0,5,"×; итоговый предел +50%",false);
            add("zone.artifact.radiation.scale","Зона: излучение существующих артефактов",1,0,10,"×",false);
            add("zone.artifact.drain.rate","Зона: истощение активных артефактов",1,0,10,"с ресурса/с",false);
            add("zone.anomaly.fire.damage","Аномалии: огонь",20,0,100,"HP/с",false);
            add("zone.anomaly.gravity.damage","Аномалии: гравитация",35,0,100,"HP/с",false);
            add("zone.anomaly.acid.damage","Аномалии: кислота",12,0,100,"HP/с",false);
            add("zone.anomaly.electric.damage","Аномалии: электричество",45,0,100,"HP/с",false);
            add("zone.anomaly.preparation.scale","Аномалии: подготовка",1,.1m,10,"×",false);
            add("zone.anomaly.active.scale","Аномалии: воздействие",1,.1m,10,"×",false);
            add("zone.anomaly.recovery.scale","Аномалии: восстановление",1,.1m,10,"×",false);
            add("zone.medicine.dose","Зона: доза нового лекарства",25,1,100,"доза",false);
            add("zone.medicine.seconds","Зона: длительность лекарства",60,1,3600,"с",false);
            add("climate.day.seconds","Климат: длительность дня",10800,60,604800,"с",true);
            add("climate.night.seconds","Климат: длительность ночи",3600,60,604800,"с",true);
            add("climate.transition.seconds","Климат: переход погоды",120,0,604800,"с",true);
            add("climate.weather.minimum.seconds","Климат: нижний интервал погоды",600,60,604800,"с",true);
            add("climate.weather.maximum.seconds","Климат: верхний интервал погоды",1200,60,604800,"с",true);
            add("climate.night.cooling","Климат: ночное охлаждение",8,0,30,"°C",false);
            add("climate.altitude.cooling","Климат: охлаждение с высотой",.0065m,0,.05m,"°C/м",false);
            add("climate.water.celsius","Климат: температура воды",6,-60,60,"°C",false);
            string[] weatherNames={"ясно","облачно","дождь","туман","ветер","гроза","снег","мороз"};
            foreach(S4Weather weather in Enum.GetValues(typeof(S4Weather)))
            {
                string key="climate.weather."+weather.ToString().ToLowerInvariant()+".";var v=new S4ClimateSettings().Weather[weather];
                add(key+"temperature","Климат: "+weatherNames[(int)weather]+", воздух",(decimal)v.AirCelsius,-60,60,"°C",false);
                add(key+"cloud","Климат: "+weatherNames[(int)weather]+", облака",(decimal)v.Cloud,0,1,"доля",false);
                add(key+"rain","Климат: "+weatherNames[(int)weather]+", дождь",(decimal)v.Rain,0,1,"доля",false);
                add(key+"snow","Климат: "+weatherNames[(int)weather]+", снег",(decimal)v.Snow,0,1,"доля",false);
                add(key+"fog","Климат: "+weatherNames[(int)weather]+", туман",(decimal)v.Fog,0,1,"доля",false);
                add(key+"wind","Климат: "+weatherNames[(int)weather]+", ветер",(decimal)v.WindMetersPerSecond,0,60,"м/с",false);
                add(key+"direction","Климат: "+weatherNames[(int)weather]+", направление ветра",(decimal)v.WindDegrees,0,359.999m,"°",false);
            }
            return result.ToArray();
        }
        static decimal Read(S3AdministrationState a,string key)=>S3Administration.Value(a,key);
        static long Ms(S3AdministrationState a,string key)=>checked((long)Read(a,key)*1000);
        public static S4ZoneSettings Zone(S3AdministrationState a)
        {
            var s=new S4ZoneSettings{WarningMilliseconds=Ms(a,"zone.warning.seconds"),HarmMilliseconds=Ms(a,"zone.harm.seconds"),
                MinimumEmissionMilliseconds=Ms(a,"zone.emission.minimum.seconds"),MaximumEmissionMilliseconds=Ms(a,"zone.emission.maximum.seconds"),
                MinimumPsiStormMilliseconds=Ms(a,"zone.psi.minimum.seconds"),MaximumPsiStormMilliseconds=Ms(a,"zone.psi.maximum.seconds"),
                EmissionDosePerSecond=(float)Read(a,"zone.emission.dose"),PsiStormDosePerSecond=(float)Read(a,"zone.psi.dose"),
                DetectorMeters=(float)Read(a,"zone.detector.meters"),RevealMeters=(float)Read(a,"zone.reveal.meters"),WarningMeters=(float)Read(a,"zone.warning.meters"),
                BatteryChargePerSecond=(float)Read(a,"zone.battery.charge.rate"),ArtifactBenefitScale=(float)Read(a,"zone.artifact.benefit.scale"),
                ArtifactRadiationScale=(float)Read(a,"zone.artifact.radiation.scale"),ArtifactDrainPerSecond=(float)Read(a,"zone.artifact.drain.rate"),
                MedicineDose=(float)Read(a,"zone.medicine.dose"),MedicineSeconds=(float)Read(a,"zone.medicine.seconds"),
                FireDamagePerSecond=(float)Read(a,"zone.anomaly.fire.damage"),GravityDamagePerSecond=(float)Read(a,"zone.anomaly.gravity.damage"),
                AcidDamagePerSecond=(float)Read(a,"zone.anomaly.acid.damage"),ElectricDamagePerSecond=(float)Read(a,"zone.anomaly.electric.damage"),
                AnomalyPreparationScale=(float)Read(a,"zone.anomaly.preparation.scale"),AnomalyActiveScale=(float)Read(a,"zone.anomaly.active.scale"),AnomalyRecoveryScale=(float)Read(a,"zone.anomaly.recovery.scale")};s.Validate();return s;
        }
        public static S4ClimateSettings Climate(S3AdministrationState a,S4ClimateSettings authored=null)
        {
            var s=JsonConvert.DeserializeObject<S4ClimateSettings>(JsonConvert.SerializeObject(authored??new S4ClimateSettings()));
            // Старые документы без ключей сохраняют авторский профиль. Новые значения перекрывают только названные поля.
            Func<string,decimal,decimal> read=(key,fallback)=>a.Values.TryGetValue(key,out var v)?v:fallback;
            s.DayMilliseconds=checked((long)read("climate.day.seconds",s.DayMilliseconds/1000)*1000);
            s.NightMilliseconds=checked((long)read("climate.night.seconds",s.NightMilliseconds/1000)*1000);
            s.WeatherTransitionMilliseconds=checked((long)read("climate.transition.seconds",s.WeatherTransitionMilliseconds/1000)*1000);
            s.MinimumWeatherMilliseconds=checked((long)read("climate.weather.minimum.seconds",s.MinimumWeatherMilliseconds/1000)*1000);
            s.MaximumWeatherMilliseconds=checked((long)read("climate.weather.maximum.seconds",s.MaximumWeatherMilliseconds/1000)*1000);
            s.NightCoolingCelsius=(float)read("climate.night.cooling",(decimal)s.NightCoolingCelsius);
            s.AltitudeCoolingPerMeter=(float)read("climate.altitude.cooling",(decimal)s.AltitudeCoolingPerMeter);
            s.WaterCelsius=(float)read("climate.water.celsius",(decimal)s.WaterCelsius);
            foreach(var p in s.Weather){string key="climate.weather."+p.Key.ToString().ToLowerInvariant()+".";var v=p.Value;
                v.AirCelsius=(float)read(key+"temperature",(decimal)v.AirCelsius);v.Cloud=(float)read(key+"cloud",(decimal)v.Cloud);
                v.Rain=(float)read(key+"rain",(decimal)v.Rain);v.Snow=(float)read(key+"snow",(decimal)v.Snow);v.Fog=(float)read(key+"fog",(decimal)v.Fog);
                v.WindMetersPerSecond=(float)read(key+"wind",(decimal)v.WindMetersPerSecond);v.WindDegrees=(float)read(key+"direction",(decimal)v.WindDegrees);}
            S4ClimateRules.Validate(s);return s;
        }
        public static void Validate(S3AdministrationState a)
        {
            foreach(var d in Definitions){decimal v=Read(a,d.Key);if(v<d.Minimum||v>d.Maximum||d.Integer&&decimal.Truncate(v)!=v)throw new InvalidOperationException("Значение вне границ: "+d.Name);}
            Zone(a);Climate(a);if(a.ZoneCalendar==null||a.ZoneCalendar.Count>64||a.ZoneCalendar.Any(e=>e==null||e.Id==Guid.Empty||e.UnixSeconds<=0||!Enum.IsDefined(typeof(S4ZoneOperatorAction),e.Action))||a.ZoneCalendar.Select(e=>e.Id).Distinct().Count()!=a.ZoneCalendar.Count)
                throw new InvalidOperationException("S4_ZONE_CALENDAR");
        }
        // Оставшаяся доля сохраняется; clock, уже полученная доза, TickSequence и UID не меняются.
        public static long Remaining(long remaining,long previousDuration,long nextDuration)
            =>remaining<=0?0:checked((long)Math.Ceiling((decimal)remaining*nextDuration/previousDuration));
        public static long RetimedInterval(long remaining,long sampled,long oldMinimum,long oldMaximum,long newMinimum,long newMaximum,out long nextSampled)
        {
            // Старые snapshots не хранили sampled span: сохраняем deadline и явно выводим span
            // из оставшегося в допустимых старых границах. Никакого reset/RNG/offline catch-up.
            long span=sampled>0?sampled:Math.Max(oldMinimum,Math.Min(oldMaximum,remaining));
            if(span<oldMinimum||span>oldMaximum||remaining<0||remaining>span)throw new InvalidOperationException("S4_INTERVAL_SNAPSHOT");
            if(oldMinimum==newMinimum&&oldMaximum==newMaximum){nextSampled=span;return remaining;}
            decimal rank=oldMaximum==oldMinimum?.5m:Math.Max(0,Math.Min(1,(decimal)(span-oldMinimum)/(oldMaximum-oldMinimum)));
            nextSampled=checked(newMinimum+(long)Math.Round(rank*(newMaximum-newMinimum),0,MidpointRounding.AwayFromZero));
            return Remaining(remaining,span,nextSampled);
        }
        public static S4ZoneState Reconfigure(S4ZoneState current,S4ZoneSettings next)
        {
            current.Validate();next.Validate();var z=current.Copy();var old=z.LiveSettings;
            z.NextEmissionMilliseconds=checked(z.RunningMilliseconds+RetimedInterval(Math.Max(0,z.NextEmissionMilliseconds-z.RunningMilliseconds),z.EmissionIntervalMilliseconds,old.MinimumEmissionMilliseconds,old.MaximumEmissionMilliseconds,next.MinimumEmissionMilliseconds,next.MaximumEmissionMilliseconds,out long emissionSpan));z.EmissionIntervalMilliseconds=emissionSpan;
            z.NextPsiStormMilliseconds=checked(z.RunningMilliseconds+RetimedInterval(Math.Max(0,z.NextPsiStormMilliseconds-z.RunningMilliseconds),z.PsiStormIntervalMilliseconds,old.MinimumPsiStormMilliseconds,old.MaximumPsiStormMilliseconds,next.MinimumPsiStormMilliseconds,next.MaximumPsiStormMilliseconds,out long psiSpan));z.PsiStormIntervalMilliseconds=psiSpan;
            if(z.Active!=null){long oldDuration=z.Active.Phase==S4ZoneEventPhase.Warning?old.WarningMilliseconds:old.HarmMilliseconds;
                long duration=z.Active.Phase==S4ZoneEventPhase.Warning?next.WarningMilliseconds:next.HarmMilliseconds;
                z.Active.PhaseEndsMilliseconds=checked(z.RunningMilliseconds+Remaining(z.Active.PhaseEndsMilliseconds-z.RunningMilliseconds,oldDuration,duration));
                z.Active.HarmRemainingMilliseconds=Remaining(z.Active.HarmRemainingMilliseconds,old.HarmMilliseconds,next.HarmMilliseconds);}
            foreach(var anomaly in z.Anomalies.Where(a=>a.Phase!=S4AnomalyPhase.Rest))
                anomaly.PhaseEndsMilliseconds=checked(z.RunningMilliseconds+Remaining(Math.Max(0,anomaly.PhaseEndsMilliseconds-z.RunningMilliseconds),
                    S4ZoneSimulation.PhaseDuration(anomaly.Family,anomaly.Phase,old),S4ZoneSimulation.PhaseDuration(anomaly.Family,anomaly.Phase,next)));
            foreach(var b in z.Bodies.Values){b.EventAdmissionWarningEnds=checked(z.RunningMilliseconds+Remaining(Math.Max(0,b.EventAdmissionWarningEnds-z.RunningMilliseconds),old.WarningMilliseconds,next.WarningMilliseconds));
                // Сохраняется остаток выданной дозы; новый темп не лечит и не уничтожает его.
                float rate=next.MedicineDose/next.MedicineSeconds;
                if(b.RadiationMedicineRate!=rate)b.RadiationMedicineSeconds=b.RadiationMedicineSeconds*b.RadiationMedicineRate/rate;
                if(b.PsiMedicineRate!=rate)b.PsiMedicineSeconds=b.PsiMedicineSeconds*b.PsiMedicineRate/rate;
                b.RadiationMedicineRate=rate;b.PsiMedicineRate=rate;}
            z.LiveProfileFormat=1;z.LiveSettings=next.Copy();z.Validate();return z;
        }
    }
}
