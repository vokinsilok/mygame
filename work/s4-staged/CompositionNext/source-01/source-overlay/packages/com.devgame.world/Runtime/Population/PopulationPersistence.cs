using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DevGame.World.Population
{
    public static class PopulationPersistence
    {
        public const int MaximumBytes=16*1024*1024;
        public static byte[] Encode(PopulationState state,IReadOnlyDictionary<string,PopulationProfile> profiles)
        {
            Validate(state,profiles);
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream,Encoding.UTF8,true)) {
                w.Write(PopulationState.Format);Id(w,state.World);Key(w,state.ProfileSignature);w.Write(state.Revision);w.Write(state.WorkingSeconds);w.Write(state.NextCoarseAt);
                w.Write(state.Dens.Count);
                foreach(var d in state.Dens) {
                    Id(w,d.Id);Key(w,d.Profile);Point(w,d.Position);w.Write(d.Capacity);w.Write(d.BirthSequence);w.Write(d.NextRefillAt);w.Write(d.NextMigrationAt);w.Write(d.MigrationIndex);
                    w.Write(d.Migration.Count);foreach(var p in d.Migration)Point(w,p);
                }
                w.Write(state.Agents.Count);
                foreach(var a in state.Agents) {
                    Id(w,a.Id);Id(w,a.Den);Id(w,a.Pack);Id(w,a.Target);Key(w,a.Profile);Point(w,a.Position);Point(w,a.LastSeen);Point(w,a.Direction);
                    w.Write(a.Health);w.Write(a.Fear);w.Write(a.Ammo);w.Write(a.BirthSequence);w.Write(a.AttackSequence);w.Write(a.NextDecisionAt);w.Write(a.LastSeenAt);w.Write(a.FearUntil);
                    w.Write(a.CamouflageUntil);w.Write(a.DecoysUntil);w.Write(a.DeadAt);w.Write((byte)a.Behaviour);w.Write(a.Attack!=null);
                    if(a.Attack!=null)WriteAttack(w,a.Attack);
                    w.Write(a.Carcass!=null);
                    if(a.Carcass!=null) {
                        var c=a.Carcass;Id(w,c.Id);w.Write(c.Remaining);w.Write(c.ExpireAt);w.Write(c.Carving!=null);
                        if(c.Carving!=null) { var j=c.Carving;Id(w,j.Operation);Id(w,j.Actor);Id(w,j.Body);Id(w,j.Session);Id(w,j.Tool);Point(w,j.StartedAt);w.Write(j.InjuryRevision);w.Write(j.Progress);w.Write(j.Ready); }
                    }
                }
                w.Write(state.PendingImpacts.Count);
                foreach(var i in state.PendingImpacts) { Id(w,i.Operation);Id(w,i.Attack);Id(w,i.Attacker);Id(w,i.VictimBody);Key(w,i.Profile);w.Write(i.Slot);w.Write(i.AttackSequence);Point(w,i.Origin);Point(w,i.Contact); }
                w.Write(state.BodyEffects.Count);foreach(var e in state.BodyEffects) { Id(w,e.Body);Id(w,e.SourceOperation);w.Write(e.ExpiresAt);w.Write(e.Intensity); }
                w.Flush();if(stream.Length>MaximumBytes)throw new InvalidDataException("POPULATION_SAVE_SIZE");return stream.ToArray();
            }
        }
        public static PopulationState Decode(byte[] bytes,IReadOnlyDictionary<string,PopulationProfile> profiles)
        {
            if(bytes==null||bytes.Length<36||bytes.Length>MaximumBytes)throw new InvalidDataException("POPULATION_SAVE_SIZE");
            try {
                using(var stream=new MemoryStream(bytes,false))using(var r=new BinaryReader(stream,Encoding.UTF8,true)) {
                    if(r.ReadInt32()!=PopulationState.Format)throw new InvalidDataException("POPULATION_SAVE_FORMAT");
                    var n=new PopulationState { World=Id(r),ProfileSignature=Key(r),Revision=r.ReadInt64(),WorkingSeconds=r.ReadDouble(),NextCoarseAt=r.ReadDouble() };
                    int dens=Count(r,256);
                    for(int k=0;k<dens;k++) {
                        var d=new PopulationDen { Id=Id(r),Profile=Key(r),Position=Point(r),Capacity=r.ReadInt32(),BirthSequence=r.ReadInt64(),NextRefillAt=r.ReadDouble(),NextMigrationAt=r.ReadDouble(),MigrationIndex=r.ReadInt32() };
                        int points=Count(r,64);for(int j=0;j<points;j++)d.Migration.Add(Point(r));n.Dens.Add(d);
                    }
                    int agents=Count(r,PopulationSimulation.MaxRecords);
                    for(int k=0;k<agents;k++) {
                        var a=new PopulationAgent { Id=Id(r),Den=Id(r),Pack=Id(r),Target=Id(r),Profile=Key(r),Position=Point(r),LastSeen=Point(r),Direction=Point(r),
                            Health=r.ReadSingle(),Fear=r.ReadSingle(),Ammo=r.ReadInt32(),BirthSequence=r.ReadInt64(),AttackSequence=r.ReadInt64(),NextDecisionAt=r.ReadDouble(),LastSeenAt=r.ReadDouble(),FearUntil=r.ReadDouble(),
                            CamouflageUntil=r.ReadDouble(),DecoysUntil=r.ReadDouble(),DeadAt=r.ReadDouble(),Behaviour=(PopulationBehaviour)r.ReadByte() };
                        if(Bool(r))a.Attack=ReadAttack(r);
                        if(Bool(r)) {
                            a.Carcass=new PopulationCarcass { Id=Id(r),Remaining=r.ReadInt32(),ExpireAt=r.ReadDouble() };
                            if(Bool(r))a.Carcass.Carving=new PopulationCarving { Operation=Id(r),Actor=Id(r),Body=Id(r),Session=Id(r),Tool=Id(r),StartedAt=Point(r),InjuryRevision=r.ReadUInt64(),Progress=r.ReadSingle(),Ready=Bool(r) };
                        }
                        // Не переиспользуем сетевые instance IDs старого процесса; roster/смерти сохранены.
                        a.Materialized=false;n.Agents.Add(a);
                    }
                    int hits=Count(r,PopulationSimulation.MaxPendingImpacts);
                    for(int k=0;k<hits;k++)n.PendingImpacts.Add(new PopulationImpact { Operation=Id(r),Attack=Id(r),Attacker=Id(r),VictimBody=Id(r),Profile=Key(r),Slot=r.ReadInt32(),AttackSequence=r.ReadInt64(),Origin=Point(r),Contact=Point(r) });
                    int effects=Count(r,4096);for(int k=0;k<effects;k++)n.BodyEffects.Add(new PopulationBodyEffect { Body=Id(r),SourceOperation=Id(r),ExpiresAt=r.ReadDouble(),Intensity=r.ReadSingle() });
                    if(stream.Position!=stream.Length)throw new InvalidDataException("POPULATION_SAVE_TRAILING");Validate(n,profiles);return n;
                }
            } catch(EndOfStreamException e) { throw new InvalidDataException("POPULATION_SAVE_TRUNCATED",e); }
            catch(DecoderFallbackException e) { throw new InvalidDataException("POPULATION_SAVE_UTF8",e); }
        }
        public static void Validate(PopulationState n,IReadOnlyDictionary<string,PopulationProfile> profiles)
        {
            Require(n!=null&&n.World!=Guid.Empty&&n.Revision>=0&&Time(n.WorkingSeconds)&&Time(n.NextCoarseAt),"HEADER");
            Require(n.ProfileSignature==Signature(profiles),"PROFILE_MIGRATION_REQUIRED");
            Require(n.Dens.Count<=256&&n.Agents.Count<=PopulationSimulation.MaxRecords&&n.PendingImpacts.Count<=PopulationSimulation.MaxPendingImpacts,"COUNT");
            Require(n.Dens.Select(d=>d.Id).Distinct().Count()==n.Dens.Count&&n.Agents.Select(a=>a.Id).Distinct().Count()==n.Agents.Count,"UID_DUPLICATE");
            var dens=n.Dens.ToDictionary(d=>d.Id);
            foreach(var d in n.Dens) {
                Require(d.Id!=Guid.Empty&&profiles.ContainsKey(d.Profile)&&d.Capacity>=1&&d.Capacity<=100&&d.BirthSequence>=0&&Time(d.NextRefillAt)&&Time(d.NextMigrationAt),"DEN");
                Require(d.Migration.Count<=64&&d.MigrationIndex>=0&&(d.Migration.Count==0?d.MigrationIndex==0:d.MigrationIndex<d.Migration.Count),"MIGRATION");CheckPoint(d.Position);foreach(var p in d.Migration)CheckPoint(p);
            }
            Require(n.Agents.Count(a=>a.Health>0)<=PopulationSimulation.MaxLiving,"LIVING_LIMIT");
            var agents=n.Agents.ToDictionary(a=>a.Id);
            foreach(var a in n.Agents) {
                Require(a.Id!=Guid.Empty&&dens.TryGetValue(a.Den,out var d)&&a.Profile==d.Profile&&a.Pack==a.Den&&profiles.ContainsKey(a.Profile),"AGENT_DEN");
                var den=dens[a.Den];var p=profiles[a.Profile];
                Require(a.BirthSequence>0&&a.BirthSequence<=den.BirthSequence&&a.Id==PopulationIds.Derive(a.Den,"birth:"+a.BirthSequence),"BIRTH_UID");
                Require(Number(a.Health)&&a.Health>=0&&a.Health<=p.Health&&Number(a.Fear)&&a.Fear>=0&&a.Fear<=1&&a.Ammo>=0&&a.Ammo<=p.InitialAmmo&&a.AttackSequence>=0,"AGENT_VITALS");
                Require(Enum.IsDefined(typeof(PopulationBehaviour),a.Behaviour)&&Time(a.NextDecisionAt)&&Time(a.LastSeenAt)&&Time(a.FearUntil)&&Time(a.CamouflageUntil)&&Time(a.DecoysUntil)&&Time(a.DeadAt),"AGENT_STATE");
                CheckPoint(a.Position);CheckPoint(a.LastSeen);CheckPoint(a.Direction);
                Require(a.Health==0?(a.Behaviour==PopulationBehaviour.Dead&&a.Carcass!=null&&a.Attack==null):(a.Carcass==null&&a.Behaviour!=PopulationBehaviour.Dead),"DEATH");
                if(a.Attack!=null) {
                    var x=a.Attack;Require(a.Behaviour==PopulationBehaviour.Attack&&x.Sequence==a.AttackSequence&&x.Sequence>0&&x.Id==PopulationIds.Derive(a.Id,"attack:"+x.Sequence)&&x.Target!=Guid.Empty&&x.Slot>=0&&x.Slot<p.Attacks.Count,"ATTACK_BINDING");
                    Require((byte)x.Stage>=(byte)PopulationAttackStage.Windup&&(byte)x.Stage<=(byte)PopulationAttackStage.Recovery&&Time(x.Due)&&Number(x.Travelled)&&x.Travelled>=0&&x.Travelled<=p.Attacks[x.Slot].Reach+.01f,"ATTACK_STAGE");
                    Require(x.HitBodies.Count<=PopulationSimulation.MaxLiving+4096&&x.HitBodies.All(id=>id!=Guid.Empty)&&x.HitBodies.Distinct().Count()==x.HitBodies.Count,"ATTACK_HITS");
                    Require(p.Attacks[x.Slot].Kind==PopulationAttackKind.Throw?x.Prop!=Guid.Empty:x.Prop==Guid.Empty,"ATTACK_PROP");CheckPoint(x.Origin);CheckPoint(x.Aim);CheckPoint(x.Heading);CheckPoint(x.PropOrigin);
                }
                if(a.Carcass!=null) {
                    var c=a.Carcass;Require(c.Id==PopulationIds.Derive(a.Id,"carcass")&&(c.Remaining==0||c.Remaining==1)&&Time(c.ExpireAt)&&c.ExpireAt>=a.DeadAt,"CARCASS");
                    if(c.Carving!=null) {
                        var j=c.Carving;Require(c.Remaining==1&&j.Operation!=Guid.Empty&&j.Actor!=Guid.Empty&&j.Body!=Guid.Empty&&j.Session!=Guid.Empty&&j.Tool!=Guid.Empty&&Number(j.Progress)&&j.Progress>=0&&j.Progress<=p.CarvingSeconds&&j.Ready==(j.Progress>=p.CarvingSeconds),"CARVING");CheckPoint(j.StartedAt);
                    }
                }
            }
            Require(n.PendingImpacts.Select(i=>i.Operation).Distinct().Count()==n.PendingImpacts.Count,"IMPACT_DUPLICATE");
            foreach(var i in n.PendingImpacts) {
                Require(agents.TryGetValue(i.Attacker,out var a)&&i.Profile==a.Profile&&i.AttackSequence>0&&i.AttackSequence<=a.AttackSequence&&i.Attack==PopulationIds.Derive(i.Attacker,"attack:"+i.AttackSequence),"IMPACT_ATTACK");
                Require(i.VictimBody!=Guid.Empty&&i.Operation==PopulationIds.Derive(i.Attack,"victim:"+i.VictimBody.ToString("D"))&&i.Slot>=0&&i.Slot<profiles[i.Profile].Attacks.Count,"IMPACT_BINDING");CheckPoint(i.Origin);CheckPoint(i.Contact);
            }
            Require(n.BodyEffects.Count<=4096&&n.BodyEffects.Select(e=>e.Body).Distinct().Count()==n.BodyEffects.Count,"EFFECT_COUNT");
            foreach(var e in n.BodyEffects)Require(e.Body!=Guid.Empty&&e.SourceOperation!=Guid.Empty&&Time(e.ExpiresAt)&&Number(e.Intensity)&&e.Intensity>0&&e.Intensity<=1,"EFFECT");
        }
        static void WriteAttack(BinaryWriter w,PopulationAttack a)
        {
            Id(w,a.Id);Id(w,a.Target);Id(w,a.Prop);w.Write(a.Sequence);w.Write(a.Slot);w.Write((byte)a.Stage);w.Write(a.Due);Point(w,a.Origin);Point(w,a.Aim);Point(w,a.Heading);Point(w,a.PropOrigin);w.Write(a.Travelled);w.Write(a.Released);w.Write(a.HitBodies.Count);foreach(var id in a.HitBodies)Id(w,id);
        }
        static PopulationAttack ReadAttack(BinaryReader r)
        {
            var a=new PopulationAttack { Id=Id(r),Target=Id(r),Prop=Id(r),Sequence=r.ReadInt64(),Slot=r.ReadInt32(),Stage=(PopulationAttackStage)r.ReadByte(),Due=r.ReadDouble(),Origin=Point(r),Aim=Point(r),Heading=Point(r),PropOrigin=Point(r),Travelled=r.ReadSingle(),Released=Bool(r) };
            int count=Count(r,PopulationSimulation.MaxLiving+4096);for(int i=0;i<count;i++)a.HitBodies.Add(Id(r));return a;
        }
        static void Id(BinaryWriter w,Guid id) => w.Write(id.ToByteArray());
        static Guid Id(BinaryReader r) { var b=r.ReadBytes(16);if(b.Length!=16)throw new EndOfStreamException();return new Guid(b); }
        static void Point(BinaryWriter w,PopulationPoint p) { w.Write(p.X);w.Write(p.Y);w.Write(p.Z); }
        static PopulationPoint Point(BinaryReader r) => new PopulationPoint(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static int Count(BinaryReader r,int maximum) { int n=r.ReadInt32();Require(n>=0&&n<=maximum,"COLLECTION");return n; }
        static void Key(BinaryWriter w,string key) { var b=new UTF8Encoding(false,true).GetBytes(key);Require(b.Length>0&&b.Length<=64,"KEY");w.Write((byte)b.Length);w.Write(b); }
        static string Key(BinaryReader r) { int length=r.ReadByte();Require(length>0&&length<=64,"KEY");var b=r.ReadBytes(length);if(b.Length!=length)throw new EndOfStreamException();return new UTF8Encoding(false,true).GetString(b); }
        static bool Bool(BinaryReader r) { byte n=r.ReadByte();Require(n<2,"BOOL");return n==1; }
        static void CheckPoint(PopulationPoint p) => Require(Number(p.X)&&Number(p.Y)&&Number(p.Z)&&Math.Abs(p.X)<=100000&&Math.Abs(p.Y)<=10000&&Math.Abs(p.Z)<=100000,"POINT");
        static bool Number(double n) => !double.IsNaN(n)&&!double.IsInfinity(n);
        static bool Time(double n) => Number(n)&&n>=0&&n<=1e12;
        static void Require(bool ok,string reason) { if(!ok)throw new InvalidDataException("POPULATION_"+reason); }

        // Pending hit/carving нельзя молча reinterpret после изменения damage/выходов/поведения.
        public static string Signature(IReadOnlyDictionary<string,PopulationProfile> profiles)
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream,Encoding.UTF8,true)) {
                w.Write("POPULATION_PROFILE_V1");w.Write(profiles.Count);
                foreach(var entry in profiles.OrderBy(x=>x.Key,StringComparer.Ordinal)) {
                    var p=entry.Value;w.Write(entry.Key);w.Write(p.Key);w.Write((int)p.Traits);w.Write(p.Faction);w.Write(p.Health);w.Write(p.Speed);w.Write(p.Radius);w.Write(p.Height);w.Write(p.SenseRange);w.Write(p.HearingRange);w.Write(p.Leash);w.Write(p.FearThreshold);w.Write(p.InitialAmmo);w.Write(p.Meat);w.Write(p.PartKey);w.Write(p.CarvingSeconds);w.Write(p.Attacks.Count);
                    foreach(var a in p.Attacks) { w.Write((byte)a.Kind);w.Write(a.Reach);w.Write(a.MinimumRange);w.Write(a.Damage);w.Write(a.Windup);w.Write(a.CommitSeconds);w.Write(a.Recovery);w.Write(a.Speed);w.Write(a.Radius);w.Write(a.Penetration);w.Write(a.Psi);w.Write(a.DisorientationSeconds); }
                }
                w.Flush();using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
            }
        }
    }
}
