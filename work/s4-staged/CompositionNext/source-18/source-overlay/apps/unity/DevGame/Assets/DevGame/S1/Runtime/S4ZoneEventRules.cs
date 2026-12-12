using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.S1
{
    public sealed class S4EventAdvance
    {
        public S4ZoneState State;
        // Только результаты текущего proposal, не растущий список receipts в snapshot.
        public List<Guid> CompletedEmissions=new List<Guid>();
        public List<S4EventHarmWindow> HarmWindows=new List<S4EventHarmWindow>();
    }
    [Serializable] public sealed class S4EventHarmWindow
    {
        public Guid EventId;
        public S4ZoneEventKind Kind;
        public long StartMilliseconds,EndMilliseconds;
    }
    public static class S4ZoneEventRules
    {
        public static S4ZoneState Create(Guid world,uint seed,long runningMilliseconds)
        {
            if(world==Guid.Empty||seed==0||runningMilliseconds<0)throw new ArgumentException("S4_ZONE_CREATE");
            var s=new S4ZoneState{LiveProfileFormat=1,ServerId=world,RandomState=seed,RunningMilliseconds=runningMilliseconds};
            s.EmissionIntervalMilliseconds=IntervalMilliseconds(s,s.LiveSettings.MinimumEmissionMilliseconds,s.LiveSettings.MaximumEmissionMilliseconds);s.PsiStormIntervalMilliseconds=IntervalMilliseconds(s,s.LiveSettings.MinimumPsiStormMilliseconds,s.LiveSettings.MaximumPsiStormMilliseconds);
            s.NextEmissionMilliseconds=checked(runningMilliseconds+s.EmissionIntervalMilliseconds);s.NextPsiStormMilliseconds=checked(runningMilliseconds+s.PsiStormIntervalMilliseconds);return s;
        }
        // Root сохраняет BootId и этот proposal ДО допуска тел к симуляции; повтор того же boot идемпотентен.
        public static S4ZoneState Restore(S4ZoneState current,Guid bootId)
        {
            current.Validate();if(bootId==Guid.Empty)throw new ArgumentException("S4_BOOT_ID");var s=current.Copy();if(s.LastBootId==bootId)return s;s.LastBootId=bootId;
            if(s.Active!=null){if(s.Active.Phase==S4ZoneEventPhase.Harmful)s.Active.HarmRemainingMilliseconds=Math.Max(0,s.Active.PhaseEndsMilliseconds-s.RunningMilliseconds);s.Active.Phase=S4ZoneEventPhase.Warning;s.Active.PhaseEndsMilliseconds=checked(s.RunningMilliseconds+s.LiveSettings.WarningMilliseconds);}
            // Не восстанавливаем прошлую bolt/detector activity и не ловим offline elapsed.
            s.RecentEvents.Clear();s.RecentAnomalies.Clear();
            foreach(var b in s.Bodies.Values){b.LastTickMilliseconds=s.RunningMilliseconds;b.DetectorActive=false;b.RechargeBatteryUid=Guid.Empty;b.OffhandUid=Guid.Empty;b.BoltOffhand=false;}
            s.Validate();return s;
        }
        // ID команды дедуплицируется Root receipt до вызова; calendar occurrence получает stable operation ID.
        public static S4ZoneState Queue(S4ZoneState current,Guid eventId,S4ZoneEventKind kind,string source,long notBeforeUnixSeconds,bool authorized)
        {
            current.Validate();if(!authorized||eventId==Guid.Empty||!Enum.IsDefined(typeof(S4ZoneEventKind),kind)||source!="admin"&&source!="calendar")throw new InvalidOperationException("S4_EVENT_PERMISSION");
            if(notBeforeUnixSeconds<0)throw new ArgumentOutOfRangeException(nameof(notBeforeUnixSeconds));var s=current.Copy();Enqueue(s,eventId,kind,source,notBeforeUnixSeconds);s.Validate();return s;
        }
        public static S4EventAdvance Advance(S4ZoneState current,long runningMilliseconds,long unixSeconds,long tickSequence)
        {
            current.Validate();if(runningMilliseconds<current.RunningMilliseconds||runningMilliseconds-current.RunningMilliseconds>10000||unixSeconds<=0||tickSequence!=checked(current.TickSequence+1))throw new ArgumentException("S4_ZONE_TICK_FENCE");
            var s=current.Copy();var result=new S4EventAdvance{State=s};long cursor=s.RunningMilliseconds;
            while(cursor<runningMilliseconds)
            {
                if(cursor>=s.NextEmissionMilliseconds){Enqueue(s,EventId(s,"random-emission",s.NextEmissionMilliseconds),S4ZoneEventKind.Emission,"random",0);s.EmissionIntervalMilliseconds=IntervalMilliseconds(s,s.LiveSettings.MinimumEmissionMilliseconds,s.LiveSettings.MaximumEmissionMilliseconds);s.NextEmissionMilliseconds=checked(cursor+s.EmissionIntervalMilliseconds);}
                if(cursor>=s.NextPsiStormMilliseconds){Enqueue(s,EventId(s,"random-psi",s.NextPsiStormMilliseconds),S4ZoneEventKind.PsiStorm,"random",0);s.PsiStormIntervalMilliseconds=IntervalMilliseconds(s,s.LiveSettings.MinimumPsiStormMilliseconds,s.LiveSettings.MaximumPsiStormMilliseconds);s.NextPsiStormMilliseconds=checked(cursor+s.PsiStormIntervalMilliseconds);}
                if(s.Active==null)
                {
                    var q=s.Queue.Where(e=>e.NotBeforeUnixSeconds==0||e.NotBeforeUnixSeconds<=unixSeconds).OrderBy(e=>e.Sequence).FirstOrDefault();
                    if(q!=null){s.Queue.Remove(q);s.Active=new S4ActiveZoneEvent{EventId=q.EventId,Kind=q.Kind,Sequence=q.Sequence,Phase=S4ZoneEventPhase.Warning,PhaseEndsMilliseconds=checked(cursor+s.LiveSettings.WarningMilliseconds),HarmRemainingMilliseconds=s.LiveSettings.HarmMilliseconds};}
                }
                long boundary=runningMilliseconds;
                if(s.NextEmissionMilliseconds>cursor)boundary=Math.Min(boundary,s.NextEmissionMilliseconds);
                if(s.NextPsiStormMilliseconds>cursor)boundary=Math.Min(boundary,s.NextPsiStormMilliseconds);
                if(s.Active!=null)boundary=Math.Min(boundary,s.Active.PhaseEndsMilliseconds);
                if(s.Active?.Phase==S4ZoneEventPhase.Harmful&&boundary>cursor)result.HarmWindows.Add(new S4EventHarmWindow{EventId=s.Active.EventId,Kind=s.Active.Kind,StartMilliseconds=cursor,EndMilliseconds=boundary});
                cursor=boundary;
                if(s.Active!=null&&cursor>=s.Active.PhaseEndsMilliseconds)
                {
                    if(s.Active.Phase==S4ZoneEventPhase.Warning){s.Active.Phase=S4ZoneEventPhase.Harmful;s.Active.PhaseEndsMilliseconds=checked(cursor+s.Active.HarmRemainingMilliseconds);}
                    else {if(s.Active.Kind==S4ZoneEventKind.Emission){ReformFields(s,s.Active.EventId,checked(s.CompletedReformSequence+1));result.CompletedEmissions.Add(s.Active.EventId);}s.Active=null;}
                }
            }
            s.RunningMilliseconds=runningMilliseconds;s.TickSequence=tickSequence;
            long cutoff=Math.Max(0,runningMilliseconds-10000);s.RecentEvents.RemoveAll(w=>w.EndMilliseconds<=cutoff);s.RecentAnomalies.RemoveAll(w=>w.EndMilliseconds<=cutoff);foreach(var w in s.RecentEvents)w.StartMilliseconds=Math.Max(cutoff,w.StartMilliseconds);foreach(var w in s.RecentAnomalies)w.StartMilliseconds=Math.Max(cutoff,w.StartMilliseconds);s.Validate();return result;
        }
        // Только подготовленная серверная команда; arbitrary timer/manual "pickup" не может наполнить поле.
        public static S4ZoneState Reform(S4ZoneState current,Guid preparedEvent,bool authorized)
        {
            current.Validate();if(!authorized||preparedEvent==Guid.Empty)throw new InvalidOperationException("S4_REFORM_PERMISSION");var s=current.Copy();long sequence=checked(s.CompletedReformSequence+1);ReformFields(s,preparedEvent,sequence);s.Validate();return s;
        }
        static void ReformFields(S4ZoneState s,Guid eventId,long sequence)
        {
            // Root operation receipt не допускает повтор подготовленного ID после removal из queue.
            if(sequence<=s.CompletedReformSequence)return;
            foreach(var field in s.Fields)
            {
                if(field.LastReformSequence>=sequence)continue;
                // Существующая невыданная вещь не уничтожается; 0..2 новых, но общий cap поля2.
                uint bits=Seed(eventId,field.Id);int count=(int)(bits%3);int free=2-field.Items.Count;count=Math.Min(count,free);
                for(int i=0;i<count;i++)
                {
                    Guid uid=S1InventoryCatalog.DeterministicId(eventId,"s4-field:"+field.Id+":"+i);if(s.Artifacts.ContainsKey(uid))throw new InvalidOperationException("S4_ARTIFACT_UID_COLLISION");
                    // Authored rarity: обычный70%, необычный25%, редкий5%; силу не выдаём за canon.
                    uint roll=Seed(uid,"rarity");
                    var meta=S4ZoneArtifactRules.Profile(uid,eventId);
                    s.Artifacts.Add(uid,meta);field.Items.Add(new S4FieldItem{Item=new S3StorageItem{Id=uid,Template=S1ItemTemplate.Artifact,Slot=S1ItemSlot.Storage,Quantity=1,ChargeSeconds=36000,H=100,M=100,Origin="zone"},Position=field.SpawnPoints[(int)(roll%(uint)field.SpawnPoints.Count)].Copy()});
                }
                field.LastReformSequence=sequence;
            }
            s.CompletedReformSequence=sequence;
        }
        static void Enqueue(S4ZoneState s,Guid id,S4ZoneEventKind kind,string source,long unix)
        {
            if(s.Active?.EventId==id||s.Queue.Any(q=>q.EventId==id))return;if(s.Queue.Count>=128)throw new InvalidOperationException("S4_EVENT_QUEUE_FULL");
            s.Queue.Add(new S4QueuedZoneEvent{EventId=id,Kind=kind,Source=source,NotBeforeUnixSeconds=unix,Sequence=s.NextEventSequence++});
        }
        static Guid EventId(S4ZoneState s,string role,long stamp)=>S1InventoryCatalog.DeterministicId(s.ServerId,"s4-"+role+":"+stamp);
        static long IntervalMilliseconds(S4ZoneState s,long minimum,long maximum)
        {uint x=s.RandomState;x^=x<<13;x^=x>>17;x^=x<<5;s.RandomState=x;return checked(minimum+(long)(x%(ulong)(maximum-minimum+1)));}
        internal static uint Seed(Guid id,string role){var bytes=S1InventoryCatalog.DeterministicId(id,role).ToByteArray();return (uint)(bytes[0]|bytes[1]<<8|bytes[2]<<16|bytes[3]<<24);}
    }
}
