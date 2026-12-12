using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DevGame.World.Population;

namespace DevGame.S1.Zone
{
    public sealed class ZonePopulationProjection
    {
        public Guid Id, RealAgent;
        public string Profile;
        public PopulationPoint Position, Direction;
        public PopulationBehaviour Behaviour;
        public PopulationAttackStage AttackStage;
        public PopulationAttackKind AttackKind;
        public Guid Attack, Prop;
        public PopulationPoint LockedAim, PropPosition;
        public float Opacity;
        public bool Decoy, Carcass;
        public double StageEndsAt;
        public float DeathElapsedSeconds;

        // Только server -> presentation. Эти проекции не становятся damage targets/инвентарём.
        public static IEnumerable<ZonePopulationProjection> Read(PopulationState state,IReadOnlyDictionary<string,PopulationProfile> profiles)
        {
            foreach(var a in state.Agents.Where(a=>a.Materialized)) {
                var p=profiles[a.Profile];var s=a.Attack;var attack=s==null?null:p.Attacks[s.Slot];
                var prop=default(PopulationPoint);
                // Физический prop публикуется собственной world-owned replica. NPC projection не рисует вторую траекторию.
                yield return new ZonePopulationProjection { Id=a.Id,RealAgent=a.Id,Profile=a.Profile,Position=a.Position,Direction=a.Direction,Behaviour=a.Behaviour,
                    AttackStage=s?.Stage??PopulationAttackStage.None,AttackKind=attack?.Kind??PopulationAttackKind.Bite,Attack=s?.Id??Guid.Empty,Prop=s?.Prop??Guid.Empty,
                    LockedAim=s?.Aim??a.Position,PropPosition=prop,StageEndsAt=s?.Due??0,Opacity=a.CamouflageUntil>state.WorkingSeconds ? .12f : 1,Carcass=a.Health<=0,DeathElapsedSeconds=a.Health<=0?(float)Math.Min(86400,Math.Max(0,state.WorkingSeconds-a.DeadAt)):0 };
                if(a.Health<=0||a.DecoysUntil<=state.WorkingSeconds)continue;
                for(int i=0;i<3;i++) {
                    float phase=(float)(state.WorkingSeconds*.5+i*Math.PI*2/3);var offset=new PopulationPoint((float)Math.Cos(phase)*3,0,(float)Math.Sin(phase)*3);
                    yield return new ZonePopulationProjection { Id=PopulationIds.Derive(a.Id,"decoy:"+a.DecoysUntil.ToString("R",CultureInfo.InvariantCulture)+":"+i),RealAgent=a.Id,Profile=a.Profile,
                        Position=a.Position+offset,Direction=a.Direction,Behaviour=a.Behaviour,Decoy=true,Opacity=.8f,StageEndsAt=a.DecoysUntil };
                }
            }
        }
        public static PopulationBodyEffect Disorientation(PopulationState state,Guid serverBody)
            => state.BodyEffects.FirstOrDefault(e=>e.Body==serverBody&&e.ExpiresAt>state.WorkingSeconds)?.Copy();
    }
}
