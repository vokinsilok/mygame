using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.World.Population
{
    // Pure proposals: движение считается в памяти, checkpoint не чаще BAL-004.
    // Критичные birth/death/impact/carving commits сохраняются до выдачи результата игроку.
    // WorkingSeconds идёт только при работе мира; wall-clock/reconnect не выполняют catch-up.
    public sealed class PopulationSimulation
    {
        public const int MaxMaterialized=200, MaxLiving=2000, MaxHotspot=50, MaxRecords=8192, MaxPendingImpacts=2048;
        public const float MaterializeDistance=150, DematerializeDistance=190, HotspotRadius=60;
        public const double RefillInterval=900, CoarseInterval=5, CarcassLifetime=7200;
        readonly IReadOnlyDictionary<string,PopulationProfile> profiles;
        readonly string profileSignature;
        List<PopulationAgent> projected=new List<PopulationAgent>(); // Один экземпляр simulation на single-writer мир.
        Dictionary<Guid,int> projectedDensity=new Dictionary<Guid,int>();
        public PopulationSimulation(IReadOnlyDictionary<string,PopulationProfile> profiles) { this.profiles=profiles??throw new ArgumentNullException(nameof(profiles));profileSignature=PopulationPersistence.Signature(profiles); }

        public PopulationState Create(Guid world,IEnumerable<PopulationDen> authoredDens)
        {
            if(world==Guid.Empty)throw new ArgumentException("POPULATION_WORLD");
            var state=new PopulationState { World=world,ProfileSignature=profileSignature,Dens=authoredDens.Select(x=>x.Copy()).ToList() };
            if(state.Dens.Count>256||state.Dens.Any(d=>d.Id==Guid.Empty||!profiles.ContainsKey(d.Profile)||d.Capacity<1||d.Capacity>100)||state.Dens.Select(d=>d.Id).Distinct().Count()!=state.Dens.Count)
                throw new ArgumentException("POPULATION_DENS");
            foreach(var den in state.Dens)den.Id=PopulationIds.Derive(world,"den:"+den.Id.ToString("D"));
            Refill(state);return state;
        }

        public PopulationState ProposeStep(PopulationState current,float seconds,IPopulationWorld world)
        {
            if(world==null||!Finite(seconds)||seconds<=0||seconds>.25f)throw new ArgumentOutOfRangeException(nameof(seconds));
            if(current.ProfileSignature!=profileSignature)throw new InvalidOperationException("POPULATION_PROFILE_MIGRATION_REQUIRED");
            var n=current.Copy();n.Revision=checked(n.Revision+1);n.WorkingSeconds+=seconds;
            n.BodyEffects.RemoveAll(e=>e.ExpiresAt<=n.WorkingSeconds);
            Refill(n);SelectMaterialization(n,world);projected=n.Agents.Where(a=>a.Materialized&&(!(world is IPopulationMaterialization publishing)||publishing.IsPublished(a.Id))).ToList();
            projectedDensity=projected.Where(a=>a.Health>0).ToDictionary(a=>a.Id,a=>projected.Count(b=>b.Health>0&&PopulationPoint.Distance(a.Position,b.Position)<=HotspotRadius));
            foreach(var a in n.Agents) {
                if(a.Health<=0) { TickCarcass(n,a,seconds,world);continue; }
                if(a.Materialized&&(!(world is IPopulationMaterialization publication)||publication.IsPublished(a.Id)))StepNear(n,a,seconds,world);
            }
            if(n.WorkingSeconds>=n.NextCoarseAt) { n.NextCoarseAt=n.WorkingSeconds+CoarseInterval;StepFar(n,world); }
            // BirthSequence сохраняется независимо от удаления старого пустого остова: старый UID не возрождается.
            n.Agents.RemoveAll(a=>a.Health<=0&&a.Carcass!=null&&a.Carcass.Remaining==0&&n.WorkingSeconds>=a.Carcass.ExpireAt&&
                !n.PendingImpacts.Any(i=>i.Attacker==a.Id)&&(!(world is IPopulationPhysicalProps props)||!props.PropInUseBy(a.Id)));
            return n;
        }

        void Refill(PopulationState n)
        {
            int living=n.Agents.Count(a=>a.Health>0);
            foreach(var d in n.Dens.OrderBy(d=>d.Id)) {
                if(n.WorkingSeconds<d.NextRefillAt)continue;
                d.NextRefillAt=n.WorkingSeconds+RefillInterval;
                var p=profiles[d.Profile];int missing=d.Capacity-n.Agents.Count(a=>a.Den==d.Id&&a.Health>0);
                for(int k=0;k<missing&&living<MaxLiving&&n.Agents.Count<MaxRecords;k++) {
                    long birth=checked(++d.BirthSequence);var id=PopulationIds.Derive(d.Id,"birth:"+birth);
                    float angle=(float)(birth*2.399963);float distance=2+(birth%7);
                    n.Agents.Add(new PopulationAgent { Id=id,Den=d.Id,Pack=d.Id,Profile=p.Key,Health=p.Health,Ammo=p.InitialAmmo,BirthSequence=birth,
                        Position=d.Position+new PopulationPoint((float)Math.Cos(angle)*distance,0,(float)Math.Sin(angle)*distance),
                        Direction=new PopulationPoint(0,0,1),Behaviour=PopulationBehaviour.Rest,NextDecisionAt=n.WorkingSeconds+birth%5 });living++;
                }
            }
        }

        void SelectMaterialization(PopulationState n,IPopulationWorld world)
        {
            var active=new List<PopulationAgent>();var density=new Dictionary<Guid,int>();
            // Сначала сохраняем существующие проекции, не исчезаем во время атаки/разделки.
            foreach(var a in n.Agents.Where(a=>a.Materialized).OrderBy(a=>a.Id)) {
                bool keep=world.NearObserver(a.Position,DematerializeDistance)||a.Attack!=null||a.Carcass?.Carving!=null;
                if(keep&&active.Count<MaxMaterialized&&ReserveHotspot(active,density,a))active.Add(a);else a.Materialized=false;
            }
            foreach(var a in n.Agents.Where(a=>!a.Materialized&&(a.Health>0||a.Carcass?.Remaining>0)).OrderBy(a=>a.Id)) {
                if(active.Count>=MaxMaterialized)break;
                var p=profiles[a.Profile];
                if(!world.NearObserver(a.Position,MaterializeDistance)||!world.CanMaterialize(a.Position,p.Radius,p.Height)||!ReserveHotspot(active,density,a))continue;
                a.Materialized=true;active.Add(a);
            }
        }
        static bool ReserveHotspot(List<PopulationAgent> active,Dictionary<Guid,int> density,PopulationAgent candidate)
        {
            if(candidate.Health<=0)return true;
            var neighbors=active.Where(a=>a.Health>0&&PopulationPoint.Distance(a.Position,candidate.Position)<=HotspotRadius).ToList();
            if(neighbors.Count>=MaxHotspot||neighbors.Any(a=>density[a.Id]>=MaxHotspot))return false;
            foreach(var a in neighbors)density[a.Id]++;density[candidate.Id]=neighbors.Count+1;return true;
        }

        IEnumerable<PopulationTarget> Targets(PopulationState n,IPopulationWorld world,PopulationAgent self)
        {
            foreach(var t in world.Targets)if(t.Alive&&t.Attackable&&t.Body!=self.Id)yield return t;
            foreach(var a in projected)if(a.Health>0&&a.Id!=self.Id)yield return new PopulationTarget {
                Body=a.Id,PopulationAgent=a.Id,Position=a.Position,Forward=a.Direction,Faction=profiles[a.Profile].Faction,Alive=true,Attackable=true,Noisy=a.Behaviour==PopulationBehaviour.Attack };
        }
        bool Hostile(PopulationAgent a,PopulationTarget t) => profiles[a.Profile].Faction!=t.Faction;
        bool Sees(PopulationAgent a,PopulationTarget t,IPopulationWorld world)
        {
            var p=profiles[a.Profile];float distance=PopulationPoint.Distance(a.Position,t.Position);
            return distance<=p.SenseRange&&world.ClearLine(a.Id,a.Position+new PopulationPoint(0,p.Height*.75f,0),t.Position+new PopulationPoint(0,.5f,0),t.Body);
        }

        void StepNear(PopulationState n,PopulationAgent a,float dt,IPopulationWorld world)
        {
            var p=profiles[a.Profile];var den=n.Dens.First(d=>d.Id==a.Den);double now=n.WorkingSeconds;
            if(a.Attack!=null) { StepAttack(n,a,dt,world);return; }
            var candidates=Targets(n,world,a).Where(t=>Hostile(a,t)).ToList();
            var visible=candidates.Where(t=>Sees(a,t,world)).OrderBy(t=>t.Body==a.Target?0:1).ThenBy(t=>PopulationPoint.Distance(t.Position,a.Position)).ThenBy(t=>t.Body).FirstOrDefault();
            if(visible!=null) {
                a.Target=visible.Body;a.LastSeen=visible.Position;a.LastSeenAt=now;
                if(p.Has(PopulationTraits.Pack)||p.Has(PopulationTraits.Herd))foreach(var ally in n.Agents.Where(x=>x.Pack==a.Pack&&x.Health>0&&x.Id!=a.Id&&PopulationPoint.Distance(x.Position,a.Position)<30)) {
                    ally.LastSeen=visible.Position;ally.LastSeenAt=now;if(ally.Target==Guid.Empty)ally.Target=visible.Body;
                }
            }
            if(a.Health<p.Health*p.FearThreshold&&a.Fear<.65f) { a.Fear=.95f;a.FearUntil=now+5; }
            else a.Fear=Math.Max(0,a.Fear-dt*.02f);
            if(now<a.FearUntil) {
                a.Behaviour=PopulationBehaviour.Fear;a.CamouflageUntil=0;
                var away=(a.Position-a.LastSeen).Flat.Normal;var fleeGoal=PopulationPoint.Distance(a.Position,den.Position)>p.Leash*.8f?den.Position:a.Position+away*p.Speed*dt;
                Move(a,fleeGoal,world,p.Has(PopulationTraits.Hover),p.Speed*dt);return;
            }
            if(PopulationPoint.Distance(a.Position,den.Position)>p.Leash||now-a.LastSeenAt>12&&a.Target!=Guid.Empty) {
                a.Behaviour=PopulationBehaviour.Return;a.Target=Guid.Empty;Move(a,den.Position,world,false,p.Speed*dt);
                if(PopulationPoint.Distance(a.Position,den.Position)<3){a.Behaviour=PopulationBehaviour.Rest;a.Fear=0;}return;
            }
            if(visible!=null) {
                float distance=PopulationPoint.Distance(a.Position,visible.Position);
                a.Behaviour=PopulationBehaviour.Chase;
                if(p.Has(PopulationTraits.Camouflage))a.CamouflageUntil=now+1;
                if(p.Has(PopulationTraits.Decoys)&&now>a.DecoysUntil+7)a.DecoysUntil=now+6;
                if(n.PendingImpacts.Count<MaxPendingImpacts-64&&TryBeginAttack(n,a,visible,world))return;
                var goal=visible.Position;
                if(p.Has(PopulationTraits.Cover)&&distance>6&&world.TryCover(a.Id,a.Position,visible.Position,p.Radius,p.Height,out var cover))goal=cover;
                else if(p.Has(PopulationTraits.Flank)&&distance>4&&distance<25) {
                    int side=(a.Id.ToByteArray()[0]&1)==0?1:-1;var approach=(visible.Position-a.Position).Flat.Normal;
                    goal=visible.Position+new PopulationPoint(-approach.Z,0,approach.X)*(side*(p.Has(PopulationTraits.SmallSwarm)?1.2f:4));a.Behaviour=PopulationBehaviour.Flank;
                }
                if(p.Has(PopulationTraits.SmallSwarm)) {
                    var neighbor=n.Agents.FirstOrDefault(x=>x.Id!=a.Id&&x.Pack==a.Pack&&x.Health>0&&PopulationPoint.Distance(x.Position,a.Position)<.6f);
                    if(neighbor!=null)goal=goal+(a.Position-neighbor.Position).Flat.Normal*.8f;
                }
                Move(a,goal,world,p.Has(PopulationTraits.Hover),p.Speed*dt);return;
            }
            var heard=candidates.Where(t=>t.Noisy&&PopulationPoint.Distance(t.Position,a.Position)<=p.HearingRange).OrderBy(t=>PopulationPoint.Distance(t.Position,a.Position)).FirstOrDefault();
            if(heard!=null) { a.LastSeen=heard.Position;a.LastSeenAt=now;a.Target=heard.Body; }
            if(a.Target!=Guid.Empty&&now-a.LastSeenAt<=12) {
                a.Behaviour=PopulationBehaviour.Search;float phase=(float)now+(a.Id.ToByteArray()[0]%6);
                var search=a.LastSeen+new PopulationPoint((float)Math.Cos(phase)*3,0,(float)Math.Sin(phase)*3);
                Move(a,search,world,p.Has(PopulationTraits.Hover),p.Speed*.65f*dt);return;
            }
            a.CamouflageUntil=0;
            if(now>=a.NextDecisionAt) { a.NextDecisionAt=now+5;a.Behaviour=a.Behaviour==PopulationBehaviour.Rest?PopulationBehaviour.Roam:PopulationBehaviour.Rest; }
            if(a.Behaviour==PopulationBehaviour.Roam) {
                float phase=(float)(now*.07+a.Id.ToByteArray()[0]);Move(a,den.Position+new PopulationPoint((float)Math.Cos(phase)*12,0,(float)Math.Sin(phase)*12),world,p.Has(PopulationTraits.Hover),p.Speed*.35f*dt);
            }
        }

        bool TryBeginAttack(PopulationState n,PopulationAgent a,PopulationTarget target,IPopulationWorld world)
        {
            var p=profiles[a.Profile];float distance=PopulationPoint.Distance(a.Position,target.Position);
            for(int slot=0;slot<p.Attacks.Count;slot++) {
                var attack=p.Attacks[slot];if(distance>attack.Reach||distance<attack.MinimumRange||attack.Kind==PopulationAttackKind.Shot&&a.Ammo==0)continue;
                // Стайные укусы имеют разные фазы; большая стая не наносит общий мгновенный hit.
                if(p.Has(PopulationTraits.SmallSwarm)&&n.WorkingSeconds<a.NextDecisionAt)continue;
                PopulationProp prop=null;
                if(attack.Kind==PopulationAttackKind.Throw&&(!(world is IPopulationPhysicalProps)||!world.TryProp(a.Id,a.Position,out prop)||n.Agents.Any(x=>x.Attack!=null&&x.Attack.Prop==prop.Id)))continue;
                if(!world.ClearLine(a.Id,a.Position+new PopulationPoint(0,p.Height*.65f,0),target.Position+new PopulationPoint(0,.5f,0),target.Body))continue;
                var heading=(target.Position-a.Position).Flat.Normal;var held=a.Position+heading*1.3f+new PopulationPoint(0,1.2f,0);
                if(prop!=null&&!world.TryMove(prop.Id,prop.Position,held,prop.Radius,prop.Radius*2,true,out held))continue;
                a.AttackSequence=checked(a.AttackSequence+1);a.Attack=new PopulationAttack { Id=PopulationIds.Derive(a.Id,"attack:"+a.AttackSequence),Sequence=a.AttackSequence,
                    Target=target.Body,Slot=slot,Stage=PopulationAttackStage.Windup,Due=n.WorkingSeconds+attack.Windup,
                    Origin=a.Position,Aim=target.Position,Heading=heading,Prop=prop?.Id??Guid.Empty,PropOrigin=prop!=null?held:a.Position };
                a.Direction=a.Attack.Heading;a.Behaviour=PopulationBehaviour.Attack;a.CamouflageUntil=0;return true;
            }
            return false;
        }

        void StepAttack(PopulationState n,PopulationAgent a,float dt,IPopulationWorld world)
        {
            var s=a.Attack;var p=profiles[a.Profile];var attack=p.Attacks[s.Slot];double now=n.WorkingSeconds;
            if(s.Stage==PopulationAttackStage.Windup) {
                if(now<s.Due)return;
                s.Stage=PopulationAttackStage.Commit;s.Due=now+attack.CommitSeconds;
                if(attack.Kind==PopulationAttackKind.Shot) { if(a.Ammo<=0){Recover(n,a,attack);return;}a.Ammo--; }
                if(attack.Kind==PopulationAttackKind.Throw&&(!(world is IPopulationPhysicalProps physical)||!physical.PropGranted(s.Prop,a.Id,s.Id))){Recover(n,a,attack);return;}
            }
            if(s.Stage==PopulationAttackStage.Commit) {
                var from=a.Position;var to=from;bool travelled=false,blocked=false;
                if(attack.Kind==PopulationAttackKind.Charge||attack.Kind==PopulationAttackKind.Pounce) {
                    float step=Math.Min(attack.Speed*dt,Math.Max(0,attack.Reach-s.Travelled));s.Travelled+=step;
                    to=s.Origin+s.Heading*s.Travelled;
                    if(attack.Kind==PopulationAttackKind.Pounce)to.Y+=(float)Math.Sin(Math.PI*Math.Min(1,s.Travelled/Math.Max(.1f,Math.Min(attack.Reach,attack.Speed*attack.CommitSeconds))))*1.4f;
                    bool clear=world.TryMove(a.Id,from,to,p.Radius,p.Height,attack.Kind==PopulationAttackKind.Pounce,out var accepted,true);
                    if(clear&&PopulationPoint.Distance(accepted,to)>.4f) { Recover(n,a,attack);return; }
                    blocked=!clear;
                    if(!ReserveMovement(a,accepted)){Recover(n,a,attack);return;}a.Position=accepted;to=accepted;s.Travelled=Math.Min(attack.Reach,(accepted-s.Origin).Flat.Length);travelled=true;
                }
                else if(attack.Kind==PopulationAttackKind.Throw) {
                    // Launch — отдельный durable world-prop переход. Hit получает только actual Physics contact.
                    // Здесь нет аналитического prop sweep/урона и нет вызова Rigidbody до commit.
                    s.Released=true;
                    if(now>=s.Due)Recover(n,a,attack);
                    return;
                }
                if(!s.Released||travelled) {
                    foreach(var target in Targets(n,world,a).Where(t=>Hostile(a,t)).ToArray()) {
                        if(s.HitBodies.Contains(target.Body))continue;
                        bool hit;
                        if(travelled)hit=SegmentDistance(target.Position+new PopulationPoint(0,.5f,0),from+new PopulationPoint(0,attack.Kind==PopulationAttackKind.Throw?0:.5f,0),to+new PopulationPoint(0,attack.Kind==PopulationAttackKind.Throw?0:.5f,0))<=attack.Radius+.4f;
                        else if(attack.Kind==PopulationAttackKind.Stomp)hit=PopulationPoint.Distance(s.Origin,target.Position)<=attack.Radius;
                        else if(attack.Kind==PopulationAttackKind.Shot)hit=target.Body==s.Target&&SegmentDistance(target.Position+new PopulationPoint(0,.65f,0),s.Origin+new PopulationPoint(0,p.Height*.7f,0),s.Aim+new PopulationPoint(0,.65f,0))<.45f;
                        else { var delta=(target.Position-s.Origin).Flat;hit=target.Body==s.Target&&delta.Length<=attack.Reach&&PopulationPoint.Dot(delta.Normal,s.Heading)>=.6f; }
                        var eye=travelled?to+new PopulationPoint(0,attack.Kind==PopulationAttackKind.Throw?0:.5f,0):s.Origin+new PopulationPoint(0,p.Height*.7f,0);
                        if(!hit||!world.ClearLine(a.Id,eye,target.Position+new PopulationPoint(0,.5f,0),target.Body))continue;
                        s.HitBodies.Add(target.Body);
                        if(target.PopulationAgent!=Guid.Empty)ApplyAgentDamage(n,target.PopulationAgent,attack.Damage,now);
                        else {
                            if(n.PendingImpacts.Count>=MaxPendingImpacts)throw new InvalidOperationException("POPULATION_IMPACT_BACKPRESSURE");
                            n.PendingImpacts.Add(new PopulationImpact { Operation=PopulationIds.Derive(s.Id,"victim:"+target.Body.ToString("D")),Attack=s.Id,Attacker=a.Id,VictimBody=target.Body,
                                Profile=p.Key,Slot=s.Slot,AttackSequence=s.Sequence,Origin=eye,Contact=target.Position });
                        }
                    }
                    s.Released=true;
                }
                if(blocked||now>=s.Due)Recover(n,a,attack);
            }
            if(s.Stage==PopulationAttackStage.Recovery&&p.Has(PopulationTraits.Cover)&&world.TryCover(a.Id,a.Position,a.LastSeen,p.Radius,p.Height,out var cover))
                Move(a,cover,world,p.Has(PopulationTraits.Hover),p.Speed*dt);
            if(s.Stage==PopulationAttackStage.Recovery&&now>=s.Due) {
                a.Attack=null;a.Behaviour=PopulationBehaviour.Search;a.NextDecisionAt=now+(a.Id.ToByteArray()[0]%5)*.12;
            }
        }
        static void Recover(PopulationState n,PopulationAgent a,PopulationAttackProfile attack)
        { a.Attack.Stage=PopulationAttackStage.Recovery;a.Attack.Due=n.WorkingSeconds+attack.Recovery; }

        void Move(PopulationAgent a,PopulationPoint goal,IPopulationWorld world,bool aerial,float maxStep=float.MaxValue)
        {
            var p=profiles[a.Profile];var delta=goal-a.Position;if(delta.Length>maxStep)goal=a.Position+delta.Normal*maxStep;
            if(world.TryMove(a.Id,a.Position,goal,p.Radius,p.Height,aerial,out var accepted)&&ReserveMovement(a,accepted)) { a.Direction=(accepted-a.Position).Flat.Normal;a.Position=accepted; }
        }
        bool ReserveMovement(PopulationAgent a,PopulationPoint point)
        {
            if(!a.Materialized)return true;
            var oldNeighbors=projected.Where(b=>b.Health>0&&b.Id!=a.Id&&PopulationPoint.Distance(b.Position,a.Position)<=HotspotRadius).ToList();
            var newNeighbors=projected.Where(b=>b.Health>0&&b.Id!=a.Id&&PopulationPoint.Distance(b.Position,point)<=HotspotRadius).ToList();
            if(newNeighbors.Count>=MaxHotspot||newNeighbors.Any(b=>projectedDensity[b.Id]-(oldNeighbors.Contains(b)?1:0)+1>MaxHotspot))return false;
            foreach(var b in oldNeighbors)projectedDensity[b.Id]--;foreach(var b in newNeighbors)projectedDensity[b.Id]++;projectedDensity[a.Id]=newNeighbors.Count+1;return true;
        }
        void StepFar(PopulationState n,IPopulationWorld world)
        {
            foreach(var den in n.Dens) {
                if(den.Migration.Count>0&&n.WorkingSeconds>=den.NextMigrationAt) { den.NextMigrationAt=n.WorkingSeconds+300;den.MigrationIndex=(den.MigrationIndex+1)%den.Migration.Count;den.Position=den.Migration[den.MigrationIndex]; }
                foreach(var a in n.Agents.Where(a=>a.Den==den.Id&&a.Health>0&&!a.Materialized)) {
                    var p=profiles[a.Profile];a.Attack=null;a.CamouflageUntil=0;a.DecoysUntil=0;a.Target=Guid.Empty;
                    a.Behaviour=n.WorkingSeconds<a.FearUntil?PopulationBehaviour.Fear:PopulationBehaviour.Return;
                    // Упрощённый агент следует навигации тем же шагом; не телепортируется через стены/камень.
                    Move(a,den.Position,world,p.Has(PopulationTraits.Hover),p.Speed*(float)CoarseInterval*.35f);
                    if(PopulationPoint.Distance(a.Position,den.Position)<4)a.Behaviour=PopulationBehaviour.Rest;
                }
            }
            // Один контакт на агента за coarse tick, только собственные дальние популяции.
            // Игроки и внешние NPC получают урон лишь при материализованном геометрическом commit.
            var cells=new Dictionary<string,List<PopulationAgent>>();
            foreach(var a in n.Agents.Where(a=>!a.Materialized&&a.Health>0)) {
                string key=Math.Floor(a.Position.X/20)+":"+Math.Floor(a.Position.Z/20);
                if(!cells.TryGetValue(key,out var list)){list=new List<PopulationAgent>();cells.Add(key,list);}list.Add(a);
            }
            var fought=new HashSet<Guid>();
            foreach(var cell in cells.Values)foreach(var a in cell.OrderBy(x=>x.Id)) {
                if(a.Health<=0||fought.Contains(a.Id))continue;var p=profiles[a.Profile];
                var b=cell.Where(x=>x.Health>0&&!fought.Contains(x.Id)&&profiles[x.Profile].Faction!=p.Faction&&PopulationPoint.Distance(x.Position,a.Position)<8).OrderBy(x=>x.Id).FirstOrDefault();
                if(b==null||!world.ClearLine(a.Id,a.Position+new PopulationPoint(0,.5f,0),b.Position+new PopulationPoint(0,.5f,0),b.Id))continue;
                float da=p.Attacks.Max(x=>x.Damage)*.3f,db=profiles[b.Profile].Attacks.Max(x=>x.Damage)*.3f;
                ApplyAgentDamage(n,a.Id,db,n.WorkingSeconds);ApplyAgentDamage(n,b.Id,da,n.WorkingSeconds);
                a.FearUntil=n.WorkingSeconds+8;b.FearUntil=n.WorkingSeconds+8;fought.Add(a.Id);fought.Add(b.Id);
            }
        }

        // Вызывается только после разрешённого server ballistic/melee impact; operation dedup — в существующем WorldTransaction.
        public PopulationState ProposeAgentDamage(PopulationState current,Guid agent,float serverDamage)
        {
            if(!Finite(serverDamage)||serverDamage<0||serverDamage>5000)throw new ArgumentOutOfRangeException(nameof(serverDamage));
            if(current.ProfileSignature!=profileSignature)throw new InvalidOperationException("POPULATION_PROFILE_MIGRATION_REQUIRED");
            var n=current.Copy();n.Revision=checked(n.Revision+1);ApplyAgentDamage(n,agent,serverDamage,n.WorkingSeconds);return n;
        }
        static void ApplyAgentDamage(PopulationState n,Guid id,float damage,double now)
        {
            var a=n.Agents.FirstOrDefault(x=>x.Id==id);if(a==null||a.Health<=0)return;a.Health=Math.Max(0,a.Health-damage);a.CamouflageUntil=0;a.Fear=Math.Min(1,a.Fear+.2f);
            if(a.Health>0)return;a.Behaviour=PopulationBehaviour.Dead;a.Attack=null;a.Target=Guid.Empty;a.DeadAt=now;
            a.Carcass=new PopulationCarcass { Id=PopulationIds.Derive(a.Id,"carcass"),ExpireAt=now+CarcassLifetime };
        }

        public PopulationState ProposeBeginCarving(PopulationState current,Guid carcass,Guid operation,Guid actorCharacter,IPopulationWorld world)
        {
            if(operation==Guid.Empty||!world.TryCarver(actorCharacter,out var actor))throw new ArgumentException("POPULATION_CARVING_INTENT");
            var n=current.Copy();var a=n.Agents.FirstOrDefault(x=>x.Carcass?.Id==carcass);
            if(a==null||a.Carcass.Remaining!=1||n.WorkingSeconds>=a.Carcass.ExpireAt||!ValidCarver(a,actor,world))throw new InvalidOperationException("POPULATION_CARVING_UNAVAILABLE");
            var old=a.Carcass.Carving;
            if(old!=null) {
                if(old.Operation==operation&&old.Actor==actor.Character&&old.Body==actor.Body&&old.Session==actor.Session&&old.Tool==actor.Tool)return n;
                throw new InvalidOperationException("POPULATION_CARCASS_BUSY");
            }
            a.Carcass.Carving=new PopulationCarving { Operation=operation,Actor=actor.Character,Body=actor.Body,Session=actor.Session,Tool=actor.Tool,InjuryRevision=actor.InjuryRevision,StartedAt=actor.Position };
            n.Revision=checked(n.Revision+1);return n;
        }
        void TickCarcass(PopulationState n,PopulationAgent a,float dt,IPopulationWorld world)
        {
            var c=a.Carcass;if(c==null)return;
            if(n.WorkingSeconds>=c.ExpireAt){c.Remaining=0;c.Carving=null;return;}
            var job=c.Carving;if(job==null)return;
            if(!world.TryCarver(job.Actor,out var actor)||!Continuous(a,job,actor,world)) { c.Carving=null;return; }
            if(job.Ready)return;job.Progress=Math.Min(profiles[a.Profile].CarvingSeconds,job.Progress+dt*actor.ActionRate);job.Ready=job.Progress>=profiles[a.Profile].CarvingSeconds;
        }
        public static bool Continuous(PopulationAgent a,PopulationCarving job,PopulationCarver actor,IPopulationWorld world)
            => actor!=null&&job.Body==actor.Body&&job.Session==actor.Session&&job.Tool==actor.Tool&&job.Actor==actor.Character&&job.InjuryRevision==actor.InjuryRevision&&
                PopulationPoint.Distance(job.StartedAt,actor.Position)<=.15f&&ValidCarver(a,actor,world);
        static bool ValidCarver(PopulationAgent a,PopulationCarver actor,IPopulationWorld world)
            => actor!=null&&Finite(actor.ActionRate)&&actor.ActionRate>0&&actor.ActionRate<=1&&actor.Character!=Guid.Empty&&actor.Body!=Guid.Empty&&actor.Session!=Guid.Empty&&actor.Tool!=Guid.Empty&&actor.ConnectedAuthority&&actor.Conscious&&actor.HoldingSuitableTool&&actor.HoldingAction&&
                PopulationPoint.Distance(a.Position,actor.Position)<=2.5f&&world.ClearLine(a.Id,actor.Position+new PopulationPoint(0,.8f,0),a.Position+new PopulationPoint(0,.3f,0),a.Id);
        public static float SegmentDistance(PopulationPoint point,PopulationPoint start,PopulationPoint end)
        { var d=end-start;float length=d.Length;if(length<.0001f)return PopulationPoint.Distance(point,start);float t=Math.Max(0,Math.Min(1,PopulationPoint.Dot(point-start,d)/(length*length)));return PopulationPoint.Distance(point,start+d*t); }
        static bool Finite(float n) => !float.IsNaN(n)&&!float.IsInfinity(n);

        // Не вызывать SQL на каждом physics tick. Эта граница выявляет критичный delta;
        // обычные pose/таймеры/прогресс разделки входят в BAL-004 checkpoint раз в 10 с.
        public static bool RequiresDurableCommit(PopulationState before,PopulationState after)
        {
            if(before.Agents.Count!=after.Agents.Count||before.Dens.Count!=after.Dens.Count||
                !before.PendingImpacts.Select(i=>i.Operation).SequenceEqual(after.PendingImpacts.Select(i=>i.Operation)))return true;
            var oldDens=before.Dens.ToDictionary(d=>d.Id);
            if(after.Dens.Any(d=>!oldDens.TryGetValue(d.Id,out var old)||old.BirthSequence!=d.BirthSequence))return true;
            var oldAgents=before.Agents.ToDictionary(a=>a.Id);
            return after.Agents.Any(a=>!oldAgents.TryGetValue(a.Id,out var old)||a.Health!=old.Health||a.Ammo!=old.Ammo||a.Carcass?.Remaining!=old.Carcass?.Remaining||ThrowTransition(old.Attack,a.Attack));
        }
        static bool ThrowTransition(PopulationAttack before,PopulationAttack after)
        {
            if((before?.Prop??Guid.Empty)==Guid.Empty&&(after?.Prop??Guid.Empty)==Guid.Empty)return false;
            return before?.Id!=after?.Id||before?.Stage!=after?.Stage||before?.Released!=after?.Released;
        }
    }
}
