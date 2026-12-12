using System;
using System.Collections.Generic;

namespace DevGame.S1
{
    [Serializable] public sealed class S4AnomalyVisualFrame
    {
        public string Id;
        public S4AnomalyFamily Family;
        public S4AnomalyPhase Phase;
        public S4ZonePoint Position;
        public long PhaseEndsMilliseconds;
    }
    [Serializable] public sealed class S4DetectorSignal
    {
        public Guid ItemUid;
        public float DistanceMeters;
        // Координаты скрытого source не отправляются.
    }
    [Serializable] public sealed class S4RevealedArtifactFrame
    {
        public Guid ItemUid;
        public S4ZonePoint Position;
    }
    [Serializable] public sealed class S4ZonePublicFrame
    {
        public Guid ServerId,AdmissionId;
        public long TickSequence,RunningMilliseconds;
        public float WarningDistance=-1,Radiation,Psi,ActionMultiplier=1;
        public bool DetectorWorking,Symptoms,Impairment;
        // Этот DTO отправляется только текущему owner/admission, не общим наблюдателям.
        public bool WeatherGeometryReady,WeatherCovered;
        public Guid EventId;
        public S4ZoneEventKind EventKind;
        public S4ZoneEventPhase EventPhase;
        public long EventPhaseEndsMilliseconds,PersonalWarningEndsMilliseconds;
        public List<S4AnomalyVisualFrame> Anomalies=new List<S4AnomalyVisualFrame>();
        public List<S4DetectorSignal> DetectorSignals=new List<S4DetectorSignal>();
        public List<S4RevealedArtifactFrame> PhysicalArtifacts=new List<S4RevealedArtifactFrame>();
    }
}
