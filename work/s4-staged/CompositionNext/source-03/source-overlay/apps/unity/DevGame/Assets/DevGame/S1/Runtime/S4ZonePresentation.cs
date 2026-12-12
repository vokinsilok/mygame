using System;
using System.Collections.Generic;
using UnityEngine;

namespace DevGame.S1
{
    [Serializable] public sealed class S4AnomalyRig
    {
        public string Id;
        public Transform Root;
        public ParticleSystem Rest,Preparation,Triggered,Recovery;
        public AudioSource IdleSound,TriggerSound;
        [NonSerialized] public S4AnomalyPhase LastPhase;
        [NonSerialized] public bool Initialized;
    }
    // Управляет настоящими предоставленными VFX/audio rigs; assets/сцену этот класс не генерирует.
    public sealed class S4ZonePresentation : MonoBehaviour
    {
        public S4AnomalyRig[] Anomalies=Array.Empty<S4AnomalyRig>();
        public AudioSource PermanentWarning,DetectorBeep,EmissionWarning,PsiWarning;
        readonly Dictionary<string,S4AnomalyRig> rigs=new Dictionary<string,S4AnomalyRig>();
        Guid world,admission,eventId;
        long sequence=-1;
        float nextBeep;
        public void Bind(Guid serverId,Guid admissionId)
        {
            if(serverId==Guid.Empty||admissionId==Guid.Empty)throw new ArgumentException("S4_ZONE_PRESENTATION_BIND");StopAll();world=serverId;admission=admissionId;sequence=-1;eventId=Guid.Empty;rigs.Clear();
            foreach(var rig in Anomalies){if(rig==null||string.IsNullOrWhiteSpace(rig.Id)||rigs.ContainsKey(rig.Id))throw new InvalidOperationException("S4_ANOMALY_RIG_ID");rig.Initialized=false;rigs.Add(rig.Id,rig);}
        }
        public void Receive(S4ZonePublicFrame frame)
        {
            if(frame==null||world==Guid.Empty||frame.ServerId!=world||frame.AdmissionId!=admission||frame.TickSequence<=sequence||frame.RunningMilliseconds<0||frame.Anomalies==null||frame.DetectorSignals==null||!Finite(frame.WarningDistance)||frame.WarningDistance< -1||frame.WarningDistance>15) return;
            foreach(var visual in frame.Anomalies)if(visual==null||visual.Position==null||!Enum.IsDefined(typeof(S4AnomalyFamily),visual.Family)||!Enum.IsDefined(typeof(S4AnomalyPhase),visual.Phase)||!Finite(visual.Position.X)||!Finite(visual.Position.Y)||!Finite(visual.Position.Z))return;
            sequence=frame.TickSequence;var seen=new HashSet<string>();foreach(var visual in frame.Anomalies)
            {
                if(!seen.Add(visual.Id)||!rigs.TryGetValue(visual.Id,out var rig))continue;if(rig.Root!=null)rig.Root.position=new Vector3(visual.Position.X,visual.Position.Y,visual.Position.Z);
                Set(rig.Rest,visual.Phase==S4AnomalyPhase.Rest);Set(rig.Preparation,visual.Phase==S4AnomalyPhase.Preparing);Set(rig.Triggered,visual.Phase==S4AnomalyPhase.Triggered);Set(rig.Recovery,visual.Phase==S4AnomalyPhase.Recovering);
                Loop(rig.IdleSound,visual.Phase==S4AnomalyPhase.Rest);if(visual.Phase==S4AnomalyPhase.Triggered&&(!rig.Initialized||rig.LastPhase!=visual.Phase)&&rig.TriggerSound!=null)rig.TriggerSound.Play();rig.LastPhase=visual.Phase;rig.Initialized=true;
            }
            foreach(var pair in rigs)if(!seen.Contains(pair.Key))Stop(pair.Value);
            Loop(PermanentWarning,frame.WarningDistance>=0);if(PermanentWarning!=null&&frame.WarningDistance>=0)PermanentWarning.pitch=Mathf.Lerp(2,.7f,frame.WarningDistance/15);
            float nearest=30;foreach(var signal in frame.DetectorSignals){if(signal==null||!Finite(signal.DistanceMeters)||signal.DistanceMeters<0||signal.DistanceMeters>30)continue;nearest=Mathf.Min(nearest,signal.DistanceMeters);}
            if(frame.DetectorWorking&&frame.DetectorSignals.Count>0&&Time.unscaledTime>=nextBeep){nextBeep=Time.unscaledTime+Mathf.Lerp(.1f,1.2f,nearest/30);if(DetectorBeep!=null)DetectorBeep.Play();}
            if(frame.EventId!=Guid.Empty&&frame.EventId!=eventId){eventId=frame.EventId;if(frame.EventKind==S4ZoneEventKind.Emission){if(EmissionWarning!=null)EmissionWarning.Play();}else if(PsiWarning!=null)PsiWarning.Play();}
        }
        void OnDisable(){StopAll();world=Guid.Empty;admission=Guid.Empty;sequence=-1;}
        void StopAll(){foreach(var rig in Anomalies)if(rig!=null)Stop(rig);foreach(var audio in new[]{PermanentWarning,DetectorBeep,EmissionWarning,PsiWarning})if(audio!=null)audio.Stop();}
        static void Stop(S4AnomalyRig r){Set(r.Rest,false);Set(r.Preparation,false);Set(r.Triggered,false);Set(r.Recovery,false);Loop(r.IdleSound,false);if(r.TriggerSound!=null)r.TriggerSound.Stop();r.Initialized=false;}
        static void Set(ParticleSystem p,bool on){if(p==null)return;if(on&&!p.isPlaying)p.Play(true);else if(!on&&p.isPlaying)p.Stop(true,ParticleSystemStopBehavior.StopEmitting);}
        static void Loop(AudioSource a,bool on){if(a==null)return;if(on){a.loop=true;if(!a.isPlaying)a.Play();}else if(a.isPlaying)a.Stop();}
        static bool Finite(float f)=>!float.IsNaN(f)&&!float.IsInfinity(f);
    }
}
