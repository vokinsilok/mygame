using System;
using DevGame.V01.Vitals;

namespace DevGame.V01.Runtime.Vitals
{
    public enum ServerDeathCause { Environment, Threat }

    /// <summary>Неизменяемое событие авторитетного перехода; DTO capture выдаётся отдельной копией.</summary>
    public sealed class ServerDeath
    {
        readonly VitalsConfiguration configuration;
        readonly VitalsRuntimeCapture capture;
        public Guid DeathId { get; }=Guid.NewGuid();
        public ServerDeathCause Cause { get; }
        public Guid? Source { get; }
        public long SimulationTick { get; }
        public string CauseCode=>Cause==ServerDeathCause.Threat?"THREAT":"ENVIRONMENT";
        internal ServerDeath(VitalsConfiguration configuration,VitalsRuntimeCapture capture,ServerDeathCause cause,Guid? source,long tick)
        {
            if(capture?.Snapshot==null||capture.Snapshot.Health!=0||tick<0)throw new ArgumentException("VITALS_DEATH_CAPTURE");
            this.configuration=configuration;this.capture=new CharacterVitalsRuntime(configuration,capture).Capture();
            Cause=cause;Source=source;SimulationTick=tick;
        }
        public VitalsRuntimeCapture Capture()=>new CharacterVitalsRuntime(configuration,capture).Capture();
    }
}
