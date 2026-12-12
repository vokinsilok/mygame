using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DevGame.World.Population;

namespace DevGame.S1.Zone
{
    public sealed class ZoneS2ImpactProposal
    {
        public Guid Operation;
        public PopulationState Population;
        public ExpeditionState Character;
        public S2Corpse Corpse;
        public bool Applied, InterruptsAction;
        public byte[] Receipt;
    }
    public sealed class ZoneHarvestGrant
    {
        public string Key;
        public S1ItemTemplate Template;
        public int Count;
        public Guid Item;
        public bool Contaminated;
    }
    public sealed class ZoneS2HarvestProposal
    {
        public Guid Operation;
        public PopulationState Population;
        public ExpeditionState Character;
        public byte[] Receipt;
    }

    // Без БД/очереди/кошелька: dedicated включает обе proposals в существующий WorldTransaction.
    // Файл должен попасть в DevGame.S1 (Runtime), т.к. дополнение partial S2Rules — тот же assembly.
    public static class ZoneS2PopulationBridge
    {
        public static ZoneS2ImpactProposal ProposeImpact(PopulationState current,ExpeditionState victim,Guid operation,DateTimeOffset utc,
            IReadOnlyDictionary<string,PopulationProfile> profiles)
        {
            PopulationPersistence.Validate(current,profiles);victim.Validate();
            var hit=current.PendingImpacts.SingleOrDefault(i=>i.Operation==operation)??throw new InvalidOperationException("ZONE_IMPACT_NOT_PENDING");
            var profile=profiles[hit.Profile].Attacks[hit.Slot];var next=current.Copy();next.Revision=checked(next.Revision+1);next.PendingImpacts.RemoveAll(i=>i.Operation==operation);
            var result=new ZoneS2ImpactProposal { Operation=operation,Population=next,Character=victim.Copy(),Receipt=ImpactReceipt(hit,profile,victim.CharacterId) };
            // Body UID обязателен: отложенный удар не поражает новое тело после respawn.
            if(victim.BodyId!=hit.VictimBody||victim.Vitals.Life==S2LifeState.Dead)return result;
            S2BodyPart part=profile.Kind==PopulationAttackKind.Bite||profile.Kind==PopulationAttackKind.Charge?S2BodyPart.LeftLeg:
                profile.Kind==PopulationAttackKind.Stomp?S2BodyPart.RightLeg:profile.Kind==PopulationAttackKind.Disorient?S2BodyPart.Head:S2BodyPart.Chest;
            ExpeditionState n;
            if(profile.Kind==PopulationAttackKind.Shot)n=S2Rules.ProposeBallisticHit(victim,part,profile.Damage,profile.Penetration,1,out _);
            else n=S2Rules.ProposeDamage(victim,part,profile.Damage,profile.Damage>0?(byte)1:(byte)0);
            float appliedPsi=profile.Psi;
            if(profile.Psi>0) {
                float seconds=Math.Max(.001f,profile.CommitSeconds),shield=0;
                foreach(var item in n.Items.Where(i=>i.Template==S4ZoneItems.PsiProtection&&i.Slot==S1ItemSlot.Headgear&&i.ParentId==Guid.Empty&&i.H>0)) {
                    float available=Math.Min(seconds,item.ChargeSeconds);shield=Math.Min(1,shield+Math.Min(1,item.H/100)*available/seconds);item.ChargeSeconds=Math.Max(0,item.ChargeSeconds-seconds);
                }
                appliedPsi=profile.Psi*(1-shield);n.Vitals.Psi=Math.Min(100,n.Vitals.Psi+appliedPsi);n.Vitals.Shock=Math.Min(100,n.Vitals.Shock+appliedPsi*.25f);n.Vitals.Evaluate();n.SyncHealth();n.Validate();
            }
            if(profile.DisorientationSeconds>0&&appliedPsi>0) {
                var effect=next.BodyEffects.FirstOrDefault(e=>e.Body==victim.BodyId);
                if(effect==null) {
                    if(next.BodyEffects.Count>=4096)throw new InvalidOperationException("ZONE_EFFECT_BUDGET");
                    effect=new PopulationBodyEffect { Body=victim.BodyId };next.BodyEffects.Add(effect);
                }
                effect.SourceOperation=operation;effect.ExpiresAt=Math.Max(effect.ExpiresAt,next.WorkingSeconds+profile.DisorientationSeconds);effect.Intensity=Math.Max(effect.Intensity,Math.Min(1,appliedPsi/20));
            }
            result.InterruptsAction=profile.Damage>0||appliedPsi>0;result.Applied=true;
            if(n.Vitals.Life==S2LifeState.Dead) {
                var death=S2LifeRules.ProposeDeath(n,operation,S1InventoryCatalog.DeterministicId(operation,"corpse"),utc);n=death.Character;result.Corpse=death.Corpse;
            }
            result.Character=n;return result;
        }

        public static ZoneS2HarvestProposal ProposeHarvest(PopulationState current,ExpeditionState actor,Guid carcassId,IPopulationWorld world,
            IReadOnlyDictionary<string,PopulationProfile> profiles)
        {
            PopulationPersistence.Validate(current,profiles);actor.Validate();
            var source=current.Agents.SingleOrDefault(a=>a.Carcass?.Id==carcassId)??throw new InvalidOperationException("ZONE_CARCASS_MISSING");
            var c=source.Carcass;var j=c.Carving;
            if(c.Remaining!=1||current.WorkingSeconds>=c.ExpireAt||j==null||!j.Ready||j.Actor!=actor.CharacterId||j.Body!=actor.BodyId||
                !world.TryCarver(actor.CharacterId,out var trusted)||!PopulationSimulation.Continuous(source,j,trusted,world))throw new InvalidOperationException("ZONE_CARVING_NOT_CONTINUOUS");
            var profile=profiles[source.Profile];Guid operation=PopulationIds.Derive(j.Operation,"complete");var grants=new List<ZoneHarvestGrant>();
            for(int left=profile.Meat,index=0;left>0;index++) {
                int count=Math.Min(left,S1InventoryCatalog.StackLimit(S1ItemTemplate.Food));string key="meat.contaminated:"+index;
                grants.Add(new ZoneHarvestGrant { Key=key,Template=S1ItemTemplate.Food,Count=count,Item=S1InventoryCatalog.DeterministicId(operation,key),Contaminated=true });left-=count;
            }
            // Строго собственный зарегистрированный S4 template, не клиентский выбор награды.
            if(!ZonePartCatalog.TryResolve(profile.PartKey,out var template)||!Enum.IsDefined(typeof(S1ItemTemplate),template))
                throw new InvalidOperationException("ZONE_PART_TEMPLATE_NOT_REGISTERED:"+profile.PartKey);
            grants.Add(new ZoneHarvestGrant { Key=profile.PartKey,Template=template,Count=1,Item=S1InventoryCatalog.DeterministicId(operation,profile.PartKey) });
            var character=S2Rules.ProposePopulationHarvest(actor,j.Tool,grants);
            var next=current.Copy();var done=next.Agents.Single(a=>a.Id==source.Id).Carcass;done.Remaining=0;done.Carving=null;next.Revision=checked(next.Revision+1);
            return new ZoneS2HarvestProposal { Operation=operation,Population=next,Character=character,Receipt=HarvestReceipt(carcassId,j,actor.CharacterId,grants) };
        }
        static byte[] ImpactReceipt(PopulationImpact h,PopulationAttackProfile p,Guid character)
        {
            using(var s=new MemoryStream())using(var w=new BinaryWriter(s,Encoding.UTF8,true)) {
                w.Write("S4_POPULATION_IMPACT_V1");w.Write(h.Operation.ToByteArray());w.Write(h.Attack.ToByteArray());w.Write(h.Attacker.ToByteArray());w.Write(character.ToByteArray());w.Write(h.VictimBody.ToByteArray());w.Write(h.Profile);w.Write(h.Slot);
                w.Write(p.Damage);w.Write(p.Penetration);w.Write(p.Psi);w.Write(p.DisorientationSeconds);w.Flush();return s.ToArray();
            }
        }
        static byte[] HarvestReceipt(Guid carcass,PopulationCarving job,Guid character,List<ZoneHarvestGrant> grants)
        {
            using(var s=new MemoryStream())using(var w=new BinaryWriter(s,Encoding.UTF8,true)) {
                w.Write("S4_POPULATION_CARVING_V1");w.Write(carcass.ToByteArray());w.Write(job.Operation.ToByteArray());w.Write(character.ToByteArray());w.Write(job.Body.ToByteArray());w.Write(job.Tool.ToByteArray());w.Write(grants.Count);
                foreach(var g in grants){w.Write(g.Key);w.Write((byte)g.Template);w.Write(g.Count);w.Write(g.Item.ToByteArray());w.Write(g.Contaminated);}w.Flush();return s.ToArray();
            }
        }
    }
}

namespace DevGame.S1
{
    public static partial class S2Rules
    {
        // Реальный S2 инвентарь/вес/UID/tool wear; никаких параллельных item сущностей.
        public static ExpeditionState ProposePopulationHarvest(ExpeditionState current,Guid knife,IReadOnlyList<Zone.ZoneHarvestGrant> grants)
        {
            var n=Edit(current);var tool=Item(n,knife);Free(n,knife);
            if(n.HandsId!=knife||tool.Template!=S1ItemTemplate.Knife||tool.H<=0||grants.Count<1||grants.Count>5)throw new InvalidOperationException("ZONE_CARVING_TOOL");
            n.RequireAdditionAllowed();
            foreach(var g in grants) {
                if(g.Item==Guid.Empty||g.Count<=0||g.Count>S1InventoryCatalog.StackLimit(g.Template)||
                    (g.Template!=S1ItemTemplate.Food&&!Zone.ZonePartCatalog.IsPart(g.Template))||g.Contaminated!=(g.Template==S1ItemTemplate.Food))throw new InvalidOperationException("ZONE_CARVING_OUTPUT");
                n.AddS2(g.Template,g.Item,g.Count,"ordinary");Item(n,g.Item).Contaminated=g.Contaminated;
            }
            tool.H=Math.Max(0,tool.H-S2CombatCatalog.KnifeWear*4);n.RequireAdditionAllowed();return Done(n);
        }
    }
}
