using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DevGame.S1.Zone;
using DevGame.World.Population;
using DevGame.World.Server;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        // Outbox entry уже durable. Его удаление и фактическое S2 повреждение/смерть — один commit.
        async Task DeliverS4PopulationImpact(PopulationImpact impact)
        {
            if(!s4PopulationBodyOwners.TryGetValue(impact.VictimBody,out var victimId))throw new InvalidDataException("S4_POPULATION_OUTBOX_VICTIM_UNRESOLVED");
            var live=sessions.Values.FirstOrDefault(s=>s.Character==victimId);bool offline=live==null;
            if(offline){if(heldAccounts.Contains(victimId)||!stockActorLocks.Add(victimId))return;}
            else if(live.Busy||HasQueuedCombat(live)||live.State==null||live.Player==null)return;
            else live.Busy=true;
            try
            {
                var saved=offline?await store.LoadAsync(worldId,victimId,lifetime.Token):null;
                if(offline&&saved==null)throw new InvalidDataException("S4_POPULATION_OUTBOX_CHARACTER_MISSING");
                var before=offline?ExpeditionState.Decode(saved.State):live.State.Copy();long version=offline?saved.Version:live.Version;
                if(!offline)Capture(live,before);
                var proposal=ZoneS2PopulationBridge.ProposeImpact(s4Population,before,impact.Operation,DateTimeOffset.UtcNow,s4PopulationProfiles);
                var prior=await store.LoadWorldOperationAsync(worldId,impact.Operation,lifetime.Token);
                if(prior!=null)
                {
                    if(prior.ActorCharacterId!=victimId||!prior.Result.SequenceEqual(proposal.Receipt))throw new InvalidOperationException("S4_POPULATION_OUTBOX_BINDING");
                    var restored=await ReadbackS3AcknowledgedCharacters(impact.Operation,victimId,proposal.Receipt,prior,new[]{live});
                    try{await ReloadS4Population();foreach(var target in restored.Online)AcceptSurvivor(target,restored.Characters[target.Character],restored.Versions[target.Character],"Попадание уже сохранено");}
                    catch(Exception error){QuarantineS3Acknowledgement(impact.Operation,error);throw new S3CommittedRecoveryRequired(impact.Operation,true,error);}return;
                }
                var entities=new List<EntityWrite>();var events=new List<S3AuthoritativeEvent>();
                if(proposal.Corpse!=null)entities.Add(new EntityWrite(proposal.Corpse.Id,"corpse",0,S2Corpse.Format,proposal.Corpse.Encode(),false,DateTimeOffset.FromUnixTimeSeconds(proposal.Corpse.ExpiresUnixSeconds)));
                if(proposal.Applied)
                {
                    MarkS3Combat(proposal.Character,DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                    float damage=Math.Max(0,before.Vitals.Parts.Sum()-proposal.Character.Vitals.Parts.Sum());
                    // Existing damage-taken event does not credit the victim with combat XP.
                    events.Add(ResultEvent(impact.Operation,proposal.Character,S3ProgressEventKind.WorldAction,S3Skill.None,Math.Max(1,(int)Math.Ceiling(damage)),"population-damage-taken"));
                }
                var interrupted=proposal.InterruptsAction?live?.SurvivalJob:null;var player=live?.Player;var authority=live?.Authority;
                var result=await CommitS4PopulationState(proposal.Population,victimId,version,proposal.Character,impact.Operation,proposal.Receipt,events,entities,
                    interrupted!=null&&interrupted.BunkerId!=Guid.Empty?(Action<S3Realm>)(realm=>EditS3JobReservation(realm,interrupted,false)):null,
                    ()=>offline?!sessions.Values.Any(s=>s.Character==victimId):ReferenceEquals(live.Player,player)&&ReferenceEquals(live.Authority,authority)&&live.Version==version&&live.State.BodyId==before.BodyId);
                if(!offline)
                {
                    if(result.CommitAttempted&&proposal.InterruptsAction){live.ExternalDamageRevision++;CancelExpeditionPending(live,"Действие прервано ранением");s4PopulationHolds.Remove(live);}
                    AcceptSurvivor(live,result.Characters[victimId],result.Versions[victimId],proposal.Corpse==null?"Попадание сохранено":"Персонаж погиб; вещи остались на теле");
                }
                if(proposal.Corpse!=null){var record=await store.ReadEntityAsync(worldId,proposal.Corpse.Id,lifetime.Token);if(record!=null)corpses[record.EntityId]=record;}
            }
            finally{if(!s3AcknowledgementQuarantined){if(offline)stockActorLocks.Remove(victimId);else live.Busy=false;}}
        }
        bool TryS4PopulationMelee(Session actor,Guid operation,Vector3 origin,Vector3 forward,float nearest,bool bareHands)
        {
            if(!S4WorldEnabled||S4CharacterSpace(actor.Character)!=S4InterestIndex.Surface||s4Population==null||s4PopulationFailed||S4PopulationProtected(actor.Player.transform.position))return false;
            var candidate=s4Population.Agents.Where(a=>a.Materialized&&a.Health>0&&s4PopulationReplicas.ContainsKey(a.Id)).OrderBy(a=>Vector3.Distance(origin,V(a.Position))).ThenBy(a=>a.Id)
                .FirstOrDefault(a=>{var point=V(a.Position)+Vector3.up*s4PopulationProfiles[a.Profile].Height*.5f;var flat=point-origin;flat.y=0;return Vector3.Distance(origin,point)<nearest&&flat.sqrMagnitude>.001f&&Vector3.Dot(forward,flat.normalized)>=.65f&&s4PopulationWorld.ClearLine(Guid.Empty,S4PopulationContent.Point(origin),S4PopulationContent.Point(point),a.Id);});
            if(candidate==null)return false;
            Guid tool=actor.State.HandsId;
            EnqueueCombat(new CombatHit{Operation=S1InventoryCatalog.DeterministicId(operation,bareHands?"knife-impact":"population-knife:"+candidate.Id.ToString("D")),SourceOperation=operation,Shooter=actor.Character,Actor=actor,ActorBody=actor.State.BodyId,Knife=tool,BareHands=bareHands,PopulationAgent=candidate.Id,VictimBody=candidate.Id,Part=S2BodyPart.Chest,Damage=bareHands?S2CombatCatalog.FistDamage:S2CombatCatalog.KnifeDamage,Cos=1});return true;
        }
        bool HandleS4PopulationImpact(Round round,RaycastHit hit,float energy)
        {
            if(!S4WorldEnabled||round.Space!=S4InterestIndex.Surface||hit.collider==null)return false;var replica=hit.collider.GetComponentInParent<S4PopulationReplica>();if(replica==null)return false;
            if(replica.Decoy.Value)return true;
            if(!Guid.TryParse(replica.Agent.Value.ToString(),out var agent)||!s4PopulationReplicas.TryGetValue(agent,out var root)||root!=replica.gameObject)return true;
            if(!float.IsFinite(energy)||energy<=0||energy>4||round.Operation==Guid.Empty)throw new InvalidOperationException("S2_COMBAT_ROUND_INVARIANT");
            var actor=sessions.Values.FirstOrDefault(s=>s.Character==round.Shooter);
            EnqueueCombat(new CombatHit{Operation=S1InventoryCatalog.DeterministicId(round.Operation,"population-impact:"+agent.ToString("D")),SourceOperation=round.Operation,Shooter=round.Shooter,Actor=actor,ActorBody=round.ShooterBody,PopulationAgent=agent,VictimBody=agent,Part=S2BodyPart.Chest,Damage=Mathf.Min(500,round.Profile.Damage*energy),Cos=1});return true;
        }
        // Existing StepCombatDamage сохраняет Busy/queue ordering/retry тем же CombatHit operation.
        async Task<bool> ApplyS4PopulationHit(CombatHit hit)
        {
            await s4WorldGate.WaitAsync(lifetime.Token);Session actor=null;bool offline=false,ownsBusy=false,ownsOffline=false;
            try
            {
                actor=sessions.Values.FirstOrDefault(s=>s.Character==hit.Shooter&&s.State!=null);
                offline=actor==null;
                if(offline)
                {if(heldAccounts.Contains(hit.Shooter)||!stockActorLocks.Add(hit.Shooter))return false;ownsOffline=true;}
                else if(!ReferenceEquals(actor,hit.Actor))
                {if(actor.Busy)return false;actor.Busy=true;ownsBusy=true;}
                var prior=await store.LoadWorldOperationAsync(worldId,hit.Operation,lifetime.Token);
                if(prior!=null)
                {
                    if(prior.ActorCharacterId!=hit.Shooter||!prior.Result.SequenceEqual(hit.Receipt))throw new InvalidOperationException("S2_COMBAT_OPERATION_BINDING");
                    var restored=await ReadbackS3AcknowledgedCharacters(hit.Operation,hit.Shooter,hit.Receipt,prior,new[]{actor});
                    try{await ReloadS4Population();foreach(var target in restored.Online)AcceptSurvivor(target,restored.Characters[target.Character],restored.Versions[target.Character],"Попадание уже сохранено");ProjectS4Population();}
                    catch(Exception error){QuarantineS3Acknowledgement(hit.Operation,error);throw new S3CommittedRecoveryRequired(hit.Operation,true,error);}AckS5MeleeImpact(hit,false);return true;
                }
                if(hit.IsMelee&&!S5MeleeTargetValid(hit)){AckS5MeleeImpact(hit,true);return true;}
                if(!S4WorldEnabled||s4Population==null||s4PopulationFailed)throw new InvalidOperationException("S4_POPULATION_NOT_READY");
                var record=offline?await store.LoadAsync(worldId,hit.Shooter,lifetime.Token):null;
                if(offline&&record==null)throw new InvalidDataException("S4_POPULATION_SHOOTER_MISSING");
                var before=offline?ExpeditionState.Decode(record.State):actor.State.Copy();long version=offline?record.Version:actor.Version;
                // Нож ещё не был durable принят; новая сессия/тело/закрытая authority отменяет его.
                // Летящая пуля уже оплачена обычным fire receipt и переживает disconnect стрелка.
                if(hit.IsMelee&&(offline||!ReferenceEquals(actor,hit.Actor)||before.BodyId!=hit.ActorBody||before.Vitals.Life!=S2LifeState.Conscious||before.Vitals.Sleeping||before.HandsId!=hit.Knife||hit.BareHands&&before.Vitals.Stamina<S2CombatCatalog.FistStamina||!CurrentS3Admission(actor))){AckS5MeleeImpact(hit,true);return true;}
                var current=s4Population.Agents.SingleOrDefault(a=>a.Id==hit.PopulationAgent);
                if(current==null){if(hit.IsMelee){AckS5MeleeImpact(hit,true);return true;}throw new InvalidOperationException("S4_POPULATION_IMPACT_AGENT_MISSING");}
                var next=s4PopulationSimulation.ProposeAgentDamage(s4Population,current.Id,hit.Damage);var after=next.Agents.Single(a=>a.Id==current.Id);
                float actualDamage=current.Health-after.Health;bool killed=current.Health>0&&after.Health==0;
                var character=hit.BareHands?S2Rules.ProposeFistCost(before):hit.Knife==Guid.Empty?before.Copy():S2Rules.ProposeWeaponWear(before,hit.Knife);if(!offline)Capture(actor,character);
                var events=new List<S3AuthoritativeEvent>();
                if(actualDamage>0)
                {
                    MarkS3Combat(character,hit.EventUnix);character.AwardGeneralXp(5);character.AddSkillXp(S3Skill.Weapons,5);
                    var e=ResultEvent(hit.Operation,character,S3ProgressEventKind.Combat,S3Skill.Weapons,Math.Max(1,(int)Math.Ceiling(actualDamage)),"population-damage");
                    e.Unix=hit.EventUnix;e.DamageMilliHp=(long)Math.Round(actualDamage*1000d,MidpointRounding.AwayFromZero);e.Killed=killed;e.Hostile=false;events.Add(e);
                }
                var player=actor?.Player;var authority=actor?.Authority;Guid body=before.BodyId;
                var result=await CommitS4PopulationState(next,hit.Shooter,version,character,hit.Operation,hit.Receipt,events,
                    guard:()=>offline?!sessions.Values.Any(s=>s.Character==hit.Shooter):ReferenceEquals(actor.Player,player)&&ReferenceEquals(actor.Authority,authority)&&actor.State.BodyId==body&&actor.Version==version&&
                        (!hit.IsMelee||IntentSessionActive(actor,player,player.OwnerClientId,authority)&&S5MeleeTargetValid(hit)));
                if(!offline)AcceptSurvivor(actor,result.Characters[hit.Shooter],result.Versions[hit.Shooter],hit.BareHands?"Кулаки: попадание сохранено":hit.Knife==Guid.Empty?"Попадание сохранено":"Нож: попадание сохранено");ProjectS4Population();AckS5MeleeImpact(hit,false);return true;
            }
            finally{if(!s3AcknowledgementQuarantined){if(ownsOffline)stockActorLocks.Remove(hit.Shooter);if(ownsBusy)actor.Busy=false;}s4WorldGate.Release();}
        }
    }
}
