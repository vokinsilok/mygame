using System.Linq;

namespace DevGame.V01.Vitals
{
    /// <summary>Неизменяемое состояние одного персонажа. Модель не владеет inventory или wall clock.</summary>
    public sealed class VitalsState
    {
        private readonly VitalsSnapshot data;
        internal VitalsState(VitalsSnapshot snapshot) { data=Clone(snapshot); }
        public decimal Health => data.Health;
        public decimal Stamina => data.Stamina;
        public decimal Hunger => data.Hunger;
        public decimal Thirst => data.Thirst;
        public bool IsDead => data.Health==0;
        public long TimeMs => data.TimeMs;
        public long LastSequence => data.LastSequence;
        public TreatmentPhase? TreatmentPhase => data.Treatment?.Phase;
        public VitalsSnapshot Capture() => Clone(data);
        private static VitalsSnapshot Clone(VitalsSnapshot s) => new VitalsSnapshot {
            Version=s.Version,ConfigurationId=s.ConfigurationId,TimeMs=s.TimeMs,LastSequence=s.LastSequence,
            LastTreatmentId=s.LastTreatmentId,Health=s.Health,Stamina=s.Stamina,Hunger=s.Hunger,Thirst=s.Thirst,
            Bleeding=s.Bleeding.Select(b=>new BleedingSnapshot {SourceSequence=b.SourceSequence,ExpiresAtMs=b.ExpiresAtMs,DamagePerSecond=b.DamagePerSecond}).ToArray(),
            Treatment=s.Treatment==null?null:new TreatmentSnapshot {OperationId=s.Treatment.OperationId,ReadyAtMs=s.Treatment.ReadyAtMs,
                Phase=s.Treatment.Phase,HealAmount=s.Treatment.HealAmount,StopBleeding=s.Treatment.StopBleeding,
                CancelOnDamage=s.Treatment.CancelOnDamage,CancelOnExertion=s.Treatment.CancelOnExertion}
        };
    }
}
