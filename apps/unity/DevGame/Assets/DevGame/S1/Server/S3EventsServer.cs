using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DevGame.World.Server;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        sealed class S3EventCommitResult
        {
            public bool Replayed;
            public bool Acknowledged;public Guid Operation;public Session[] Online=Array.Empty<Session>();
            // false для найденного до обработки receipt; true после подтверждённой отправки нашего request.
            // Replayed отдельно описывает способ получения сохранённого состояния, а не запуск runtime эффекта.
            public bool CommitAttempted;
            public Dictionary<Guid,ExpeditionState> Characters=new Dictionary<Guid,ExpeditionState>();
            public Dictionary<Guid,long> Versions=new Dictionary<Guid,long>();
            public Dictionary<Guid,long> EntityVersions=new Dictionary<Guid,long>();
        }

        // Вызывающий владеет Busy всех online участников. Предложение и результат передаются явно:
        // последующий Accept не может заменить начисленный XP прежним локальным next.
        async Task<S3EventCommitResult> CommitS3EventsAsync(WorldTransaction raw,
            IDictionary<Guid,ExpeditionState> poststates,IList<S3AuthoritativeEvent> events,
            IDictionary<Guid,ExpeditionState> consumedBefore=null,Action<S3Realm> edit=null,Func<bool> preDispatchGuard=null)
        {
            var acknowledgementScope=CaptureS3AcknowledgementScope(raw.Characters.Select(c=>c.CharacterId));
            long timingWait=S3TimingBegin();var timingLaneWait=s3Lane.WaitAsync(lifetime.Token);S3TimingWaiting(timingLaneWait);await timingLaneWait;S3TimingEnd(S3TimingPart.EventsWait,timingWait);
            long timingHold=S3TimingBegin();S3TimingOwn(S3TimingPart.EventsHold,timingHold);
            S3Work work=null;
            try{
                if(!s3Ready||s3Realm==null)throw new InvalidOperationException("S3_EVENT_WORLD_NOT_READY");
                var prior=await store.LoadWorldOperationAsync(worldId,raw.OperationId,lifetime.Token);
                if(prior!=null){if(prior.ActorCharacterId!=raw.ActorCharacterId||!prior.Result.SequenceEqual(raw.Result))throw new InvalidOperationException("S3_EVENT_OPERATION_BINDING");return await ReloadS3EventCommit(prior.Characters.Select(c=>c.Id),prior,raw.OperationId,acknowledgementScope);}
                var prepared=await PrepareS3EventCommit(raw,poststates,events,consumedBefore,edit);
                work=prepared.Work;var request=prepared.Request;
                // Последняя проверка только перед первой отправкой. После неё immutable request
                // принадлежит durable retry: revoke/disconnect не отменяет неизвестный/принятый исход.
                if(preDispatchGuard!=null&&!preDispatchGuard())throw new InvalidOperationException("Сессия завершена до принятия действия");
                var acknowledgement=PrepareS3Acknowledgement(request,work,acknowledgementScope.Concat(CaptureS3AcknowledgementScope(request.Characters.Select(c=>c.CharacterId))).GroupBy(s=>s.Session).Select(g=>g.First()).ToArray());
                var committed=await CommitWorldDurableAsync(request,lifetime.Token);
                work.S4MenuDurableAcknowledged=true;work.S4MenuDurableResult=committed;
                // prior==null, Busy и s3Lane удерживаются. Store проверил точный fingerprint;
                // receipt содержит все written character/entity versions и при replay. States декодированы
                // из sealed request, а не mutable work read-cache; дополнительного read/await здесь нет.
                var accepted=AdoptS3Acknowledgement(acknowledgement,committed);
                try{if(s4WorldEditQuarantined)throw new InvalidOperationException("S3_ACK_WORLD_RECOVERY_REQUIRED");FaultS3AcknowledgedPublication(raw.OperationId,committed.Replayed,"event",accepted);CompleteS4VehicleCommit(work);CompleteS4TerritoryCommit(work);}
                catch(Exception error){QuarantineS3Acknowledgement(raw.OperationId,error);throw new S3CommittedRecoveryRequired(raw.OperationId,committed.Replayed,error);}
                return accepted;
            }finally{
                try{if(!s3AcknowledgementQuarantined)AbortS4VehicleWork(work);}
                catch(Exception error) when(work?.S4MenuDurableAcknowledged==true)
                {QuarantineS3Acknowledgement(raw.OperationId,error);throw new S3CommittedRecoveryRequired(raw.OperationId,work.S4MenuDurableResult?.Replayed??false,error);}
                finally{S3TimingRelease(S3TimingPart.EventsHold,timingHold);s3Lane.Release();}
            }
        }

        sealed class S3PreparedEventCommit
        {
            public S3Work Work;
            public WorldTransaction Request;
        }
        // Только под s3Lane. Отделение подготовки позволяет сохранить ТОЧНЫЙ request до первой
        // отправки; baseline/versions — частная виртуальная цепочка, никогда не публикуемая в s3Realm.
        async Task<S3PreparedEventCommit> PrepareS3EventCommit(WorldTransaction raw,
            IDictionary<Guid,ExpeditionState> poststates,IList<S3AuthoritativeEvent> events,
            IDictionary<Guid,ExpeditionState> consumedBefore=null,Action<S3Realm> edit=null,
            S3Realm baseline=null,IDictionary<string,long> versions=null,long? fixedUnix=null,
            CancellationToken? preparationToken=null,ISet<Guid> stagedEventClaims=null)
        {
            baseline=baseline??s3Realm;versions=versions??s3Versions;
            S3Work work=null;
            try
            {
                work=new S3Work{Actor=raw.ActorCharacterId,Operation=raw.OperationId,Now=fixedUnix??DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Realm=baseline.Copy(),Characters=poststates.ToDictionary(p=>p.Key,p=>p.Value.Copy())};
                StageS4WorldRaw(work,raw);
                StageS4TerritoryBoundary(work);
                edit?.Invoke(work.Realm);
                if(consumedBefore!=null){
                    foreach(var pair in consumedBefore){
                        if(!work.Characters.ContainsKey(pair.Key))throw new InvalidOperationException("S3_EVENT_CONSUMER_MISSING");
                        foreach(var item in pair.Value.Items){
                            int remaining=work.Characters.Values.SelectMany(c=>c.Items).Where(i=>i.Id==item.Id).Sum(i=>i.Quantity);
                            int used=item.Quantity-remaining;if(used<=0)continue;
                            ApplyProgress(work,S3ProgressRules.ConsumeItemProvenance(work.Realm.Progress,work.Characters,pair.Key,
                                S1InventoryCatalog.DeterministicId(raw.OperationId,"consume:"+item.Id),work.Now,item.Id,used,ProgressAccess(work.Realm,pair.Key,work.Characters),ProgressSettings(work.Realm)));
                        }
                    }
                }
                foreach(var e in events??Array.Empty<S3AuthoritativeEvent>()){
                    if(e.Unix==0)e.Unix=work.Now;
                    await VerifyS3EventUnclaimedAsync(e.Id,baseline,preparationToken);AddS3EventReceipt(work,e);
                    StageS4TerritoryEvents(work,new[]{e});
                    ApplyProgress(work,S3ProgressRules.ApplyEvent(work.Realm.Progress,work.Characters,e.Actor,
                        S1InventoryCatalog.DeterministicId(raw.OperationId,"event:"+e.Id),work.Now,e,ProgressAccess(work.Realm,e.Actor,work.Characters),ProgressSettings(work.Realm)));
                }
                raw=PrepareS4VehicleEventCommit(work,raw);
                await PrepareS3History(work,raw.Entities.Count,baseline,preparationToken,stagedEventClaims);
                var writes=raw.Characters.Select(c=>new CharacterWrite(c.CharacterId,c.ExpectedVersion,ExpeditionState.Format,work.Characters[c.CharacterId].Encode())).ToArray();
                var entities=raw.Entities.ToList();var before=baseline.Documents();var after=work.Realm.Documents();
                for(int i=0;i<S3DocumentNames.Length;i++)if((i==0&&s3WeaponCatalogPending)||versions[S3DocumentNames[i]]==0||S3Json(before[i])!=S3Json(after[i]))
                    if(!entities.Any(e=>e.EntityId==S3Entity(S3DocumentNames[i])))entities.Add(new EntityWrite(S3Entity(S3DocumentNames[i]),"s3-"+S3DocumentNames[i],versions[S3DocumentNames[i]],1,S3Bytes(after[i])));
                entities.AddRange(work.AdditionalEntities);
                // Один неизменяемый request на все неопределённые повторы durable helper.
                var request=PrepareCorpseScopes(new WorldTransaction(raw.ServerId,raw.ActorCharacterId,raw.OperationId,writes,entities,raw.Result,raw.OptionalResourceMutation,raw.OptionalIdentityWrite),baseline.Storage,work.Characters);
                return new S3PreparedEventCommit{Work=work,Request=request};
            }
            catch
            {
                AbortS4VehicleWork(work);
                if(work!=null)foreach(var reservation in work.Reservations)if(reservation!=null)
                {foreach(var collider in reservation.GetComponents<Collider>())collider.enabled=false;Destroy(reservation);}
                throw;
            }
        }

        async Task<S3EventCommitResult> ReloadS3EventCommit(IEnumerable<Guid> characters,WorldTransactionResult acknowledged=null,Guid operation=default,S3AcknowledgementScope[] retained=null)
        {
            var ids=(acknowledged==null?characters:acknowledged.Characters.Select(v=>v.Id)).Distinct().ToArray();
            var scope=(retained??Array.Empty<S3AcknowledgementScope>()).Concat(CaptureS3AcknowledgementScope(ids)).GroupBy(s=>s.Session).Select(g=>g.First()).ToArray();
            try
            {
                if(ids.Length==0||acknowledged!=null&&(acknowledged.Characters.Count!=ids.Length||acknowledged.Characters.Any(v=>v.Version<=0)))throw new InvalidDataException("S3_ACK_REPLAY_WRITE_SET");
                var records=new List<WorldEntityRecord>();foreach(var name in S3DocumentNames)records.Add(await store.ReadEntityAsync(worldId,S3Entity(name),lifetime.Token));
                var result=new S3EventCommitResult{Replayed=true,Acknowledged=true,Operation=operation,EntityVersions=acknowledged?.Entities.ToDictionary(v=>v.Id,v=>v.Version)??new Dictionary<Guid,long>()};
                foreach(var id in ids)
                {
                    var saved=await store.LoadAsync(worldId,id,lifetime.Token);
                    if(saved==null||saved.Version<=0||acknowledged!=null&&saved.Version<acknowledged.Characters.Single(v=>v.Id==id).Version)throw new InvalidDataException("S3_EVENT_REPLAY_CHARACTER_MISSING_OR_OLDER");
                    result.Characters[id]=ExpeditionState.Decode(saved.State);result.Versions[id]=saved.Version;
                }
                var realm=CreateS3Realm(records,DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                var versions=S3DocumentNames.Select((name,i)=>new {name,version=records[i]?.Version??0}).ToDictionary(v=>v.name,v=>v.version);
                if(acknowledged!=null)foreach(var name in S3DocumentNames){var prior=acknowledged.Entities.FirstOrDefault(v=>v.Id==S3Entity(name));if(prior!=null&&versions[name]<prior.Version)throw new InvalidDataException("S3_ACK_REPLAY_DOCUMENT_OLDER");}
                if(S4WorldEnabled&&realm.Zone!=null)foreach(var state in result.Characters.Values)S4ZoneArtifactRules.Bind(state,realm.Zone.LiveSettings);
                PublishS3AcknowledgedState(operation,result,realm,versions,scope);
                try
                {
                    if(s4WorldEditQuarantined)throw new InvalidOperationException("S3_ACK_WORLD_RECOVERY_REQUIRED");
                    CompleteS4VehicleReload(result.Characters);PresentS3Geometry(s3Realm);
                    foreach(var live in result.Online)
                    {
                        bool moved=live.Acknowledged.Moved;bool changed=BindS4CommittedSpace(live);var next=result.Characters[live.Character];
                        AcceptSurvivor(live,next,result.Versions[live.Character],live.Player?.Message.Value.ToString()??"");
                        if(live.Player!=null&&(moved||changed))live.Player.Avatar.SetServerState(new Vector3(next.X,next.Y,next.Z),next.Health);
                    }
                }
                catch(Exception error){QuarantineS3Acknowledgement(operation,error);throw new S3CommittedRecoveryRequired(operation,true,error);}
                return result;
            }
            catch(S3CommittedRecoveryRequired){throw;}
            catch(Exception error){QuarantineS3Acknowledgement(operation,error);throw new S3CommittedRecoveryRequired(operation,true,error);}
        }

        static void MarkS3Combat(ExpeditionState state,long now)
        {state.CombatUntilUnixSeconds=Math.Max(state.CombatUntilUnixSeconds,checked(now+120));}

        S3AuthoritativeEvent ResultEvent(Guid operation,ExpeditionState actor,S3ProgressEventKind kind,S3Skill skill,int quantity,string action)
        {return new S3AuthoritativeEvent{Id=S1InventoryCatalog.DeterministicId(operation,"s3-result"),Actor=actor.CharacterId,Kind=kind,Skill=skill,Quantity=quantity,Successful=true,Action=action,LocationId="world",AwardSimpleActionXp=false};}

        S3AuthoritativeEvent SurvivalResultEvent(ExpeditionState before,ExpeditionState after,S2ActionJob job,ExpeditionState targetBefore=null,ExpeditionState targetAfter=null)
        {
            S3AuthoritativeEvent e=null;
            if((job.Action==S2Action.CraftBandage||job.Action==S2Action.CraftMedkit)&&before.Craft!=null&&after.Craft==null){
                var item=after.Items.SingleOrDefault(i=>i.Id==job.Result);if(item!=null){e=ResultEvent(job.Operation,after,S3ProgressEventKind.Craft,S3Skill.Crafting,item.Quantity,"craft");e.ItemId=item.Id;e.ItemTemplate=item.Template;}
            }
            if(job.Action==S2Action.Repair||job.Action==S2Action.ProfessionalRepair){
                float improved=after.Items.Sum(i=>Math.Max(0,i.H-(before.Items.FirstOrDefault(b=>b.Id==i.Id)?.H??i.H)));
                if(improved>0)e=ResultEvent(job.Operation,after,S3ProgressEventKind.Repair,S3Skill.Repair,Math.Max(1,(int)Math.Ceiling(improved)),"repair");
            }
            if(job.Action==S2Action.ProcessNutrition){
                var item=after.Items.FirstOrDefault(i=>i.Id==job.Item);var old=before.Items.FirstOrDefault(i=>i.Id==job.Item);
                if(item!=null&&old!=null&&old.Contaminated&&!item.Contaminated){e=ResultEvent(job.Operation,after,S3ProgressEventKind.Craft,S3Skill.Crafting,item.Quantity,"process-nutrition");e.ItemTemplate=item.Template;}
            }
            if(job.Action==S2Action.Use||job.Action==S2Action.Aid||job.Action==S2Action.Revive||job.Action==S2Action.StationTreatment){
                var old=targetBefore??before;var next=targetAfter??after;
                bool bleeding=old.Vitals.Bleeding.Where((value,i)=>value>next.Vitals.Bleeding[i]).Any();
                bool rescue=old.Vitals.Life==S2LifeState.Unconscious&&next.Vitals.Life==S2LifeState.Conscious;
                bool useful=bleeding||rescue||next.Health>old.Health||next.Vitals.BloodMl>old.Vitals.BloodMl||next.Vitals.Shock<old.Vitals.Shock||next.Vitals.Pain<old.Vitals.Pain||
                    next.Vitals.Fractures!=old.Vitals.Fractures||next.Vitals.StabilizedFractures!=old.Vitals.StabilizedFractures||next.Vitals.OpenWounds!=old.Vitals.OpenWounds||next.Vitals.Diseases!=old.Vitals.Diseases;
                if(useful){e=ResultEvent(job.Operation,after,rescue?S3ProgressEventKind.Rescue:bleeding?S3ProgressEventKind.StopBleeding:S3ProgressEventKind.Heal,S3Skill.Medicine,Math.Max(1,(int)Math.Ceiling(Math.Max(0,next.Health-old.Health))),rescue?"rescue":bleeding?"stop-bleeding":"heal");e.HealedMilliHp=(long)Math.Round(Math.Max(0,next.Vitals.Parts.Sum()-old.Vitals.Parts.Sum())*1000d,MidpointRounding.AwayFromZero);e.TargetCharacter=next.CharacterId;var group=S3SocietyRules.Membership(s3Realm.Society,next.CharacterId);if(group!=null)e.ReputationGroupIds.Add(group.Id);}
            }
            return e;
        }

        Task<S3EventCommitResult> CommitSurvivalResult(Session s,ExpeditionState next,Guid operation,string message,S2ActionJob job,
            IEnumerable<EntityWrite> entities=null,WorldResourceMutation mutation=null,S3AuthoritativeEvent extraEvent=null)
        {
            var e=extraEvent??(job==null?null:SurvivalResultEvent(s.State,next,job));
            var chars=new Dictionary<Guid,ExpeditionState>{{s.Character,next}};
            var raw=new WorldTransaction(worldId,s.Character,operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,next.Encode())},entities??Array.Empty<EntityWrite>(),job==null?System.Text.Encoding.UTF8.GetBytes(message):SurvivalReceipt(job,message),mutation);
            var reservedJob=job??(extraEvent!=null?s.SurvivalJob:null);bool reserve=reservedJob!=null&&reservedJob.BunkerId!=Guid.Empty;
            // Передаём тот же Task: Accept вызывающего должен попасть до следующего LateUpdate drain.
            if(e!=null||reserve)return CommitS3EventsAsync(raw,chars,e==null?Array.Empty<S3AuthoritativeEvent>():new[]{e},
                e==null?null:new Dictionary<Guid,ExpeditionState>{{s.Character,s.State}},reserve?(Action<S3Realm>)(realm=>EditS3JobReservation(realm,reservedJob,job!=null&&e==null&&job.Operation==job.Request&&
                    (next.Craft?.Id==job.Request||job.Action==S2Action.ProfessionalRepair||job.Action==S2Action.ProcessNutrition))):null);
            return CommitDirect();
            async Task<S3EventCommitResult> CommitDirect()
            {
                var plan=PrepareS3Acknowledgement(raw,null,CaptureS3AcknowledgementScope(raw.Characters.Select(c=>c.CharacterId),new[]{s}));
                var result=await CommitWorldDurableAsync(raw,lifetime.Token);
                var accepted=AdoptS3Acknowledgement(plan,result);
                try{if(s4WorldEditQuarantined)throw new InvalidOperationException("S3_ACK_WORLD_RECOVERY_REQUIRED");FaultS3AcknowledgedPublication(raw.OperationId,result.Replayed,"direct",accepted);}catch(Exception error){QuarantineS3Acknowledgement(raw.OperationId,error);throw new S3CommittedRecoveryRequired(raw.OperationId,result.Replayed,error);}
                return accepted;
            }
        }

        static void EditS3JobReservation(S3Realm realm,S2ActionJob job,bool add)
        {
            var bunker=realm.Storage.Bunkers.SingleOrDefault(b=>b.Id==job.BunkerId)??throw new InvalidOperationException("S3_PRODUCTION_BUNKER_MISSING");
            if(add){
                if(bunker.Closed)throw new InvalidOperationException("Помещение закрыто для производства");
                if(!bunker.ProductionOperations.Contains(job.Request))bunker.ProductionOperations.Add(job.Request);
                if(job.Action==S2Action.ProfessionalRepair&&!bunker.RepairOperations.Contains(job.Request))bunker.RepairOperations.Add(job.Request);
            }else{bunker.ProductionOperations.Remove(job.Request);bunker.RepairOperations.Remove(job.Request);}
        }

        async Task ReleaseS3JobReservation(Session s,S2ActionJob job)
        {
            if(job==null||job.BunkerId==Guid.Empty||s3Realm==null)return;
            var room=s3Realm.Storage.Bunkers.FirstOrDefault(b=>b.Id==job.BunkerId);
            if(room==null||!room.ProductionOperations.Contains(job.Request))return;
            var next=s.State.Copy();Capture(s,next);Guid operation=S1InventoryCatalog.DeterministicId(job.Request,"s3-reservation-release");
            var raw=new WorldTransaction(worldId,s.Character,operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,next.Encode())},Array.Empty<EntityWrite>(),System.Text.Encoding.UTF8.GetBytes("S3_S2_RESERVATION_RELEASE"));
            var result=await CommitS3EventsAsync(raw,new Dictionary<Guid,ExpeditionState>{{s.Character,next}},Array.Empty<S3AuthoritativeEvent>(),null,r=>EditS3JobReservation(r,job,false));
            AcceptSurvivor(s,result.Characters[s.Character],result.Versions[s.Character],"Действие прервано; материалы сохранены");
        }

        // Startup вызывается после PrepareCharacter всех сохранений: прежние session craft уже отменены,
        // ни один session job не возобновляется автоматически. Расхода материалов и начисления XP здесь нет.
        async Task RecoverS3EventReservations()
        {
            if(!s3Realm.Storage.Bunkers.Any(b=>b.ProductionOperations.Count>0||b.RepairOperations.Count>0))return;
            var page=await store.ReadCharactersPageAsync(worldId,null,1,lifetime.Token);if(page.Count==0)throw new InvalidDataException("S3_ORPHAN_PRODUCTION_WITHOUT_CHARACTER");
            var saved=page[0];var next=ExpeditionState.Decode(saved.Snapshot.State);Guid operation=Guid.NewGuid();
            var raw=new WorldTransaction(worldId,next.CharacterId,operation,new[]{new CharacterWrite(next.CharacterId,saved.Snapshot.Version,ExpeditionState.Format,next.Encode())},Array.Empty<EntityWrite>(),System.Text.Encoding.UTF8.GetBytes("S3_S2_ORPHAN_RESERVATIONS_RELEASE"));
            await CommitS3EventsAsync(raw,new Dictionary<Guid,ExpeditionState>{{next.CharacterId,next}},Array.Empty<S3AuthoritativeEvent>(),null,r=>{
                foreach(var room in r.Storage.Bunkers){room.ProductionOperations.Clear();room.RepairOperations.Clear();}
            });
        }

        bool S3RepairTableAvailable(Session s,S2ActionJob job,bool select)
        {
            if(S2WorldLayout.WorkbenchDistance(s.Player.transform.position)<=S2RepairCatalog.StationDistance)return job.BunkerEquipment==Guid.Empty;
            if(!s3Ready||s3Realm==null)return false;
            var actor=s.State.Copy();Capture(s,actor);long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var visit=s3Realm.Storage.Visits.FirstOrDefault(v=>v.CharacterId==s.Character);if(visit==null)return false;
            var settings=StorageSettings(s3Realm,new Dictionary<Guid,ExpeditionState>{{s.Character,actor}});
            var equipment=s3Realm.Storage.Equipment.FirstOrDefault(e=>e.Kind==S3StorageEquipmentKind.RepairTable&&e.BunkerId==visit.BunkerId&&(select||e.Id==job.BunkerEquipment)&&
                Near(actor,new Vector3(e.Position.X,e.Position.Y,e.Position.Z),settings.EquipmentAccessRadius)&&S3StorageRules.ServiceAvailable(s3Realm.Society,s3Realm.Storage,e,s.Character,now,settings));
            if(equipment==null)return false;if(select){job.BunkerEquipment=equipment.Id;job.BunkerId=equipment.BunkerId;}return true;
        }
    }
}
