from pathlib import Path
p=Path(__file__).parent/'proposed/apps/unity/DevGame/Assets/DevGame/S1';new=Path(__file__).parent/'source/apps/unity/DevGame/Assets/DevGame/S1'
def change(f,a,b):
 s=f.read_text();assert a in s,(f,a[:80]);f.write_text(s.replace(a,b))
f=new/'Runtime/S4ZoneClimateConfiguration.cs'
change(f,'public float MedicineDose=25,MedicineSeconds=60;','''public float MedicineDose=25,MedicineSeconds=60;
        public float FireDamagePerSecond=20,GravityDamagePerSecond=35,AcidDamagePerSecond=12,ElectricDamagePerSecond=45;
        public float AnomalyPreparationScale=1,AnomalyActiveScale=1,AnomalyRecoveryScale=1;''')
change(f,'S4ZoneState.Range(MedicineDose,1,100);','''foreach(float damage in new[]{FireDamagePerSecond,GravityDamagePerSecond,AcidDamagePerSecond,ElectricDamagePerSecond})S4ZoneState.Range(damage,0,100);
            foreach(float scale in new[]{AnomalyPreparationScale,AnomalyActiveScale,AnomalyRecoveryScale})S4ZoneState.Range(scale,.1f,10);
            S4ZoneState.Range(MedicineDose,1,100);''')
change(f,'            add("zone.medicine.dose"','''            add("zone.anomaly.fire.damage","Аномалии: огонь",20,0,100,"HP/с",false);
            add("zone.anomaly.gravity.damage","Аномалии: гравитация",35,0,100,"HP/с",false);
            add("zone.anomaly.acid.damage","Аномалии: кислота",12,0,100,"HP/с",false);
            add("zone.anomaly.electric.damage","Аномалии: электричество",45,0,100,"HP/с",false);
            add("zone.anomaly.preparation.scale","Аномалии: подготовка",1,.1m,10,"×",false);
            add("zone.anomaly.active.scale","Аномалии: воздействие",1,.1m,10,"×",false);
            add("zone.anomaly.recovery.scale","Аномалии: восстановление",1,.1m,10,"×",false);
            add("zone.medicine.dose"''')
change(f,'MedicineDose=(float)Read(a,"zone.medicine.dose"),MedicineSeconds=(float)Read(a,"zone.medicine.seconds")','''MedicineDose=(float)Read(a,"zone.medicine.dose"),MedicineSeconds=(float)Read(a,"zone.medicine.seconds"),
                FireDamagePerSecond=(float)Read(a,"zone.anomaly.fire.damage"),GravityDamagePerSecond=(float)Read(a,"zone.anomaly.gravity.damage"),
                AcidDamagePerSecond=(float)Read(a,"zone.anomaly.acid.damage"),ElectricDamagePerSecond=(float)Read(a,"zone.anomaly.electric.damage"),
                AnomalyPreparationScale=(float)Read(a,"zone.anomaly.preparation.scale"),AnomalyActiveScale=(float)Read(a,"zone.anomaly.active.scale"),AnomalyRecoveryScale=(float)Read(a,"zone.anomaly.recovery.scale")''')
change(f,'            foreach(var b in z.Bodies.Values)', '''            foreach(var anomaly in z.Anomalies.Where(a=>a.Phase!=S4AnomalyPhase.Rest))
                anomaly.PhaseEndsMilliseconds=checked(z.RunningMilliseconds+Remaining(Math.Max(0,anomaly.PhaseEndsMilliseconds-z.RunningMilliseconds),
                    S4ZoneSimulation.PhaseDuration(anomaly.Family,anomaly.Phase,old),S4ZoneSimulation.PhaseDuration(anomaly.Family,anomaly.Phase,next)));
            foreach(var b in z.Bodies.Values)''')
f=p/'Runtime/S4ZoneSimulation.cs'
change(f,'Preparation(a.Family)','PhaseDuration(a.Family,S4AnomalyPhase.Preparing,z.LiveSettings)')
change(f,'Active(a.Family)','PhaseDuration(a.Family,S4AnomalyPhase.Triggered,result.State.LiveSettings)')
change(f,'Recovery(a.Family)','PhaseDuration(a.Family,S4AnomalyPhase.Recovering,result.State.LiveSettings)')
change(f,'public static float DamagePerSecond(S4AnomalyFamily family){switch(family){case S4AnomalyFamily.Fire:return 20;case S4AnomalyFamily.Gravity:return 35;case S4AnomalyFamily.Acid:return 12;case S4AnomalyFamily.Electric:return 45;default:throw new ArgumentOutOfRangeException(nameof(family));}}', '''public static float DamagePerSecond(S4AnomalyFamily family,S4ZoneSettings settings=null)
        {var s=settings??new S4ZoneSettings();switch(family){case S4AnomalyFamily.Fire:return s.FireDamagePerSecond;case S4AnomalyFamily.Gravity:return s.GravityDamagePerSecond;case S4AnomalyFamily.Acid:return s.AcidDamagePerSecond;case S4AnomalyFamily.Electric:return s.ElectricDamagePerSecond;default:throw new ArgumentOutOfRangeException(nameof(family));}}
        public static long PhaseDuration(S4AnomalyFamily family,S4AnomalyPhase phase,S4ZoneSettings settings)
        {switch(phase){case S4AnomalyPhase.Preparing:return Math.Max(1,(long)Math.Ceiling(Preparation(family)*settings.AnomalyPreparationScale));case S4AnomalyPhase.Triggered:return Math.Max(1,(long)Math.Ceiling(Active(family)*settings.AnomalyActiveScale));case S4AnomalyPhase.Recovering:return Math.Max(1,(long)Math.Ceiling(Recovery(family)*settings.AnomalyRecoveryScale));default:throw new ArgumentOutOfRangeException(nameof(phase));}}''')
change(p/'Server/S4ZoneServerBridge.cs','S4ZoneSimulation.DamagePerSecond(a.Family)','S4ZoneSimulation.DamagePerSecond(a.Family,z.LiveSettings)')
f=new/'Server/S4ZoneClimateAdministrationServer.cs'
change(f,'        void ApplyS4ZoneOperator(','''        static T S4OperatorEnum<T>(JObject args,string key) where T:struct
        {if(args[key]?.Type!=JTokenType.String||!Enum.TryParse<T>((string)args[key],out var result)||!Enum.IsDefined(typeof(T),result))throw new InvalidOperationException("Выберите допустимое действие: "+key);return result;}
        void ApplyS4ZoneOperator(''')
s=f.read_text().replace('S3Enum<S4ZoneOperatorAction>','S4OperatorEnum<S4ZoneOperatorAction>').replace('S3Enum<S4ClimateOperatorAction>','S4OperatorEnum<S4ClimateOperatorAction>').replace('S3Enum<S4Weather>','S4OperatorEnum<S4Weather>').replace('S3Enum<S4CalendarOperatorAction>','S4OperatorEnum<S4CalendarOperatorAction>');f.write_text(s)
