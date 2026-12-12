using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DevGame.S1
{
    public enum S4AnomalyFamily { Fire, Gravity, Acid, Electric }
    public enum S4AnomalyPhase { Rest, Preparing, Triggered, Recovering }
    public enum S4ZoneEventKind { Emission, PsiStorm }
    public enum S4ZoneEventPhase { Warning, Harmful }
    public enum S4ArtifactEffect { StaminaRecovery, CarryWeight, TemperatureResistance, BleedingReduction }
    [Serializable] public sealed class S4ZonePoint
    {
        public float X,Y,Z;
        public S4ZonePoint Copy()=>(S4ZonePoint)MemberwiseClone();
        public double Distance(S4ZonePoint p) { double x=X-p.X,y=Y-p.Y,z=Z-p.Z;return Math.Sqrt(x*x+y*y+z*z); }
        public void Validate(){ExpeditionState.Point(X,Y,Z);}
    }
    [Serializable] public sealed class S4Anomaly
    {
        public string Id;
        public S4AnomalyFamily Family;
        public S4ZonePoint Center=new S4ZonePoint();
        // Настоящие сферы server physics: trigger отдельно от радиуса воздействия.
        public float TriggerRadius=2,DamageRadius=3;
        public S4AnomalyPhase Phase;
        public long PhaseEndsMilliseconds;
        public S4Anomaly Copy(){var n=(S4Anomaly)MemberwiseClone();n.Center=Center.Copy();return n;}
    }
    [Serializable] public sealed class S4FieldItem
    {
        // Единственный экземпляр вещи до подбора. После переноса в inventory этот source удаляется.
        public S3StorageItem Item;
        public S4ZonePoint Position;
        public bool Revealed;
        public string LegacyResourceKey;
        public long LegacyResourceGeneration;
        public S4FieldItem Copy()=>new S4FieldItem{Item=S4ZoneItems.Copy(Item),Position=Position.Copy(),Revealed=Revealed,LegacyResourceKey=LegacyResourceKey,LegacyResourceGeneration=LegacyResourceGeneration};
    }
    [Serializable] public sealed class S4ArtifactField
    {
        public string Id;
        public S4AnomalyFamily Family;
        public List<S4ZonePoint> SpawnPoints=new List<S4ZonePoint>();
        public List<S4FieldItem> Items=new List<S4FieldItem>();
        public long LastReformSequence;
        public S4ArtifactField Copy(){var n=(S4ArtifactField)MemberwiseClone();n.SpawnPoints=SpawnPoints.Select(p=>p.Copy()).ToList();n.Items=Items.Select(i=>i.Copy()).ToList();return n;}
    }
    [Serializable] public sealed class S4ArtifactMetadata
    {
        // Здесь нет владельца, копии charge, quantity или собственного inventory ledger.
        public Guid ItemUid,BornEvent;
        public S4ArtifactEffect Effect;
        public float BenefitFraction,RadiationPerSecond;
        public S4ArtifactMetadata Copy()=>(S4ArtifactMetadata)MemberwiseClone();
    }
    [Serializable] public sealed class S4ZoneBody
    {
        public Guid CharacterId,BodyId,OffhandUid,WarnedEvent;
        public bool DetectorActive,BoltOffhand;
        public long LastTickMilliseconds,EventAdmissionWarningEnds;
        public float RadiationMedicineSeconds,PsiMedicineSeconds;
        // Явные defaults мигрируют старые тела без сброса оставшегося лечения.
        public float RadiationMedicineRate=25f/60,PsiMedicineRate=25f/60;
        public Guid RechargeBatteryUid;
        public S4ZonePoint RechargePosition;
        public S4ZoneBody Copy(){var n=(S4ZoneBody)MemberwiseClone();n.RechargePosition=RechargePosition?.Copy();return n;}
    }
    [Serializable] public sealed class S4QueuedZoneEvent
    {
        public Guid EventId;
        public S4ZoneEventKind Kind;
        public long Sequence,NotBeforeUnixSeconds;
        public string Source;
        public S4QueuedZoneEvent Copy()=>(S4QueuedZoneEvent)MemberwiseClone();
    }
    [Serializable] public sealed class S4ActiveZoneEvent
    {
        public Guid EventId;
        public S4ZoneEventKind Kind;
        public S4ZoneEventPhase Phase;
        public long PhaseEndsMilliseconds,Sequence;
        public long HarmRemainingMilliseconds=180000;
        public S4ActiveZoneEvent Copy()=>(S4ActiveZoneEvent)MemberwiseClone();
    }
    [Serializable] public sealed class S4ZoneBolt
    {
        public Guid OperationId,BodyId;
        public string Space;
        public S4ZonePoint Position,Velocity;
        public float RemainingSeconds=3;
        public S4ZoneBolt Copy(){var n=(S4ZoneBolt)MemberwiseClone();n.Position=Position.Copy();n.Velocity=Velocity.Copy();return n;}
    }
    [Serializable] public sealed class S4ZoneState
    {
        public const int Format=1;
        public Guid ServerId,LastBootId;
        public long RunningMilliseconds,TickSequence,NextEventSequence=1,CompletedReformSequence;
        public long NextEmissionMilliseconds,NextPsiStormMilliseconds;
        // 0 — старый документ без sampled span; deadline не сбрасывается при миграции.
        public long EmissionIntervalMilliseconds,PsiStormIntervalMilliseconds;
        public uint RandomState;
        public bool LegacyFieldImported;
        public int LiveProfileFormat; // 0: исходный документ с прежними structural limits; 1: явная миграция.
        public S4ZoneSettings LiveSettings=new S4ZoneSettings();
        public S4ActiveZoneEvent Active;
        public List<S4QueuedZoneEvent> Queue=new List<S4QueuedZoneEvent>();
        public List<S4Anomaly> Anomalies=new List<S4Anomaly>();
        public List<S4ZoneBolt> Bolts=new List<S4ZoneBolt>();
        // Bounded phase spans, not per-hit/operation receipts. Covers a temporarily busy body for at most10s.
        public List<S4EventHarmWindow> RecentEvents=new List<S4EventHarmWindow>();
        public List<S4AnomalyHarmWindow> RecentAnomalies=new List<S4AnomalyHarmWindow>();
        public List<S4ArtifactField> Fields=new List<S4ArtifactField>();
        public Dictionary<Guid,S4ArtifactMetadata> Artifacts=new Dictionary<Guid,S4ArtifactMetadata>();
        public Dictionary<Guid,S4ZoneBody> Bodies=new Dictionary<Guid,S4ZoneBody>();
        public S4ZoneState Copy(){var n=(S4ZoneState)MemberwiseClone();n.LiveSettings=LiveSettings.Copy();n.Active=Active?.Copy();n.RecentEvents=RecentEvents.Select(w=>new S4EventHarmWindow{EventId=w.EventId,Kind=w.Kind,StartMilliseconds=w.StartMilliseconds,EndMilliseconds=w.EndMilliseconds}).ToList();n.RecentAnomalies=RecentAnomalies.Select(w=>new S4AnomalyHarmWindow{AnomalyId=w.AnomalyId,StartMilliseconds=w.StartMilliseconds,EndMilliseconds=w.EndMilliseconds}).ToList();n.Bolts=Bolts.Select(b=>b.Copy()).ToList();n.Queue=Queue.Select(e=>e.Copy()).ToList();n.Anomalies=Anomalies.Select(a=>a.Copy()).ToList();n.Fields=Fields.Select(f=>f.Copy()).ToList();n.Artifacts=Artifacts.ToDictionary(p=>p.Key,p=>p.Value.Copy());n.Bodies=Bodies.ToDictionary(p=>p.Key,p=>p.Value.Copy());return n;}
        public void Validate()
        {
            if(LiveProfileFormat<0||LiveProfileFormat>1)throw new InvalidDataException("S4_ZONE_PROFILE_FORMAT");
            if(LiveProfileFormat==0&&(Bodies==null||Bodies.Values.Any(b=>b==null||b.RadiationMedicineSeconds>60||b.PsiMedicineSeconds>60||b.RadiationMedicineRate!=25f/60||b.PsiMedicineRate!=25f/60)||Active!=null&&Active.HarmRemainingMilliseconds>180000))throw new InvalidDataException("S4_ZONE_LEGACY_PROFILE_LIMIT");
            if(LiveSettings==null)throw new InvalidDataException("S4_ZONE_LIVE_SETTINGS");LiveSettings.Validate();
            if(ServerId==Guid.Empty||RandomState==0||RunningMilliseconds<0||TickSequence<0||NextEventSequence<1||CompletedReformSequence<0||NextEmissionMilliseconds<0||NextPsiStormMilliseconds<0||EmissionIntervalMilliseconds<0||EmissionIntervalMilliseconds>604800000||PsiStormIntervalMilliseconds<0||PsiStormIntervalMilliseconds>604800000||Queue==null||Queue.Count>128||Anomalies==null||Anomalies.Count>8192||Fields==null||Fields.Count>4096||Artifacts==null||Bodies==null||Bolts==null||Bolts.Count>128||RecentEvents==null||RecentEvents.Count>8||RecentAnomalies==null||RecentAnomalies.Count>32768)throw new InvalidDataException("S4_ZONE_STATE");
            if(Anomalies.Any(a=>a==null)||Fields.Any(f=>f==null)||Queue.Any(q=>q==null)||Anomalies.Select(a=>a.Id).Distinct().Count()!=Anomalies.Count||Fields.Select(f=>f.Id).Distinct().Count()!=Fields.Count||Queue.Select(e=>e.EventId).Distinct().Count()!=Queue.Count)throw new InvalidDataException("S4_ZONE_DUPLICATE");
            var anomalyIds=new HashSet<string>(Anomalies.Select(a=>a.Id));
            foreach(var w in RecentEvents)if(w==null||w.EventId==Guid.Empty||!Enum.IsDefined(typeof(S4ZoneEventKind),w.Kind)||w.EndMilliseconds>w.StartMilliseconds+10000||w.StartMilliseconds<Math.Max(0,RunningMilliseconds-10000)||w.EndMilliseconds>RunningMilliseconds||w.EndMilliseconds<=w.StartMilliseconds)throw new InvalidDataException("S4_EVENT_HISTORY");
            foreach(var w in RecentAnomalies)if(w==null||!anomalyIds.Contains(w.AnomalyId)||w.EndMilliseconds>w.StartMilliseconds+10000||w.StartMilliseconds<Math.Max(0,RunningMilliseconds-10000)||w.EndMilliseconds>RunningMilliseconds||w.EndMilliseconds<=w.StartMilliseconds)throw new InvalidDataException("S4_ANOMALY_HISTORY");
            foreach(var bolt in Bolts){if(bolt!=null&&string.IsNullOrWhiteSpace(bolt.Space))throw new InvalidDataException("S4_BOLT_SPACE_MIGRATION_REQUIRED");if(bolt==null||(bolt.Space!=S4InterestIndex.Surface&&!S4WorldBootstrap.TryRoom(bolt.Space,out _))||bolt.OperationId==Guid.Empty||bolt.BodyId==Guid.Empty||bolt.Position==null||bolt.Velocity==null)throw new InvalidDataException("S4_BOLT");bolt.Position.Validate();bolt.Velocity.Validate();Range(bolt.RemainingSeconds,0,3);}
            if(Bolts.Select(b=>b.OperationId).Distinct().Count()!=Bolts.Count)throw new InvalidDataException("S4_BOLT_DUPLICATE");
            foreach(var a in Anomalies){Id(a.Id);a.Center.Validate();Range(a.TriggerRadius,.1f,30);Range(a.DamageRadius,a.TriggerRadius,50);if(!Enum.IsDefined(typeof(S4AnomalyFamily),a.Family)||!Enum.IsDefined(typeof(S4AnomalyPhase),a.Phase)||a.PhaseEndsMilliseconds<0)throw new InvalidDataException("S4_ANOMALY");}
            var uids=new HashSet<Guid>();foreach(var f in Fields){Id(f.Id);if(!Enum.IsDefined(typeof(S4AnomalyFamily),f.Family)||f.SpawnPoints==null||f.SpawnPoints.Count<2||f.Items==null||f.Items.Count>2||f.LastReformSequence<0)throw new InvalidDataException("S4_FIELD");foreach(var p in f.SpawnPoints)p.Validate();foreach(var i in f.Items){if(i?.Item==null||!uids.Add(i.Item.Id)||i.Item.Id==Guid.Empty||i.Item.Template!=S1ItemTemplate.Artifact||i.Item.ParentId!=Guid.Empty||i.Item.Slot!=S1ItemSlot.Storage||i.Item.Quantity!=1||!Artifacts.ContainsKey(i.Item.Id))throw new InvalidDataException("S4_FIELD_ITEM");i.Position.Validate();Range(i.Item.ChargeSeconds,0,36000);}}
            foreach(var pair in Artifacts){var a=pair.Value;if(a==null||pair.Key!=a.ItemUid||a.ItemUid==Guid.Empty||a.BornEvent==Guid.Empty||!Enum.IsDefined(typeof(S4ArtifactEffect),a.Effect))throw new InvalidDataException("S4_ARTIFACT_METADATA");Range(a.BenefitFraction,0,.2f);Range(a.RadiationPerSecond,0,1);}
            foreach(var pair in Bodies){var b=pair.Value;if(b==null||pair.Key!=b.BodyId||b.CharacterId==Guid.Empty||b.BodyId==Guid.Empty||b.LastTickMilliseconds<0||b.LastTickMilliseconds>RunningMilliseconds||b.EventAdmissionWarningEnds<0)throw new InvalidDataException("S4_ZONE_BODY");Range(b.RadiationMedicineSeconds,0,360000);Range(b.PsiMedicineSeconds,0,360000);Range(b.RadiationMedicineRate,1f/3600,100);Range(b.PsiMedicineRate,1f/3600,100);if(b.RechargeBatteryUid!=Guid.Empty&&b.RechargePosition==null)throw new InvalidDataException("S4_RECHARGE");}
            foreach(var q in Queue){if(q.EventId==Guid.Empty||q.Sequence<1||q.Sequence>=NextEventSequence||q.NotBeforeUnixSeconds<0||!Enum.IsDefined(typeof(S4ZoneEventKind),q.Kind)||q.Source!="random"&&q.Source!="admin"&&q.Source!="calendar")throw new InvalidDataException("S4_EVENT_QUEUE");}
            if(Active!=null&&(Active.EventId==Guid.Empty||Active.Sequence<1||Active.Sequence>=NextEventSequence||Active.PhaseEndsMilliseconds<RunningMilliseconds||Active.PhaseEndsMilliseconds-RunningMilliseconds>3600000||Active.HarmRemainingMilliseconds<0||Active.HarmRemainingMilliseconds>3600000||!Enum.IsDefined(typeof(S4ZoneEventKind),Active.Kind)||!Enum.IsDefined(typeof(S4ZoneEventPhase),Active.Phase)))throw new InvalidDataException("S4_ACTIVE_EVENT");
        }
        internal static void Id(string id){if(string.IsNullOrWhiteSpace(id)||id.Length>96||id.Any(c=>!(c>='a'&&c<='z'||c>='0'&&c<='9'||c=='.'||c=='-'||c=='_')))throw new InvalidDataException("S4_ZONE_CONTENT_ID");}
        internal static void Range(float n,float lo,float hi){if(float.IsNaN(n)||float.IsInfinity(n)||n<lo||n>hi)throw new InvalidDataException("S4_ZONE_RANGE");}
    }
    public static class S4ZoneItems
    {
        // Explicit proposals; Root объединяет в S1Inventory.cs после freeze каталога ZonePopulation.
        public const S1ItemTemplate Belt=(S1ItemTemplate)80,RadiationMedicine=(S1ItemTemplate)81,PsiMedicine=(S1ItemTemplate)82,EmissionProtection=(S1ItemTemplate)83,PsiProtection=(S1ItemTemplate)84;
        public const S1ItemSlot BeltSlot=(S1ItemSlot)13,Active1=(S1ItemSlot)14,Active6=(S1ItemSlot)19;
        public static bool ActiveSlot(S1ItemSlot slot)=>(int)slot>=14&&(int)slot<=19;
        public static S3StorageItem Copy(S3StorageItem i)=>new S3StorageItem{Id=i.Id,ParentId=i.ParentId,Template=i.Template,Slot=i.Slot,Quantity=i.Quantity,WaterMl=i.WaterMl,Origin=i.Origin,ChargeSeconds=i.ChargeSeconds,H=i.H,M=i.M,Contaminated=i.Contaminated,BoltState=i.BoltState,ChamberState=i.ChamberState};
    }
}
