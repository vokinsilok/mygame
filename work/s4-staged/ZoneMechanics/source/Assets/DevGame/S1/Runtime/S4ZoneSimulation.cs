using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.S1
{
    [Serializable] public sealed class S4AnomalyHarmWindow
    {
        public string AnomalyId;
        public long StartMilliseconds,EndMilliseconds;
    }
    public sealed class S4AnomalyAdvance
    {
        public S4ZoneState State;
        public List<S4AnomalyHarmWindow> Harm=new List<S4AnomalyHarmWindow>();
    }
    public sealed class S4ZoneExposure
    {
        // Все значения формирует сервер по геометрии/источникам/экипировке, не RPC payload.
        public float RadiationPerSecond,PsiPerSecond,DirectDamagePerSecond;
        public bool PsiSource;
        public float EmissionHarmSeconds,PsiStormHarmSeconds,EmissionExposedSeconds,PsiStormExposedSeconds;
    }
    public sealed class S4ZoneBodyStep
    {
        public S4ZoneState Zone;
        public ExpeditionState Character;
        public S2Environment Environment;
        public float DirectDamage;
        public bool DetectorWorking;
        public List<Guid> DetectedArtifacts=new List<Guid>();
        public bool HazardSymptoms,HazardImpairment;
        public float ActionMultiplier=1;
    }
    public static class S4ZoneSimulation
    {
        public static S4ZoneState Trigger(S4ZoneState current,IEnumerable<string> serverTriggerIds)
        {
            current.Validate();var z=current.Copy();foreach(var id in serverTriggerIds.Distinct()){var a=z.Anomalies.SingleOrDefault(x=>x.Id==id)??throw new InvalidOperationException("S4_UNKNOWN_ANOMALY");if(a.Phase!=S4AnomalyPhase.Rest)continue;a.Phase=S4AnomalyPhase.Preparing;a.PhaseEndsMilliseconds=checked(z.RunningMilliseconds+Preparation(a.Family));}z.Validate();return z;
        }
        public static S4AnomalyAdvance AdvanceAnomalies(S4ZoneState before,S4ZoneState after)
        {
            before.Validate();after.Validate();if(before.ServerId!=after.ServerId||after.RunningMilliseconds<before.RunningMilliseconds||after.RunningMilliseconds-before.RunningMilliseconds>10000)throw new ArgumentException("S4_ANOMALY_CLOCK");
            var result=new S4AnomalyAdvance{State=after.Copy()};foreach(var a in result.State.Anomalies)
            {
                long cursor=before.RunningMilliseconds;
                while(cursor<after.RunningMilliseconds&&a.Phase!=S4AnomalyPhase.Rest)
                {
                    long until=Math.Min(after.RunningMilliseconds,a.PhaseEndsMilliseconds);
                    if(a.Phase==S4AnomalyPhase.Triggered&&until>cursor)result.Harm.Add(new S4AnomalyHarmWindow{AnomalyId=a.Id,StartMilliseconds=cursor,EndMilliseconds=until});cursor=until;
                    if(cursor<a.PhaseEndsMilliseconds)break;
                    switch(a.Phase){case S4AnomalyPhase.Preparing:a.Phase=S4AnomalyPhase.Triggered;a.PhaseEndsMilliseconds=checked(cursor+Active(a.Family));break;case S4AnomalyPhase.Triggered:a.Phase=S4AnomalyPhase.Recovering;a.PhaseEndsMilliseconds=checked(cursor+Recovery(a.Family));break;case S4AnomalyPhase.Recovering:a.Phase=S4AnomalyPhase.Rest;a.PhaseEndsMilliseconds=0;break;default:throw new InvalidOperationException("S4_ANOMALY_PHASE");}
                }
            }
            result.State.Validate();return result;
        }
        // Дополняет существующий единственный S2Rules.ProposeTick. Отдельного health tick здесь нет.
        public static S4ZoneBodyStep PrepareBody(S4ZoneState current,ExpeditionState character,S2Environment baseEnvironment,S4ZoneExposure exposure,S4ZonePoint position,bool chargerInReach)
        {
            current.Validate();character.Validate();position.Validate();if(exposure==null)throw new ArgumentNullException(nameof(exposure));
            foreach(var rate in new[]{exposure.RadiationPerSecond,exposure.PsiPerSecond,exposure.DirectDamagePerSecond})S4ZoneState.Range(rate,0,500);
            S4ZoneState.Range(exposure.EmissionHarmSeconds,0,10);S4ZoneState.Range(exposure.PsiStormHarmSeconds,0,10);S4ZoneState.Range(exposure.EmissionExposedSeconds,0,exposure.EmissionHarmSeconds);S4ZoneState.Range(exposure.PsiStormExposedSeconds,0,exposure.PsiStormHarmSeconds);
            var z=current.Copy();var c=character.Copy();var b=S4ZoneArtifactRules.Body(z,c);long delta=z.RunningMilliseconds-b.LastTickMilliseconds;if(delta<0||delta>10000)throw new InvalidOperationException("S4_BODY_SIMULATION_GAP");float dt=delta/1000f;
            var result=new S4ZoneBodyStep{Zone=z,Character=c,Environment=baseEnvironment};if(dt==0)return result;b.LastTickMilliseconds=z.RunningMilliseconds;
            if(c.Vitals.Life==S2LifeState.Dead){b.DetectorActive=false;b.RechargeBatteryUid=Guid.Empty;return result;}
            bool conscious=c.Vitals.Life==S2LifeState.Conscious&&!c.Vitals.Sleeping;
            bool offhandValid=b.OffhandUid==Guid.Empty||c.Items.Any(i=>i.Id==b.OffhandUid&&i.Template==S1ItemTemplate.Knife&&i.H>0&&i.ParentId==Guid.Empty&&(i.Slot==S1ItemSlot.Storage||i.Slot==S1ItemSlot.Sheath));
            result.DetectorWorking=b.DetectorActive&&conscious&&offhandValid&&c.HandsId==c.DetectorId&&c.DetectorId!=Guid.Empty&&c.DetectorChargeSeconds>0;
            if(result.DetectorWorking)
            {
                float powered=Math.Min(dt,c.DetectorChargeSeconds);c.ConsumeDetectorCharge(dt);
                // Scan only when that interval had battery energy. Physical source becomes common to all players.
                if(powered>0)foreach(var field in z.Fields)foreach(var item in field.Items){double distance=position.Distance(item.Position);if(distance<=30)result.DetectedArtifacts.Add(item.Item.Id);if(distance<=3)item.Revealed=true;}
                if(c.DetectorChargeSeconds<=0)b.DetectorActive=false;
            }
            else {b.DetectorActive=false;b.OffhandUid=Guid.Empty;b.BoltOffhand=false;}
            if(b.RechargeBatteryUid!=Guid.Empty)
            {
                var battery=c.Items.SingleOrDefault(i=>i.Id==b.RechargeBatteryUid&&i.Template==S1ItemTemplate.Battery&&i.ParentId==Guid.Empty&&i.Slot==S1ItemSlot.Hands);
                if(!chargerInReach||!conscious||battery==null||position.Distance(b.RechargePosition)>.15)b.RechargeBatteryUid=Guid.Empty;
                else {battery.ChargeSeconds=Math.Min(3600,battery.ChargeSeconds+6*dt);if(battery.ChargeSeconds>=3600)b.RechargeBatteryUid=Guid.Empty;}
            }
            var benefits=S4ZoneArtifactRules.Benefits(c,dt);float artifactRadiation=S4ZoneArtifactRules.RadiationRate(c,dt);
            // Истощение только активных мест. Нулевой Charge — инертный остаток с тем же UID; recharge API отсутствует.
            foreach(var item in c.Items.Where(i=>S4ZoneArtifactRules.IsActive(c,i)))item.ChargeSeconds=Math.Max(0,item.ChargeSeconds-dt);
            float emissionShield=ConsumeSpecialProtection(c,S4ZoneItems.EmissionProtection,exposure.EmissionHarmSeconds);
            float psiShield=ConsumeSpecialProtection(c,S4ZoneItems.PsiProtection,exposure.PsiStormHarmSeconds);
            var env=baseEnvironment;env.PsiSource=exposure.PsiSource||exposure.PsiPerSecond>0||exposure.PsiStormExposedSeconds>0;
            // Authored event intensity: 1 dose/s; достаточная100%защита даёт ровно0 входа.
            env.RadiationPerSecond=exposure.RadiationPerSecond+artifactRadiation+exposure.EmissionExposedSeconds/dt*(1-emissionShield);
            env.PsiPerSecond=exposure.PsiPerSecond+exposure.PsiStormExposedSeconds/dt*(1-psiShield);
            env.RadiationReliefPerSecond=Math.Min(dt,b.RadiationMedicineSeconds)/dt*25/60;env.PsiReliefPerSecond=Math.Min(dt,b.PsiMedicineSeconds)/dt*25/60;
            b.RadiationMedicineSeconds=Math.Max(0,b.RadiationMedicineSeconds-dt);b.PsiMedicineSeconds=Math.Max(0,b.PsiMedicineSeconds-dt);
            env.ArtifactStaminaRecovery=benefits.StaminaRecovery;env.ArtifactBleedingReduction=benefits.BleedingReduction;env.ArtifactTemperatureResistance=benefits.TemperatureResistance;
            result.Environment=env;result.DirectDamage=exposure.DirectDamagePerSecond*dt;float hazard=Math.Max(c.Vitals.Radiation,c.Vitals.Psi);result.HazardSymptoms=hazard>=25;result.HazardImpairment=hazard>=50;result.ActionMultiplier=hazard>=50?.85f:1;
            c.Validate();z.Validate();return result;
        }
        static float ConsumeSpecialProtection(ExpeditionState c,S1ItemTemplate type,float seconds)
        {
            if(seconds<=0)return 0;float shield=0;foreach(var item in c.Items.Where(i=>i.Template==type&&i.ParentId==Guid.Empty&&i.H>0&&(i.Slot==S1ItemSlot.Armor||i.Slot==S1ItemSlot.Headgear)))
            {float usable=Math.Min(seconds,item.ChargeSeconds);shield=Math.Min(1,shield+item.H/100*usable/seconds);item.ChargeSeconds=Math.Max(0,item.ChargeSeconds-seconds);}return shield;
        }
        public static float WarningDistance(S4ZoneState z,S4ZonePoint serverPosition)
        {double distance=double.PositiveInfinity;foreach(var a in z.Anomalies)distance=Math.Min(distance,Math.Max(0,serverPosition.Distance(a.Center)-a.TriggerRadius));return distance<=15?(float)distance:-1;}
        public static float DamagePerSecond(S4AnomalyFamily family){switch(family){case S4AnomalyFamily.Fire:return 20;case S4AnomalyFamily.Gravity:return 35;case S4AnomalyFamily.Acid:return 12;case S4AnomalyFamily.Electric:return 45;default:throw new ArgumentOutOfRangeException(nameof(family));}}
        static long Preparation(S4AnomalyFamily f)=>f==S4AnomalyFamily.Fire?450:f==S4AnomalyFamily.Gravity?800:f==S4AnomalyFamily.Acid?400:250;
        static long Active(S4AnomalyFamily f)=>f==S4AnomalyFamily.Fire?1000:f==S4AnomalyFamily.Gravity?750:f==S4AnomalyFamily.Acid?3000:500;
        static long Recovery(S4AnomalyFamily f)=>f==S4AnomalyFamily.Fire?5000:f==S4AnomalyFamily.Gravity?7000:f==S4AnomalyFamily.Acid?5000:4000;
    }
}
