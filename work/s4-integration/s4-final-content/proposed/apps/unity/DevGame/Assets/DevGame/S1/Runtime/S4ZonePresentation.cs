using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DevGame.S1
{
    [Serializable] public sealed class S4AnomalyRig
    {
        public string Id;
        public Transform Root;
        public ParticleSystem Rest,Preparation,Triggered,Recovery;
        public AudioSource IdleSound,TriggerSound;
        public float PreparationParticlesPerSecond=24;
        [NonSerialized] public S4AnomalyPhase LastPhase;
        [NonSerialized] public bool Initialized;
    }
    [Serializable] public sealed class S4AnomalyFamilyBinding
    {
        public S4AnomalyFamily Family;
        public S4AnomalyRig Template;
    }
    // Only committed owner-private visible points. No field catalog, hidden source positions, gameplay collider, UID creation or damage.
    public sealed class S4ZonePresentation : MonoBehaviour
    {
        public S1Game Game;
        public S4AnomalyRig[] Anomalies=Array.Empty<S4AnomalyRig>();
        public S4AnomalyFamilyBinding[] Families=Array.Empty<S4AnomalyFamilyBinding>();
        public GameObject RevealedArtifactPrefab;
        public Transform RuntimeVisualRoot;
        public AudioSource PermanentWarning,DetectorBeep,EmissionWarning,PsiWarning;
        public const int MaximumVisibleAnomalies=64,MaximumVisibleArtifacts=128;
        readonly Dictionary<string,S4AnomalyRig> rigs=new Dictionary<string,S4AnomalyRig>();
        readonly Dictionary<string,S4AnomalyFamily> dynamicFamilies=new Dictionary<string,S4AnomalyFamily>();
        readonly Dictionary<Guid,GameObject> artifacts=new Dictionary<Guid,GameObject>();
        Guid world,admission,eventId;long sequence=-1;float nextBeep;double received;string ownerScope="",ownerBody="";
        public void Bind(Guid serverId,Guid admissionId)
        {
            if(serverId==Guid.Empty||admissionId==Guid.Empty)throw new ArgumentException("S4_ZONE_PRESENTATION_BIND");StopAll(true);world=serverId;admission=admissionId;sequence=-1;eventId=Guid.Empty;rigs.Clear();
            foreach(var rig in Anomalies){if(rig==null||string.IsNullOrWhiteSpace(rig.Id)||rigs.ContainsKey(rig.Id))throw new InvalidOperationException("S4_ANOMALY_RIG_ID");rig.Initialized=false;rigs.Add(rig.Id,rig);}
            if(Families.Length!=4||Families.Any(f=>f==null||f.Template?.Root==null)||Families.Select(f=>f.Family).Distinct().Count()!=4)throw new InvalidOperationException("S4_ANOMALY_FOUR_FAMILY_TEMPLATES_REQUIRED");
            foreach(var f in Families)if(f.Template.Rest==null||f.Template.Preparation==null||f.Template.Triggered==null||f.Template.Recovery==null||f.Template.IdleSound==null||f.Template.TriggerSound==null)throw new InvalidOperationException("S4_ANOMALY_COMPLETE_PHASE_BINDING");
            if(RevealedArtifactPrefab==null||RuntimeVisualRoot==null)throw new InvalidOperationException("S4_ARTIFACT_PRESENTATION_BINDING");
        }
        public void Receive(S4ZonePublicFrame frame)
        {
            if(frame==null||world==Guid.Empty||frame.ServerId!=world||frame.AdmissionId!=admission||frame.TickSequence<=sequence||frame.RunningMilliseconds<0||frame.Anomalies==null||frame.Anomalies.Count>MaximumVisibleAnomalies||frame.DetectorSignals==null||frame.DetectorSignals.Count>512||frame.PhysicalArtifacts==null||frame.PhysicalArtifacts.Count>MaximumVisibleArtifacts||!Finite(frame.WarningDistance)||frame.WarningDistance< -1||frame.WarningDistance>15)return;
            if(frame.Anomalies.Any(v=>v==null||string.IsNullOrEmpty(v.Id)||v.Id.Length>120||!Enum.IsDefined(typeof(S4AnomalyFamily),v.Family)||!Enum.IsDefined(typeof(S4AnomalyPhase),v.Phase)||!Point(v.Position)||v.PhaseEndsMilliseconds<0)||frame.Anomalies.Select(v=>v.Id).Distinct().Count()!=frame.Anomalies.Count)return;
            if(frame.PhysicalArtifacts.Any(a=>a==null||a.ItemUid==Guid.Empty||!Point(a.Position))||frame.PhysicalArtifacts.Select(a=>a.ItemUid).Distinct().Count()!=frame.PhysicalArtifacts.Count)return;
            if(Game==null||Game.LocalPlayer==null||!Game.LocalPlayer.IsOwner||!Game.LocalPlayer.IsSpawned)return;
            var bootstrap=Game.GetComponent<S4WorldBootstrap>();if(bootstrap==null||!bootstrap.Initialized||bootstrap.Stopping||bootstrap.WorldId!=world||Game.Network==null||!Game.Network.IsConnectedClient||string.IsNullOrEmpty(Game.S3ClientAdmissionScope)||Game.LocalPlayer.PopulationOwner.Value.Admission.ToString()!=Game.S3ClientAdmissionScope||string.IsNullOrEmpty(Game.LocalPlayer.PopulationOwner.Value.Body.ToString()))return;
            sequence=frame.TickSequence;received=Time.realtimeSinceStartupAsDouble;ownerScope=Game.S3ClientAdmissionScope;ownerBody=Game.LocalPlayer.PopulationOwner.Value.Body.ToString();
            var seen=new HashSet<string>();foreach(var visual in frame.Anomalies)
            {
                seen.Add(visual.Id);var rig=Resolve(visual.Id,visual.Family);rig.Root.position=Vector(visual.Position);
                bool changed=!rig.Initialized||rig.LastPhase!=visual.Phase;
                Set(rig.Rest,visual.Phase==S4AnomalyPhase.Rest);Set(rig.Preparation,visual.Phase==S4AnomalyPhase.Preparing);Set(rig.Triggered,visual.Phase==S4AnomalyPhase.Triggered);Set(rig.Recovery,visual.Phase==S4AnomalyPhase.Recovering);
                // A known server deadline can modulate anticipation; it never advances the phase locally.
                float remaining=Mathf.Clamp((visual.PhaseEndsMilliseconds-frame.RunningMilliseconds)/1000f,0,30);if(rig.Preparation!=null){var emission=rig.Preparation.emission;emission.rateOverTime=rig.PreparationParticlesPerSecond*(1+2/(1+remaining));}
                Loop(rig.IdleSound,visual.Phase==S4AnomalyPhase.Rest);if(visual.Phase==S4AnomalyPhase.Triggered&&changed)rig.TriggerSound.Play();rig.LastPhase=visual.Phase;rig.Initialized=true;
            }
            foreach(string id in dynamicFamilies.Keys.Where(id=>!seen.Contains(id)).ToArray())RemoveDynamic(id);
            foreach(var pair in rigs)if(!seen.Contains(pair.Key))Stop(pair.Value);
            // DetectorSignals carry distance only. Never derive a position/renderer from them.
            var artifactSeen=new HashSet<Guid>();foreach(var visible in frame.PhysicalArtifacts)
            {
                artifactSeen.Add(visible.ItemUid);if(!artifacts.TryGetValue(visible.ItemUid,out var instance)){instance=Instantiate(RevealedArtifactPrefab,RuntimeVisualRoot);instance.name="AuthorizedArtifact";artifacts.Add(visible.ItemUid,instance);}instance.transform.position=Vector(visible.Position);instance.SetActive(true);
            }
            foreach(var id in artifacts.Keys.Where(id=>!artifactSeen.Contains(id)).ToArray()){artifacts[id].SetActive(false);Destroy(artifacts[id]);artifacts.Remove(id);}
            Loop(PermanentWarning,frame.WarningDistance>=0);if(PermanentWarning!=null&&frame.WarningDistance>=0)PermanentWarning.pitch=Mathf.Lerp(2,.7f,frame.WarningDistance/15);
            float nearest=30;foreach(var signal in frame.DetectorSignals){if(signal==null||!Finite(signal.DistanceMeters)||signal.DistanceMeters<0||signal.DistanceMeters>30)continue;nearest=Mathf.Min(nearest,signal.DistanceMeters);}
            if(frame.DetectorWorking&&frame.DetectorSignals.Count>0&&Time.unscaledTime>=nextBeep){nextBeep=Time.unscaledTime+Mathf.Lerp(.1f,1.2f,nearest/30);if(DetectorBeep!=null)DetectorBeep.Play();}
            if(frame.EventId!=Guid.Empty&&frame.EventId!=eventId){eventId=frame.EventId;if(frame.EventKind==S4ZoneEventKind.Emission){if(EmissionWarning!=null)EmissionWarning.Play();}else if(PsiWarning!=null)PsiWarning.Play();}
        }
        void Update()
        {
            var owner=Game!=null?Game.LocalPlayer:null;var bootstrap=Game!=null?Game.GetComponent<S4WorldBootstrap>():null;double age=Time.realtimeSinceStartupAsDouble-received;
            if(owner==null||!owner.IsOwner||!owner.IsSpawned||bootstrap==null||!bootstrap.Initialized||bootstrap.Stopping||bootstrap.WorldId!=world||Game.Network==null||!Game.Network.IsConnectedClient||ownerScope!=Game.S3ClientAdmissionScope||owner.PopulationOwner.Value.Admission.ToString()!=ownerScope||owner.PopulationOwner.Value.Body.ToString()!=ownerBody||age<0||age>5)StopAll(true);
        }
        S4AnomalyRig Resolve(string id,S4AnomalyFamily family)
        {
            if(rigs.TryGetValue(id,out var old)){if(!dynamicFamilies.TryGetValue(id,out var previous)||previous==family)return old;RemoveDynamic(id);}
            if(dynamicFamilies.Count>=MaximumVisibleAnomalies)throw new InvalidOperationException("S4_ANOMALY_VISIBLE_BUDGET");var template=Families.Single(f=>f.Family==family).Template;var clone=Instantiate(template.Root.gameObject,RuntimeVisualRoot);clone.name="Visible_"+family;clone.SetActive(true);
            var rig=new S4AnomalyRig{Id=id,Root=clone.transform,Rest=Remap(template.Root,clone.transform,template.Rest),Preparation=Remap(template.Root,clone.transform,template.Preparation),Triggered=Remap(template.Root,clone.transform,template.Triggered),Recovery=Remap(template.Root,clone.transform,template.Recovery),IdleSound=Remap(template.Root,clone.transform,template.IdleSound),TriggerSound=Remap(template.Root,clone.transform,template.TriggerSound),PreparationParticlesPerSecond=template.PreparationParticlesPerSecond};rigs.Add(id,rig);dynamicFamilies.Add(id,family);return rig;
        }
        static T Remap<T>(Transform source,Transform target,T component)where T:Component
        {var names=new List<string>();for(var t=component.transform;t!=source;t=t.parent){if(t==null)throw new InvalidOperationException("S4_ANOMALY_TEMPLATE_PATH");names.Add(t.name);}names.Reverse();var node=names.Count==0?target:target.Find(string.Join("/",names));return node.GetComponent<T>();}
        void RemoveDynamic(string id){if(!rigs.TryGetValue(id,out var rig))return;Stop(rig);rig.Root.gameObject.SetActive(false);Destroy(rig.Root.gameObject);rigs.Remove(id);dynamicFamilies.Remove(id);}
        void OnDisable(){StopAll(true);world=Guid.Empty;admission=Guid.Empty;sequence=-1;ownerScope=ownerBody="";}
        void StopAll(bool release)
        {
            foreach(var rig in rigs.Values)if(rig!=null)Stop(rig);if(release){foreach(string id in dynamicFamilies.Keys.ToArray())RemoveDynamic(id);foreach(var a in artifacts.Values)if(a!=null){a.SetActive(false);Destroy(a);}artifacts.Clear();}
            foreach(var audio in new[]{PermanentWarning,DetectorBeep,EmissionWarning,PsiWarning})if(audio!=null)audio.Stop();
        }
        static void Stop(S4AnomalyRig rig){Set(rig.Rest,false);Set(rig.Preparation,false);Set(rig.Triggered,false);Set(rig.Recovery,false);Loop(rig.IdleSound,false);if(rig.TriggerSound!=null)rig.TriggerSound.Stop();rig.Initialized=false;}
        static void Set(ParticleSystem p,bool on){if(p==null)return;p.gameObject.SetActive(on);if(on&&!p.isPlaying)p.Play(true);else if(!on)p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);}
        static void Loop(AudioSource a,bool on){if(a==null)return;if(on){a.loop=true;if(!a.isPlaying)a.Play();}else if(a.isPlaying)a.Stop();}
        static bool Finite(float f)=>!float.IsNaN(f)&&!float.IsInfinity(f);
        static bool Point(S4ZonePoint p)=>p!=null&&Finite(p.X)&&Finite(p.Y)&&Finite(p.Z);
        static Vector3 Vector(S4ZonePoint p)=>new Vector3(p.X,p.Y,p.Z);
    }
}
