using System;
using System.Linq;

namespace DevGame.V01.Vitals
{
    public sealed class VitalsEngine
    {
        private readonly VitalsConfiguration config;
        public VitalsEngine(VitalsConfiguration configuration) { config=configuration??throw new ArgumentNullException(nameof(configuration)); }
        public VitalsState Create() => Restore(new VitalsSnapshot {ConfigurationId=config.Id,Health=config.MaxHealth,Stamina=config.MaxStamina});

        public VitalsState Restore(VitalsSnapshot s)
        {
            if(s==null)throw new ArgumentNullException(nameof(s));
            if(s.Version!=2 || s.ConfigurationId!=config.Id)throw new ArgumentException("VITALS_SNAPSHOT_VERSION_CONFIG");
            if(s.TimeMs<0 || s.LastSequence<0 || s.LastTreatmentId<0)throw new ArgumentException("VITALS_SNAPSHOT_COUNTER");
            Range(s.Health,config.MaxHealth,0.000000001m);Range(s.Stamina,config.MaxStamina,0.000000000000001m);
            Range(s.Hunger,config.MaxHunger,0.000000001m);Range(s.Thirst,config.MaxThirst,0.000000001m);
            if(s.Health==0 && s.Stamina!=0)throw new ArgumentException("VITALS_DEAD_STAMINA");
            if(s.Bleeding==null || s.Bleeding.Length>config.MaxBleedingEffects)throw new ArgumentException("VITALS_BLEED_LIMIT");
            long previous=0;
            foreach(var b in s.Bleeding)
            {
                if(b==null || b.SourceSequence<=previous || b.SourceSequence>s.LastSequence || b.ExpiresAtMs<=s.TimeMs || b.ExpiresAtMs-s.TimeMs>config.MaxIntervalMs)
                    throw new ArgumentException("VITALS_BLEED_SNAPSHOT");
                Range(b.DamagePerSecond,config.MaxHealth);if(b.DamagePerSecond==0)throw new ArgumentException("VITALS_BLEED_RATE");previous=b.SourceSequence;
            }
            var t=s.Treatment;
            if(t!=null)
            {
                if(t.OperationId<=0 || t.OperationId!=s.LastTreatmentId || t.ReadyAtMs<0 || !Enum.IsDefined(typeof(TreatmentPhase),t.Phase))throw new ArgumentException("VITALS_TREATMENT_SNAPSHOT");
                Range(t.HealAmount,config.MaxHealth);
                if(t.Phase==TreatmentPhase.Running && (t.ReadyAtMs<=s.TimeMs || t.ReadyAtMs-s.TimeMs>config.MaxIntervalMs))throw new ArgumentException("VITALS_TREATMENT_TIME");
                if(t.Phase==TreatmentPhase.AwaitingCommit && t.ReadyAtMs>s.TimeMs)throw new ArgumentException("VITALS_TREATMENT_NOT_READY");
                if(s.Health==0 && Active(t))throw new ArgumentException("VITALS_DEAD_TREATMENT");
            }
            else if(s.LastTreatmentId!=0)throw new ArgumentException("VITALS_MISSING_TREATMENT_TOMBSTONE");
            return new VitalsState(s);
        }

        /// <summary>Явное сопоставление legacy ID с конфигурацией этого engine утверждает вызывающий владелец.
        /// Метод не записывает snapshot и не восстанавливает доли, потерянные старой версией.</summary>
        public VitalsState MigrateV1(VitalsSnapshot source, string approvedLegacyConfigurationId)
        {
            if(source==null)throw new ArgumentNullException(nameof(source));
            if(string.IsNullOrWhiteSpace(approvedLegacyConfigurationId) || source.Version!=1 ||
                source.ConfigurationId!=approvedLegacyConfigurationId || approvedLegacyConfigurationId==config.Id)
                throw new ArgumentException("VITALS_MIGRATION_MAPPING_REQUIRED");
            // До проверки не меняем ни исходный DTO, ни вложенные эффекты/tombstone.
            var upgraded=new VitalsSnapshot {
                Version=2,ConfigurationId=config.Id,TimeMs=source.TimeMs,LastSequence=source.LastSequence,
                LastTreatmentId=source.LastTreatmentId,Health=source.Health,Stamina=source.Stamina,
                Hunger=source.Hunger,Thirst=source.Thirst,Bleeding=source.Bleeding,Treatment=source.Treatment
            };
            try { return Restore(upgraded); }
            catch(ArgumentException error) { throw new ArgumentException("VITALS_MIGRATION_REQUIRED", nameof(source), error); }
        }

        /// <summary>Абсолютное время симуляции в мс. Equal — пауза/повтор, backwards запрещён.</summary>
        public VitalsState AdvanceTo(VitalsState state,long targetMs,decimal exertion)
        {
            Range(exertion,1);var s=Read(state);
            if(targetMs<s.TimeMs || targetMs-s.TimeMs>config.MaxIntervalMs)throw new ArgumentOutOfRangeException(nameof(targetMs));
            long delta=targetMs-s.TimeMs;if(delta==0)return state;
            if(exertion>0 && Active(s.Treatment) && s.Treatment.CancelOnExertion)s.Treatment.Phase=TreatmentPhase.Cancelled;
            decimal damage=s.Bleeding.Sum(b=>b.DamagePerSecond*(Math.Min(targetMs,b.ExpiresAtMs)-s.TimeMs)/1000m);
            damage+=config.HungerDamagePerSecond*Exposure(delta,s.Hunger,config.MaxHunger,config.HungerPerSecond)/1000m;
            damage+=config.ThirstDamagePerSecond*Exposure(delta,s.Thirst,config.MaxThirst,config.ThirstPerSecond)/1000m;
            s.Hunger=Math.Min(config.MaxHunger,s.Hunger+config.HungerPerSecond*delta/1000m);
            s.Thirst=Math.Min(config.MaxThirst,s.Thirst+config.ThirstPerSecond*delta/1000m);
            decimal staminaRate=exertion==0?config.StaminaRecoveryPerSecond:-config.StaminaDrainPerSecond*exertion;
            s.Stamina=Clamp(s.Stamina+staminaRate*delta/1000m,config.MaxStamina);
            s.Health=Math.Max(0,s.Health-damage);s.TimeMs=targetMs;s.Bleeding=s.Bleeding.Where(b=>b.ExpiresAtMs>targetMs).ToArray();
            if(s.Health==0)Die(s);
            else if(s.Treatment!=null && s.Treatment.Phase==TreatmentPhase.Running && targetMs>=s.Treatment.ReadyAtMs)s.Treatment.Phase=TreatmentPhase.AwaitingCommit;
            return Restore(s);
        }

        /// <summary>Кровотечения разных принятых событий суммируются; повтор sequence не добавляет эффект.</summary>
        public VitalsState Damage(VitalsState state,long sequence,decimal amount,decimal bleedingPerSecond=0,long bleedingDurationMs=0)
        {
            Range(amount,config.MaxHealth);Range(bleedingPerSecond,config.MaxHealth);
            if((bleedingPerSecond==0)!=(bleedingDurationMs==0) || bleedingDurationMs<0 || bleedingDurationMs>config.MaxIntervalMs)throw new ArgumentOutOfRangeException(nameof(bleedingDurationMs));
            var s=Edit(state,sequence);if(s==null)return state;
            if(s.Health==0)return Restore(s);
            if(bleedingPerSecond>0)
            {
                if(s.Bleeding.Length==config.MaxBleedingEffects)throw new InvalidOperationException("VITALS_BLEED_LIMIT");
                var effect=new BleedingSnapshot {SourceSequence=sequence,DamagePerSecond=bleedingPerSecond,ExpiresAtMs=checked(s.TimeMs+bleedingDurationMs)};
                s.Bleeding=s.Bleeding.Concat(new[]{effect}).ToArray();
            }
            s.Health=Math.Max(0,s.Health-amount);
            if(s.Health==0)Die(s);
            else if((amount>0 || bleedingPerSecond>0) && Active(s.Treatment) && s.Treatment.CancelOnDamage)s.Treatment.Phase=TreatmentPhase.Cancelled;
            return Restore(s);
        }

        public VitalsState BeginTreatment(VitalsState state,long sequence,long operationId,long durationMs,decimal healAmount,
            bool stopBleeding,bool cancelOnDamage,bool cancelOnExertion)
        {
            Range(healAmount,config.MaxHealth);
            if(operationId<=0 || durationMs<=0 || durationMs>config.MaxIntervalMs)throw new ArgumentOutOfRangeException(nameof(durationMs));
            var s=Edit(state,sequence);if(s==null)return state;
            if(operationId<=s.LastTreatmentId)return Restore(s);
            if(s.Health==0 || Active(s.Treatment))throw new InvalidOperationException("VITALS_TREATMENT_UNAVAILABLE");
            s.LastTreatmentId=operationId;s.Treatment=new TreatmentSnapshot {OperationId=operationId,ReadyAtMs=checked(s.TimeMs+durationMs),
                Phase=TreatmentPhase.Running,HealAmount=healAmount,StopBleeding=stopBleeding,CancelOnDamage=cancelOnDamage,CancelOnExertion=cancelOnExertion};
            return Restore(s);
        }
        public VitalsState CancelTreatment(VitalsState state,long sequence,long operationId)
        {
            if(operationId<=0)throw new ArgumentOutOfRangeException(nameof(operationId));
            var s=Edit(state,sequence);if(s==null)return state;
            if(operationId<s.LastTreatmentId)return Restore(s);
            if(s.Treatment==null || s.Treatment.OperationId!=operationId)throw new InvalidOperationException("VITALS_TREATMENT_UNKNOWN");
            if(Active(s.Treatment))s.Treatment.Phase=TreatmentPhase.Cancelled;
            return Restore(s);
        }
        /// <summary>Внешний владелец обязан сначала устойчиво подтвердить расход по этому operationId.</summary>
        public VitalsState ApplyCommittedTreatment(VitalsState state,long sequence,long operationId)
        {
            if(operationId<=0)throw new ArgumentOutOfRangeException(nameof(operationId));
            var s=Edit(state,sequence);if(s==null)return state;
            if(operationId<s.LastTreatmentId)return Restore(s);
            var t=s.Treatment;
            if(t==null || t.OperationId!=operationId)throw new InvalidOperationException("VITALS_TREATMENT_UNKNOWN");
            if(t.Phase==TreatmentPhase.Completed)return Restore(s);
            if(t.Phase!=TreatmentPhase.AwaitingCommit || s.Health==0)throw new InvalidOperationException("VITALS_TREATMENT_NOT_COMMITTABLE");
            s.Health=Math.Min(config.MaxHealth,s.Health+t.HealAmount);if(t.StopBleeding)s.Bleeding=Array.Empty<BleedingSnapshot>();
            t.Phase=TreatmentPhase.Completed;return Restore(s);
        }
        /// <summary>Только после внешнего подтверждённого расхода еды/воды; повтор sequence безопасен.</summary>
        public VitalsState ApplyCommittedNutrition(VitalsState state,long sequence,decimal hungerRelief,decimal thirstRelief)
        {
            Range(hungerRelief,config.MaxHunger);Range(thirstRelief,config.MaxThirst);
            var s=Edit(state,sequence);if(s==null)return state;
            if(s.Health==0)throw new InvalidOperationException("VITALS_DEAD_NUTRITION");
            s.Hunger=Math.Max(0,s.Hunger-hungerRelief);s.Thirst=Math.Max(0,s.Thirst-thirstRelief);return Restore(s);
        }
        private VitalsSnapshot Read(VitalsState state)
        {
            if(state==null)throw new ArgumentNullException(nameof(state));var s=state.Capture();
            if(s.ConfigurationId!=config.Id)throw new ArgumentException("VITALS_STATE_CONFIG");return s;
        }
        private VitalsSnapshot Edit(VitalsState state,long sequence)
        {
            if(sequence<=0)throw new ArgumentOutOfRangeException(nameof(sequence));var s=Read(state);
            if(sequence<=s.LastSequence)return null;
            if(sequence-s.LastSequence!=1)throw new InvalidOperationException("VITALS_SEQUENCE_GAP");
            s.LastSequence=sequence;return s;
        }
        private static bool Active(TreatmentSnapshot t)=>t!=null && (t.Phase==TreatmentPhase.Running || t.Phase==TreatmentPhase.AwaitingCommit);
        private static void Die(VitalsSnapshot s) {s.Stamina=0;if(Active(s.Treatment))s.Treatment.Phase=TreatmentPhase.CancelledByDeath;}
        private static decimal Exposure(long delta,decimal value,decimal maximum,decimal rate)
        {
            if(value==maximum)return delta;if(rate==0)return 0;
            // Config/events имеют 6 знаков, ресурс — 9; rateMicro nanounits на миллисекунду точен.
            decimal distance=(maximum-value)*1000000000m;
            decimal rateMicro=rate*1000000m;
            if(rateMicro*delta<=distance)return 0;
            // Вычитаем остаток до деления: частное целое, не округлённая дробная граница.
            decimal remainder=distance%rateMicro;
            decimal crossingMs=(distance-remainder)/rateMicro+(remainder==0?0:1);
            return delta-crossingMs;
        }
        private static decimal Clamp(decimal value,decimal maximum)=>Math.Max(0,Math.Min(maximum,value));
        private static void Range(decimal value,decimal maximum,decimal quantum=0.000001m)
        {
            if(value<0 || value>maximum)throw new ArgumentOutOfRangeException(nameof(value),"VITALS_RANGE");
            if(value%quantum!=0)throw new ArgumentOutOfRangeException(nameof(value),"VITALS_PRECISION");
        }
    }
}
