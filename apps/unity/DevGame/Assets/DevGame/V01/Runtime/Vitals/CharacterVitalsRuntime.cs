using System;
using DevGame.V01.Vitals;

namespace DevGame.V01.Runtime.Vitals
{
    [Serializable]
    public sealed class VitalsRuntimeCapture
    {
        public VitalsSnapshot Snapshot;
        public decimal FractionalMilliseconds;
    }

    /// <summary>Один сериализованный серверный владелец. Capture — перенос состояния, не постоянное хранилище.</summary>
    public sealed class CharacterVitalsRuntime
    {
        private readonly VitalsEngine engine;
        private readonly VitalsConfiguration config;
        private VitalsState state;
        private decimal fractionalMilliseconds;
        public bool Suspended { get; private set; }
        public int DeathTransitions { get; private set; }
        public VitalsState State => state;

        public CharacterVitalsRuntime(VitalsConfiguration configuration, VitalsRuntimeCapture restored)
        {
            config=configuration??throw new ArgumentNullException(nameof(configuration));
            engine=new VitalsEngine(config);
            if(restored==null || restored.Snapshot==null)throw new ArgumentException("VITALS_RUNTIME_RESTORE_REQUIRED");
            if(restored.FractionalMilliseconds<0 || restored.FractionalMilliseconds>=1)
                throw new ArgumentOutOfRangeException(nameof(restored),"VITALS_RUNTIME_FRACTION");
            state=engine.Restore(restored.Snapshot);fractionalMilliseconds=restored.FractionalMilliseconds;
        }
        public VitalsRuntimeCapture Capture()=>new VitalsRuntimeCapture {Snapshot=state.Capture(),FractionalMilliseconds=fractionalMilliseconds};
        public void Suspend()=>Suspended=true;
        public void Resume()=>Suspended=false;

        public bool Step(decimal seconds,bool moving,bool sprintRequested)
        {
            if(seconds<0 || seconds>1)throw new ArgumentOutOfRangeException(nameof(seconds),"VITALS_RUNTIME_STEP");
            if(Suspended || seconds==0)return false;
            decimal total=fractionalMilliseconds+seconds*1000m;
            long milliseconds=(long)decimal.Truncate(total);
            decimal nextFraction=total-milliseconds;
            bool sprint=moving && sprintRequested && !state.IsDead && state.Stamina>0 &&
                state.Stamina>=config.StaminaDrainPerSecond*milliseconds/1000m;
            var advanced=engine.AdvanceTo(state,checked(state.TimeMs+milliseconds),sprint?1:0);
            Accept(advanced);fractionalMilliseconds=nextFraction;
            return sprint;
        }
        public void Damage(decimal amount,decimal bleedingRate=0,long bleedingDurationMs=0)
        { RequireActive();Accept(engine.Damage(state,checked(state.LastSequence+1),amount,bleedingRate,bleedingDurationMs)); }
        public void BeginTreatment(long operationId,long durationMs,decimal heal,bool stopBleeding,bool cancelOnDamage,bool cancelOnExertion)
        { RequireActive();Accept(engine.BeginTreatment(state,checked(state.LastSequence+1),operationId,durationMs,heal,stopBleeding,cancelOnDamage,cancelOnExertion)); }
        public void CancelTreatment(long operationId)
        { RequireActive();Accept(engine.CancelTreatment(state,checked(state.LastSequence+1),operationId)); }
        // Inventory commit здесь не реализован: адаптер не предоставляет бесплатный completion/consume.
        private void RequireActive() { if(Suspended)throw new InvalidOperationException("VITALS_RUNTIME_SUSPENDED"); }
        private void Accept(VitalsState next) { if(!state.IsDead && next.IsDead)DeathTransitions++;state=next; }
    }
}
