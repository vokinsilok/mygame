from pathlib import Path
p=Path(__file__).parent/'proposed/apps/unity/DevGame/Assets/DevGame/S1'
def edit(name,old,new):
 f=p/name;s=f.read_text();assert old in s,(name,old[:80]);f.write_text(s.replace(old,new))
edit('Runtime/S3Administration.cs','public List<S3AuditEntry> RecentAudit=', 'public List<S4ZoneCalendarEntry> ZoneCalendar=new List<S4ZoneCalendarEntry>();\n        public List<S3AuditEntry> RecentAudit=')
edit('Runtime/S3Administration.cs','.Concat(S4LiveConfiguration.Definitions)', '.Concat(S4LiveConfiguration.Definitions).Concat(S4ZoneClimateConfiguration.Definitions)')
edit('Runtime/S4LiveConfiguration.cs','BuildTerritories(administration).Validate();','S4ZoneClimateConfiguration.Validate(administration);\n            BuildTerritories(administration).Validate();')
edit('Runtime/S4LiveConfiguration.cs','S4VehicleSettings vehicleContent=null)','S4VehicleSettings vehicleContent=null,S4ClimateSettings climateContent=null)')
edit('Runtime/S4LiveConfiguration.cs','BuildTerritories(administration),vehicles);','BuildTerritories(administration),vehicles,S4ZoneClimateConfiguration.Zone(administration),S4ZoneClimateConfiguration.Climate(administration,climateContent));')
edit('Runtime/S4LiveConfiguration.cs','readonly S4VehicleSettings vehicles;','readonly S4VehicleSettings vehicles;\n        readonly S4ZoneSettings zone;\n        readonly S4ClimateSettings climate;')
edit('Runtime/S4LiveConfiguration.cs','S4VehicleSettings vehicleSource)\n        {WorldId=world;AdministrationRevision=revision;territories=source.Copy();vehicles=CopyVehicles(vehicleSource);}', 'S4VehicleSettings vehicleSource,S4ZoneSettings zoneSource,S4ClimateSettings climateSource)\n        {WorldId=world;AdministrationRevision=revision;territories=source.Copy();vehicles=CopyVehicles(vehicleSource);zone=zoneSource.Copy();climate=CopyClimate(climateSource);}')
edit('Runtime/S4LiveConfiguration.cs','public int MaximumParallelMainBattles', 'public S4ZoneSettings Zone()=>zone.Copy();\n        public S4ClimateSettings Climate()=>CopyClimate(climate);\n        static S4ClimateSettings CopyClimate(S4ClimateSettings source)=>JsonConvert.DeserializeObject<S4ClimateSettings>(JsonConvert.SerializeObject(source));\n        public int MaximumParallelMainBattles')
edit('Runtime/S4ZoneState.cs','public float RadiationMedicineSeconds,PsiMedicineSeconds;', 'public float RadiationMedicineSeconds,PsiMedicineSeconds;\n        // Явные defaults мигрируют старые тела без сброса оставшегося лечения.\n        public float RadiationMedicineRate=25f/60,PsiMedicineRate=25f/60;')
edit('Runtime/S4ZoneState.cs','public bool LegacyFieldImported;', 'public bool LegacyFieldImported;\n        public S4ZoneSettings LiveSettings=new S4ZoneSettings();')
edit('Runtime/S4ZoneState.cs','n.Active=Active?.Copy();','n.LiveSettings=LiveSettings.Copy();n.Active=Active?.Copy();')
edit('Runtime/S4ZoneState.cs','if(ServerId==Guid.Empty','if(LiveSettings==null)throw new InvalidDataException("S4_ZONE_LIVE_SETTINGS");LiveSettings.Validate();\n            if(ServerId==Guid.Empty')
edit('Runtime/S4ZoneState.cs','Range(b.RadiationMedicineSeconds,0,60);Range(b.PsiMedicineSeconds,0,60);','Range(b.RadiationMedicineSeconds,0,360000);Range(b.PsiMedicineSeconds,0,360000);Range(b.RadiationMedicineRate,1f/3600,100);Range(b.PsiMedicineRate,1f/3600,100);')
edit('Runtime/S4ZoneState.cs','Active.HarmRemainingMilliseconds>180000','Active.HarmRemainingMilliseconds>3600000')
# Bound the active warning/harm snapshot structurally rather than to the original BAL duration.
edit('Runtime/S4ZoneState.cs','Active.PhaseEndsMilliseconds<RunningMilliseconds||','Active.PhaseEndsMilliseconds<RunningMilliseconds||Active.PhaseEndsMilliseconds-RunningMilliseconds>3600000||')
edit('Runtime/S4ZoneEventRules.cs','s.RunningMilliseconds+300000','s.RunningMilliseconds+s.LiveSettings.WarningMilliseconds')
edit('Runtime/S4ZoneEventRules.cs','Interval(s,90,150)','IntervalMilliseconds(s,s.LiveSettings.MinimumEmissionMilliseconds,s.LiveSettings.MaximumEmissionMilliseconds)')
edit('Runtime/S4ZoneEventRules.cs','Interval(s,120,180)','IntervalMilliseconds(s,s.LiveSettings.MinimumPsiStormMilliseconds,s.LiveSettings.MaximumPsiStormMilliseconds)')
edit('Runtime/S4ZoneEventRules.cs','PhaseEndsMilliseconds=checked(cursor+300000)','PhaseEndsMilliseconds=checked(cursor+s.LiveSettings.WarningMilliseconds),HarmRemainingMilliseconds=s.LiveSettings.HarmMilliseconds')
f=p/'Runtime/S4ZoneEventRules.cs';s=f.read_text();i=s.index('        static long Interval(');j=s.index('\n',s.index('\n',i)+1) if False else 0
# Keep original unused helper out of the live path; one deterministic RNG draw per new interval.
s=s[:i]+'''        static long IntervalMilliseconds(S4ZoneState s,long minimum,long maximum)
        {uint x=s.RandomState;x^=x<<13;x^=x>>17;x^=x<<5;s.RandomState=x;return checked(minimum+(long)(x%(ulong)(maximum-minimum+1)));}
'''+s[i:];f.write_text(s)
edit('Runtime/S4ZoneSimulation.cs','float dt=delta/1000f;', 'float dt=delta/1000f;var settings=z.LiveSettings;S4ZoneArtifactRules.Bind(c,settings);')
edit('Runtime/S4ZoneSimulation.cs','distance<=30','distance<=settings.DetectorMeters')
edit('Runtime/S4ZoneSimulation.cs','distance<=3)','distance<=settings.RevealMeters)')
edit('Runtime/S4ZoneSimulation.cs','battery.ChargeSeconds+6*dt','battery.ChargeSeconds+settings.BatteryChargePerSecond*dt')
edit('Runtime/S4ZoneSimulation.cs','item.ChargeSeconds-dt','item.ChargeSeconds-settings.ArtifactDrainPerSecond*dt')
# Effects are averaged over only the powered fraction of this same tick, even at faster drain.
edit('Runtime/S4ZoneSimulation.cs','Benefits(c,dt);float artifactRadiation=S4ZoneArtifactRules.RadiationRate(c,dt);','Benefits(c,settings.ArtifactDrainPerSecond*dt);float artifactRadiation=S4ZoneArtifactRules.RadiationRate(c,settings.ArtifactDrainPerSecond*dt);')
edit('Runtime/S4ZoneSimulation.cs','exposure.EmissionExposedSeconds/dt*(1-emissionShield)','exposure.EmissionExposedSeconds/dt*(1-emissionShield)*settings.EmissionDosePerSecond')
edit('Runtime/S4ZoneSimulation.cs','exposure.PsiStormExposedSeconds/dt*(1-psiShield)','exposure.PsiStormExposedSeconds/dt*(1-psiShield)*settings.PsiStormDosePerSecond')
edit('Runtime/S4ZoneSimulation.cs','/dt*25/60;env.PsiReliefPerSecond=Math.Min(dt,b.PsiMedicineSeconds)/dt*25/60;', '/dt*b.RadiationMedicineRate;env.PsiReliefPerSecond=Math.Min(dt,b.PsiMedicineSeconds)/dt*b.PsiMedicineRate;')
edit('Runtime/S4ZoneSimulation.cs','return distance<=15?', 'return distance<=z.LiveSettings.WarningMeters?')
edit('Runtime/S4ZoneArtifactRules.cs','public static int ActivePlaces', '''public static void Bind(ExpeditionState character,S4ZoneSettings settings)
        {if(character==null||settings==null)throw new ArgumentNullException();character.S4RuntimeZoneSettings=settings;}
        public static int ActivePlaces''')
edit('Runtime/S4ZoneArtifactRules.cs','profile.BenefitFraction*(activeSeconds>', 'profile.BenefitFraction*(c.S4RuntimeZoneSettings?.ArtifactBenefitScale??1)*(activeSeconds>')
edit('Runtime/S4ZoneArtifactRules.cs','Profile(i.Id,Guid.Empty).RadiationPerSecond*(seconds>', 'Profile(i.Id,Guid.Empty).RadiationPerSecond*(c.S4RuntimeZoneSettings?.ArtifactRadiationScale??1)*(seconds>')
edit('Runtime/S4ZoneArtifactRules.cs','if(psi)body.PsiMedicineSeconds=60;else body.RadiationMedicineSeconds=60;', 'if(psi){body.PsiMedicineSeconds=z.LiveSettings.MedicineSeconds;body.PsiMedicineRate=z.LiveSettings.MedicineDose/z.LiveSettings.MedicineSeconds;}else{body.RadiationMedicineSeconds=z.LiveSettings.MedicineSeconds;body.RadiationMedicineRate=z.LiveSettings.MedicineDose/z.LiveSettings.MedicineSeconds;}')
edit('Runtime/S4ZoneArtifactRules.cs','public float S4ArtifactCarryFraction', '[NonSerialized] internal S4ZoneSettings S4RuntimeZoneSettings;\n        public float S4ArtifactCarryFraction')
edit('Runtime/S4Climate.cs','static void Validate(S4ClimateSettings settings)','public static void Validate(S4ClimateSettings settings)')
edit('Runtime/S4Climate.cs','        public static S4ClimateFrame Sample(','''        public static S4ClimateState SetTime(S4ClimateState current,double hour,S4ClimateSettings settings)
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
            state.NextWeatherMilliseconds=checked(state.RunningMilliseconds+S4ZoneClimateConfiguration.Remaining(state.NextWeatherMilliseconds-state.RunningMilliseconds,
                previous.MinimumWeatherMilliseconds+previous.MaximumWeatherMilliseconds,next.MinimumWeatherMilliseconds+next.MaximumWeatherMilliseconds));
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
        public static S4ClimateFrame Sample(''')
