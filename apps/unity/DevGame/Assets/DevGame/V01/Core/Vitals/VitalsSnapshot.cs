using System;

namespace DevGame.V01.Vitals
{
    public enum TreatmentPhase { Running=1, AwaitingCommit=2, Completed=3, Cancelled=4, CancelledByDeath=5 }

    /// <summary>DTO сохранения. Входные данные проверяются Restore; сам DTO не является runtime-состоянием.</summary>
    [Serializable]
    public sealed class VitalsSnapshot
    {
        public int Version=2;
        public string ConfigurationId;
        public long TimeMs, LastSequence, LastTreatmentId;
        public decimal Health, Stamina, Hunger, Thirst;
        public BleedingSnapshot[] Bleeding=Array.Empty<BleedingSnapshot>();
        public TreatmentSnapshot Treatment;
    }
    [Serializable]
    public sealed class BleedingSnapshot
    {
        public long SourceSequence, ExpiresAtMs;
        public decimal DamagePerSecond;
    }
    [Serializable]
    public sealed class TreatmentSnapshot
    {
        public long OperationId, ReadyAtMs;
        public TreatmentPhase Phase;
        public decimal HealAmount;
        public bool StopBleeding, CancelOnDamage, CancelOnExertion;
    }
}
