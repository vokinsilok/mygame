using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DevGame.Prototype.Core;
using DevGame.World.Server;
using UnityEngine;
namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        sealed class CombatHit
        {
            public Guid Operation,SourceOperation,Shooter,VictimBody,Knife,ActorBody,PopulationAgent;
            public Session Victim,Actor;
            public S2BodyPart Part;
            public float Damage,Penetration,Cos;
            public bool Mutant,BareHands;
            public bool IsMelee=>BareHands||Knife!=Guid.Empty;
            public bool InterruptsVictim, DamageRevisionRecorded;
            public byte[] Receipt;
            public long EventUnix;
            public List<Guid> ReputationGroups=new List<Guid>();
            public double RetryAt,AcceptedAt;public int Failures;
        }
        readonly List<CombatHit> combatHits=new List<CombatHit>();
        readonly HashSet<Guid> combatRunning=new HashSet<Guid>();
        readonly Dictionary<Session,double> knifeCooldowns=new Dictionary<Session,double>();
        const int MaximumCombatHits=1024,MaximumVictimHits=64;
        public bool CombatPersistenceFailed {get;private set;}
        bool HasQueuedCombat(Session s)=>combatHits.Any(h=>h.Victim==s||h.Actor==s);
        static byte[] CombatReceipt(CombatHit h)
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){w.Write("S2_COMBAT_V1");w.Write(h.SourceOperation.ToByteArray());w.Write(h.Shooter.ToByteArray());w.Write((h.Victim?.Character??Guid.Empty).ToByteArray());w.Write(h.VictimBody.ToByteArray());w.Write(h.ActorBody.ToByteArray());w.Write(h.Knife.ToByteArray());w.Write((byte)h.Part);w.Write(h.Damage);w.Write(h.Penetration);w.Write(h.Cos);w.Write(h.Mutant);if(h.PopulationAgent!=Guid.Empty){w.Write("S4_POPULATION_TARGET_1");w.Write(h.PopulationAgent.ToByteArray());}if(h.BareHands)w.Write("S5_FISTS_V1");w.Flush();return stream.ToArray();}
        }
        void EnqueueCombat(CombatHit hit)
        {
            if(hit.IsMelee)hit.AcceptedAt=Time.realtimeSinceStartupAsDouble;
            if(hit.EventUnix==0)hit.EventUnix=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if(hit.Victim!=null&&s3Realm!=null){var group=S3SocietyRules.Membership(s3Realm.Society,hit.Victim.Character);if(group!=null&&group.Kind==S3SocietyKind.Faction)hit.ReputationGroups.Add(group.Id);}
            hit.Receipt=CombatReceipt(hit);var old=combatHits.FirstOrDefault(h=>h.Operation==hit.Operation);
            if(old!=null){if(!old.Receipt.SequenceEqual(hit.Receipt))throw new InvalidOperationException("S2_COMBAT_OPERATION_BINDING");return;}
            if(combatHits.Count>=MaximumCombatHits||combatHits.Count(h=>h.Victim==hit.Victim)>=MaximumVictimHits)throw new InvalidOperationException("S2_COMBAT_QUEUE_FULL");combatHits.Add(hit);
        }
        bool Vulnerable(Session victim)
        {return victim.State!=null&&victim.Player!=null&&(!victim.Closing||victim.Detached&&Time.realtimeSinceStartupAsDouble<victim.VulnerableUntil);}
        bool HandlePlayerImpact(Round round,RaycastHit hit,Vector3 direction,float energy)
        {
            if(HandleS4VehicleRiderImpact(round,hit,direction,energy))return true;
            var player=hit.collider==null?null:hit.collider.GetComponentInParent<S1Player>();if(player==null)return false;
            var victim=sessions.Values.FirstOrDefault(s=>s.Player==player);
            if(victim==null||S4WorldEnabled&&round.Space!=S4CharacterSpace(victim.Character)||!Vulnerable(victim)||victim.State.Vitals.Life==S2LifeState.Dead||round.Shooter!=victim.Character&&(round.ShooterProtectedAtAttack||S4PlayerProtected(victim.Player.transform.position,S4CharacterSpace(victim.Character))))return true;
            if(round.Operation==Guid.Empty||round.Shooter==Guid.Empty||!float.IsFinite(energy)||energy<=0||energy>4||!float.IsFinite(direction.sqrMagnitude))throw new InvalidOperationException("S2_COMBAT_ROUND_INVARIANT");
            var body=hit.collider.GetComponentInParent<CharacterController>()??player.GetComponent<CharacterController>();float height=body!=null?body.height:1.8f;
            var part=HitPart(player,hit.point,height);
            if(S5HistoricalPlayerPart(round,hit,victim,out var historicalPart,out bool protectedAtQuery))
            {if(round.Shooter!=victim.Character&&protectedAtQuery)return true;part=historicalPart;}
            var shooter=sessions.Values.FirstOrDefault(s=>s.Character==round.Shooter);
            EnqueueCombat(new CombatHit{Operation=S1InventoryCatalog.DeterministicId(round.Operation,"damage:"+victim.State.BodyId.ToString("D")),SourceOperation=round.Operation,Shooter=round.Shooter,Actor=shooter,ActorBody=round.ShooterBody,Victim=victim,VictimBody=victim.State.BodyId,Part=part,Damage=Mathf.Min(500,round.Profile.Damage*energy),Penetration=round.Profile.Penetration*energy,Cos=Mathf.Clamp01(Mathf.Abs(Vector3.Dot(-direction.normalized,hit.normal)))});return true;
        }
        static S2BodyPart HitPart(S1Player player,Vector3 point,float height)
        {
            return HitLocalPart(player.transform.InverseTransformPoint(point),height);
        }
        static S2BodyPart HitLocalPart(Vector3 local,float height)
        {
            float fraction=Mathf.Clamp01(local.y/Mathf.Max(.5f,height));bool left=local.x<0;
            if(fraction>.84f)return S2BodyPart.Head;if(fraction<.42f)return left?S2BodyPart.LeftLeg:S2BodyPart.RightLeg;if(Mathf.Abs(local.x)>.24f)return left?S2BodyPart.LeftArm:S2BodyPart.RightArm;return fraction>.62f?S2BodyPart.Chest:S2BodyPart.Abdomen;
        }
        void QueueMelee(Session actor,Guid operation)
        {
            double now=Time.realtimeSinceStartupAsDouble;if(actor==null||actor.Busy||actor.Closing||actor.Player==null||operation==Guid.Empty||!actor.Player.Avatar.HasServerAuthority()||!CurrentS3Admission(actor)||actor.State.Vitals.Life!=S2LifeState.Conscious||actor.State.Vitals.Sleeping||actor.SurvivalJob!=null||actor.Pending!=null||HasQueuedCombat(actor))return;
            bool bareHands=actor.State.HandsId==Guid.Empty;
            var knife=actor.State.Items.FirstOrDefault(i=>i.Id==actor.State.HandsId&&i.Template==S1ItemTemplate.Knife&&i.H>0);
            if(!bareHands&&knife==null){Say(actor,"Освободите руки или возьмите исправный нож");AckS3UiAction(actor,operation,S2Action.Melee,true);return;}
            if(bareHands&&actor.Detector){Say(actor,"Уберите детектор перед ударом");AckS3UiAction(actor,operation,S2Action.Melee,true);return;}
            if(bareHands&&actor.State.Vitals.Stamina<S2CombatCatalog.FistStamina){Say(actor,"Недостаточно выносливости для удара");AckS3UiAction(actor,operation,S2Action.Melee,true);return;}
            if(knifeCooldowns.TryGetValue(actor,out var due)&&now<due)return;knifeCooldowns[actor]=now+(bareHands?S2CombatCatalog.FistCooldown:S2CombatCatalog.KnifeCooldown);
            PublishS5FistAttempt(actor,operation,bareHands);
            Vector3 origin=actor.Player.Avatar.ServerEyePosition,forward=Quaternion.Euler(0,actor.Player.Avatar.Yaw.Value,0)*Vector3.forward;Session selected=null;float nearest=bareHands?S2CombatCatalog.FistRange:S2CombatCatalog.KnifeRange;Vector3 targetPoint=Vector3.zero;
            foreach(var candidate in sessions.Values)
            {
                if(S4PlayerProtected(actor.Player.transform.position,S4CharacterSpace(actor.Character))||S4PlayerProtected(candidate.Player==null?Vector3.positiveInfinity:candidate.Player.transform.position,S4CharacterSpace(candidate.Character))||candidate==actor||S4WorldEnabled&&S4CharacterSpace(actor.Character)!=S4CharacterSpace(candidate.Character)||!Vulnerable(candidate)||candidate.State.Vitals.Life==S2LifeState.Dead)continue;
                var controller=candidate.Player.GetComponent<CharacterController>();Vector3 point=candidate.Player.transform.position+Vector3.up*(controller!=null?controller.height*.55f:.9f);float d=Vector3.Distance(origin,point);Vector3 flat=point-origin;flat.y=0;
                if(d>nearest||flat.sqrMagnitude<.001f||Vector3.Dot(forward,flat.normalized)<.65f||!KnifeLine(origin,point,candidate.Player,S4CharacterSpace(actor.Character)))continue;nearest=d;selected=candidate;targetPoint=point;
            }
            if(S4WorldEnabled&&TryS4PopulationMelee(actor,operation,origin,forward,nearest,bareHands))return;
            Vector3 mutantPoint=mutantPosition+Vector3.up*.65f,mutantDelta=mutantPoint-origin;Vector3 mutantFlat=mutantDelta;mutantFlat.y=0;
            bool mutant=!S4WorldEnabled&&mutantHealth>0&&mutantDelta.magnitude<nearest&&mutantFlat.sqrMagnitude>.001f&&Vector3.Dot(forward,mutantFlat.normalized)>=.65f&&KnifeLine(origin,mutantPoint,null,S4InterestIndex.Surface);
            if(selected==null&&!mutant){Say(actor,bareHands?"Кулаки: цель вне досягаемости":"Нож: цель вне досягаемости");AckS3UiAction(actor,operation,S2Action.Melee,true);return;}
            EnqueueCombat(new CombatHit{Operation=S1InventoryCatalog.DeterministicId(operation,"knife-impact"),SourceOperation=operation,Shooter=actor.Character,Actor=actor,ActorBody=actor.State.BodyId,Knife=knife?.Id??Guid.Empty,BareHands=bareHands,Victim=mutant?null:selected,VictimBody=mutant?Guid.Empty:selected.State.BodyId,Mutant=mutant,Part=mutant?S2BodyPart.Chest:HitPart(selected.Player,targetPoint,selected.Player.GetComponent<CharacterController>()?.height??1.8f),Damage=bareHands?S2CombatCatalog.FistDamage:S2CombatCatalog.KnifeDamage,Cos=1});
        }
        bool KnifeLine(Vector3 origin,Vector3 target,S1Player expected,string space)
        {
            if(!S4PhysicsQuery.Linecast(S4PhysicsScene(space),origin,target,out var hit,Physics.DefaultRaycastLayers))return true;
            var player=hit.collider.GetComponentInParent<S1Player>();if(expected!=null)return player==expected;return player==null&&Vector3.Distance(hit.point,target)<.7f;
        }
        void StepCombatDamage()
        {
            foreach(var hit in combatHits.ToArray())
            {
                if(Time.realtimeSinceStartupAsDouble<hit.RetryAt||combatRunning.Contains(hit.Operation)||hit.Victim!=null&&hit.Victim.Busy||hit.Actor!=null&&hit.Actor.Busy)continue;
                // Одна очередь на жертву: не переставлять принятые попадания.
                if(combatHits.TakeWhile(h=>h!=hit).Any(h=>h.Victim!=null&&(h.Victim==hit.Victim||h.Victim==hit.Actor)||h.Actor!=null&&(h.Actor==hit.Victim||h.Actor==hit.Actor)))continue;
                if(combatRunning.Count>=8)return;combatRunning.Add(hit.Operation);if(hit.Victim!=null)hit.Victim.Busy=true;if(hit.Actor!=null)hit.Actor.Busy=true;_ = ApplyCombatHit(hit);
            }
            foreach(var session in knifeCooldowns.Keys.Where(s=>!sessions.Values.Contains(s)).ToArray()){knifeCooldowns.Remove(session);s5MeleeVisualOperations.Remove(session);}
        }
        async Task ApplyCombatHit(CombatHit hit)
        {
            bool completed=false;
            try
            {
                if(hit.PopulationAgent!=Guid.Empty){completed=await ApplyS4PopulationHit(hit);return;}
                var old=await store.LoadOperationAsync(worldId,hit.Operation,lifetime.Token);Guid owner=hit.Victim!=null&&!hit.IsMelee?hit.Victim.Character:hit.Actor.Character;
                if(old!=null){if(old.CharacterId!=owner||!old.Result.SequenceEqual(hit.Receipt))throw new InvalidOperationException("S2_COMBAT_OPERATION_BINDING");await ReloadCombatParticipants(hit,owner);RecordCombatInjury(hit);AckS5MeleeImpact(hit,false);completed=true;return;}
                if(hit.IsMelee&&!S5MeleeTargetValid(hit)){AckS5MeleeImpact(hit,true);completed=true;return;}
                if(hit.IsMelee&&(hit.Actor==null||hit.Actor.Player==null||!CurrentS3Admission(hit.Actor)||hit.Actor.State.BodyId!=hit.ActorBody||
                    hit.Actor.State.Vitals.Life!=S2LifeState.Conscious||hit.Actor.State.Vitals.Sleeping||hit.Actor.State.HandsId!=hit.Knife||
                    hit.BareHands&&hit.Actor.State.Vitals.Stamina<S2CombatCatalog.FistStamina))
                {AckS5MeleeImpact(hit,true);completed=true;return;}
                var entities=new List<EntityWrite>();ExpeditionState victimNext=null,actorNext=null;S2Corpse corpse=null;string message="";float actualDamage=0;bool killed=false;
                if(hit.Victim!=null)
                {
                    if(hit.Victim.State.BodyId!=hit.VictimBody||hit.Victim.State.Vitals.Life==S2LifeState.Dead){AckS5MeleeImpact(hit,true);completed=true;return;}
                    var current=hit.Victim.State.Copy();Capture(hit.Victim,current);
                    victimNext=hit.BareHands?S2Rules.ProposeFistHit(current,hit.Part,out message):hit.Knife==Guid.Empty?S2Rules.ProposeBallisticHit(current,hit.Part,hit.Damage,hit.Penetration,hit.Cos,out message):S2Rules.ProposeKnifeHit(current,hit.Part,out message);
                    hit.InterruptsVictim=HasExternalInjury(current,victimNext);
                    actualDamage=Math.Max(0,current.Vitals.Parts.Sum()-victimNext.Vitals.Parts.Sum());killed=current.Vitals.Life!=S2LifeState.Dead&&victimNext.Vitals.Life==S2LifeState.Dead;
                    if(actualDamage>0)MarkS3Combat(victimNext,hit.EventUnix);
                    if(victimNext.Vitals.Life==S2LifeState.Dead){var death=S2LifeRules.ProposeDeath(victimNext,hit.Operation,S1InventoryCatalog.DeterministicId(hit.Operation,"corpse"),DateTimeOffset.UtcNow);victimNext=death.Character;corpse=death.Corpse;entities.Add(new EntityWrite(corpse.Id,"corpse",0,S2Corpse.Format,corpse.Encode(),false,DateTimeOffset.FromUnixTimeSeconds(corpse.ExpiresUnixSeconds)));message="Персонаж погиб; вещи остались на теле";}
                }
                if(hit.Actor!=null)
                {
                    if(hit.Actor.State.BodyId!=hit.ActorBody||hit.Actor.State.Vitals.Life==S2LifeState.Dead)
                    {if(hit.IsMelee){completed=true;return;}} // Принятая пуля не исчезает после смерти/смены тела стрелка.
                    else{actorNext=hit.Actor==hit.Victim?victimNext:hit.BareHands?S2Rules.ProposeFistCost(hit.Actor.State):hit.Knife==Guid.Empty?hit.Actor.State.Copy():S2Rules.ProposeWeaponWear(hit.Actor.State,hit.Knife);Capture(hit.Actor,actorNext);}
                }
                float mutantAfter=mutantHealth;
                if(hit.Mutant){var record=await store.ReadEntityAsync(worldId,CombatMutantId,lifetime.Token);float hp=record==null?mutantHealth:ReadMutantHealth(record.Payload);mutantAfter=Mathf.Max(0,hp-hit.Damage);actualDamage=hp-mutantAfter;killed=hp>0&&mutantAfter==0;entities.Add(new EntityWrite(CombatMutantId,"combat-mutant",record?.Version??0,1,BitConverter.GetBytes(mutantAfter)));}
                var events=new List<S3AuthoritativeEvent>();
                if(actorNext!=null&&actualDamage>0&&hit.Actor!=hit.Victim){
                    MarkS3Combat(actorNext,hit.EventUnix);actorNext.AwardGeneralXp(5);actorNext.AddSkillXp(S3Skill.Weapons,5);
                    var evt=ResultEvent(hit.Operation,actorNext,S3ProgressEventKind.Combat,S3Skill.Weapons,Math.Max(1,(int)Math.Ceiling(actualDamage)),hit.Mutant?"mutant-damage":"player-damage");
                    evt.Unix=hit.EventUnix;evt.TargetCharacter=hit.Victim?.Character??Guid.Empty;evt.DamageMilliHp=(long)Math.Round(actualDamage*1000d,MidpointRounding.AwayFromZero);evt.Killed=killed;evt.Hostile=!hit.Mutant;evt.ReputationGroupIds=new List<Guid>(hit.ReputationGroups);events.Add(evt);
                }
                var posts=new Dictionary<Guid,ExpeditionState>();var writes=new List<CharacterWrite>();
                if(victimNext!=null){posts[hit.Victim.Character]=victimNext;writes.Add(new CharacterWrite(hit.Victim.Character,hit.Victim.Version,ExpeditionState.Format,victimNext.Encode()));}
                if(actorNext!=null&&hit.Actor!=hit.Victim){posts[hit.Actor.Character]=actorNext;writes.Add(new CharacterWrite(hit.Actor.Character,hit.Actor.Version,ExpeditionState.Format,actorNext.Encode()));}
                var interrupted=hit.InterruptsVictim?hit.Victim?.SurvivalJob:null;
                var result=await CommitS3EventsAsync(new WorldTransaction(worldId,owner,hit.Operation,writes,entities,hit.Receipt),posts,events,null,
                    interrupted!=null&&interrupted.BunkerId!=Guid.Empty?(Action<S3Realm>)(r=>EditS3JobReservation(r,interrupted,false)):null,
                    hit.IsMelee?(Func<bool>)(()=>S5MeleeTargetValid(hit)):null);
                RecordCombatInjury(hit);
                if(victimNext!=null){AcceptSurvivor(hit.Victim,result.Characters[hit.Victim.Character],result.Versions[hit.Victim.Character],message);}
                if(actorNext!=null&&hit.Actor!=hit.Victim)AcceptSurvivor(hit.Actor,result.Characters[hit.Actor.Character],result.Versions[hit.Actor.Character],hit.BareHands?"Кулаки: попадание":hit.Knife==Guid.Empty?"Попадание сохранено":"Нож: попадание");
                if(corpse!=null){var record=await store.ReadEntityAsync(worldId,corpse.Id,lifetime.Token);corpses[record.EntityId]=record;}
                if(hit.Mutant){mutantHealth=mutantAfter;BroadcastMutant();}AckS5MeleeImpact(hit,false);completed=true;
            }
            catch(InvalidOperationException exception)when(exception.Message=="S2_COMBAT_OPERATION_BINDING"){completed=true;AckS5MeleeImpact(hit,true);if(hit.Actor!=null)Say(hit.Actor,"Операция уже использована для другого удара");Debug.LogWarning("S2_COMBAT_OPERATION_REJECTED");}
            catch(S3CommittedRecoveryRequired exception){completed=true;Debug.LogError("S2_COMBAT_COMMITTED_RECOVERY_REQUIRED "+exception.Operation.ToString("D"));}
            catch(Exception exception){hit.Failures++;hit.RetryAt=Time.realtimeSinceStartupAsDouble+Math.Min(2,hit.Failures*.25);if(hit.Failures>=5)CombatPersistenceFailed=true;Debug.LogError("S2_COMBAT_COMMIT_PENDING "+exception.GetType().Name);}
            finally{if(!s3AcknowledgementQuarantined){if(hit.Victim!=null)hit.Victim.Busy=false;if(hit.Actor!=null)hit.Actor.Busy=false;}combatRunning.Remove(hit.Operation);if(completed)combatHits.Remove(hit);}
        }
        void RecordCombatInjury(CombatHit hit)
        {
            // При неопределённом commit очередь повторяется тем же объектом/operation;
            // replay до подготовки новой травмы не должен отменять новое действие.
            if(hit.Victim==null || !hit.InterruptsVictim || hit.DamageRevisionRecorded)return;
            hit.Victim.ExternalDamageRevision++;hit.DamageRevisionRecorded=true;
            CancelExpeditionPending(hit.Victim,"Действие прервано ранением");
            // SurvivalJob отменяет StepSurvival; damage proposal уже снимает craft в том же commit.
        }
        Guid CombatMutantId=>S1InventoryCatalog.DeterministicId(worldId,"s2-combat-mutant");
        static float ReadMutantHealth(byte[] payload){if(payload==null||payload.Length!=4)throw new InvalidDataException("S2_MUTANT_STATE");float value=BitConverter.ToSingle(payload,0);if(!float.IsFinite(value)||value<0||value>90)throw new InvalidDataException("S2_MUTANT_HEALTH");return value;}
        async Task RestoreCombatWorld(){var record=await store.ReadEntityAsync(worldId,CombatMutantId,lifetime.Token);if(record!=null){mutantHealth=ReadMutantHealth(record.Payload);BroadcastMutant();}}
        void HandleMutantImpact(Round round,float energy)
        {
            if(!float.IsFinite(energy)||energy<=0||energy>4||round.Operation==Guid.Empty)throw new InvalidOperationException("S2_COMBAT_ROUND_INVARIANT");var actor=sessions.Values.FirstOrDefault(s=>s.Character==round.Shooter);if(actor==null)throw new InvalidOperationException("S2_COMBAT_SHOOTER_MISSING");
            EnqueueCombat(new CombatHit{Operation=S1InventoryCatalog.DeterministicId(round.Operation,"mutant-impact"),SourceOperation=round.Operation,Shooter=round.Shooter,Actor=actor,ActorBody=actor.State.BodyId,Mutant=true,Part=S2BodyPart.Chest,Damage=Mathf.Min(500,round.Profile.Damage*energy),Cos=1});
        }
        async Task ReloadCombatParticipants(CombatHit hit,Guid owner)
        {
            var restored=await ReadbackS3AcknowledgedCharacters(hit.Operation,owner,hit.Receipt,null,new[]{hit.Actor,hit.Victim});
            try
            {
                foreach(var live in restored.Online)
                {
                    AcceptSurvivor(live,restored.Characters[live.Character],restored.Versions[live.Character],"Попадание уже сохранено");
                    if(live.State.Death!=null&&live.State.Death.OperationId==hit.Operation){var corpse=await store.ReadEntityAsync(worldId,live.State.Death.CorpseId,lifetime.Token);if(corpse!=null)corpses[corpse.EntityId]=corpse;}
                }
                if(hit.Mutant){var record=await store.ReadEntityAsync(worldId,CombatMutantId,lifetime.Token);if(record!=null){mutantHealth=ReadMutantHealth(record.Payload);BroadcastMutant();}}
            }
            catch(Exception error){QuarantineS3Acknowledgement(hit.Operation,error);throw new S3CommittedRecoveryRequired(hit.Operation,true,error);}
        }
        bool HandleWorldImpact(Round round,RaycastHit hit,Vector3 direction,float energy)
        {
            var captured=CaptureS4BallisticImpact(round,hit,direction,energy,false);
            bool continues=HandleWorldMaterialImpact(round,hit,direction,energy);
            RecordS4BallisticImpact(round,captured,continues?S4BulletJoules(round):0);
            return continues;
        }
        bool HandleWorldMaterialImpact(Round round,RaycastHit hit,Vector3 direction,float energy)
        {
            var surface=hit.collider==null?null:hit.collider.GetComponentInParent<S2BallisticSurface>();if(surface==null||!Enum.IsDefined(typeof(S2SurfaceKind),surface.Kind)||!float.IsFinite(surface.ThicknessMetres)||surface.ThicknessMetres<=0||surface.ThicknessMetres>2||!float.IsFinite(energy)||energy<=0||energy>4||!float.IsFinite(direction.sqrMagnitude)||direction.sqrMagnitude<.9f||direction.sqrMagnitude>1.1f)return false;
            float cos=Mathf.Clamp01(Mathf.Abs(Vector3.Dot(-direction.normalized,hit.normal)));if(cos<surface.RicochetCosine){round.Position=hit.point+hit.normal*.03f;round.Velocity=Vector3.Reflect(round.Velocity,hit.normal)*.65f;return round.Velocity.sqrMagnitude>100;}
            if(!hit.collider.Raycast(new Ray(hit.point+direction*2,-direction),out var exit,2.02f))return false;
            float actual=Vector3.Dot(exit.point-hit.point,direction);if(actual<=.001f||actual>2)return false;
            if(S4ProjectileObstacle(round,hit.point+direction*.005f,direction,actual-.005f,hit.collider))return false;
            float thickness=Mathf.Max(actual,Mathf.Clamp(surface.ThicknessMetres,.001f,2)/Mathf.Max(cos,.25f));float resistance=surface.ResistancePerMetre*thickness;float penetration=round.Profile.Penetration*energy;if(penetration<=resistance)return false;
            float remaining=Mathf.Clamp01(1-resistance/penetration);round.Velocity*=Mathf.Sqrt(remaining);round.Position=exit.point+direction*.02f;return true;
        }
    }
}
