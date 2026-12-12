using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DevGame.World.Server;
using Newtonsoft.Json;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        // 32 recipients — размер страницы, не предел мира. Даже 32 deaths + 32 events оставляют
        // место существующим documents/history и cursor в неизменённом лимите128 entities.
        const int S4FrameBodiesPerBatch=32;
        // Общий pre-admission budget: active + admitting + retained. Consumer — WorldLifecycle.
        const int S4DurableWorldMaximumBodies=1000;
        const double S4FrameMaximumBusySeconds=10;
        bool s4FramePending,s4FrameQuarantined;
        double s4FrameBegan;
        Guid S4FrameHeadId=>S3Entity("world-frame-head");
        Guid S4FrameCursorId(Guid frame)=>S1InventoryCatalog.DeterministicId(frame,"s4-frame-cursor");
        Guid S4FramePageId(Guid frame,int page)=>S1InventoryCatalog.DeterministicId(frame,"s4-frame-page:"+page);
        string S4FrameContentHash()=>S3Hash(S3Json(new{Zone=S4HostContent.ReadDefinition(),Climate=S4HostContent.ReadClimate()}));
        static byte[] S4FrameBytes(object value)=>Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(value,Formatting.None));
        static T S4FrameDocument<T>(WorldEntityRecord record,string kind) where T:class
        {
            if(record==null)return null;
            if(record.Kind!=kind||record.Tombstone||record.FormatVersion!=1)throw new InvalidDataException("S4_FRAME_DOCUMENT_FORMAT");
            return JsonConvert.DeserializeObject<T>(Encoding.UTF8.GetString(record.Payload))??throw new InvalidDataException("S4_FRAME_DOCUMENT_EMPTY");
        }
        S4DurableFrameCursor S4Cursor(Guid frame,int next,bool finalized=false)=>
            new S4DurableFrameCursor{World=worldId,Frame=frame,Next=next,Finalized=finalized};
        EntityWrite S4CursorWrite(Guid frame,long expected,int next,bool finalized=false)=>
            new EntityWrite(S4FrameCursorId(frame),"s4-world-frame-cursor",expected,1,S4FrameBytes(S4Cursor(frame,next,finalized)));

        // Вызывается Update независимо от зависшего await. Истечение — явный отказ мира,
        // а не бесконечный Busy работающего combat. Pending нельзя очистить/пересчитать.
        void WatchS4DurableWorldFrame()
        {
            if((s4FramePending||s4FrameRequested)&&!s4FrameQuarantined&&Time.realtimeSinceStartupAsDouble-s4FrameBegan>S4FrameMaximumBusySeconds)
                QuarantineS4DurableWorldFrame();
        }
        void QuarantineS4DurableWorldFrame()
        {
            if(s4FrameQuarantined)return;
            s4FrameQuarantined=true;s4WorldFailed=true;stopping=true;
            foreach(var session in sessions.Values)
            {session.Authority?.Revoke();if(session.Player!=null)session.Player.Avatar.StopServerSimulation();}
            game.Status="S4_WORLD_FRAME_RECOVERY_REQUIRED";
            Debug.LogError("S4_WORLD_FRAME_RECOVERY_REQUIRED: durable frame retained; restart must recover before admission");
            // Normal Shutdown/SavePose не имеет права переписать старые runtime snapshots поверх
            // частично принятого frame. Процесс остаётся явно остановленным до управляемого restart.
        }

        async Task RunS4DurableWorldFrame(double sampledNow)
        {
            var simulated=sessions.Values.Where(S4SimulatedBody).Where(s=>s.State.Vitals.Life!=S2LifeState.Dead)
                .Distinct().OrderBy(s=>s.Character.ToString("N"),StringComparer.Ordinal).ToArray();
            if(simulated.Length==0){s4FrameRequested=false;await AdvanceS4EmptyWorld(sampledNow);return;}
            if(simulated.Length>S4DurableWorldMaximumBodies)throw new InvalidOperationException("S4_WORLD_DURABLE_BODY_BUDGET");
            double elapsed=sampledNow-s4ClockAnchor;
            if(elapsed<=0)return;
            if(elapsed>10)throw new InvalidOperationException("S4_WORLD_MONOTONIC_BACKLOG");
            // Requested закрывает новые mutations; уже принятые damage/jobs завершаются.
            // Летящие rounds не выбрасываются и не обязаны исчезнуть: сам cut удерживает их симуляцию.
            if(simulated.Any(s=>s.Busy||HasQueuedCombat(s)||stockActorLocks.Contains(s.Character))||combatHits.Count>0||combatRunning.Count>0)
                return;
            long milliseconds=(long)Math.Floor(elapsed*1000);if(milliseconds<1)return;
            if(!s4FrameRequested){s4FrameBegan=Time.realtimeSinceStartupAsDouble;s4FrameRequested=true;}
            double remaining=S4FrameMaximumBusySeconds-(Time.realtimeSinceStartupAsDouble-s4FrameBegan);
            if(remaining<=0||!await s3Lane.WaitAsync(TimeSpan.FromSeconds(remaining),lifetime.Token))
            {QuarantineS4DurableWorldFrame();throw new InvalidOperationException("S4_FRAME_LANE_DEADLINE");}
            bool sealedAttempted=false,completed=false;
            var prepared=new List<S3PreparedEventCommit>();
            var sources=new Dictionary<Guid,ExpeditionState>();var radioAtCapture=new Dictionary<Guid,float>();
            var presentations=new Dictionary<Guid,S4ZoneBodyStep>();
            var interrupted=new Dictionary<Guid,S2ActionJob>();
            var fences=new List<Func<bool>>();
            if(!s4FrameRequested)s4FrameBegan=Time.realtimeSinceStartupAsDouble;
            s4FramePending=true;
            using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(S4FrameMaximumBusySeconds));
                try
                {
                    if(simulated.Any(s=>!S4SimulatedBody(s)||s.State.Vitals.Life==S2LifeState.Dead||s.Busy||HasQueuedCombat(s)||stockActorLocks.Contains(s.Character)))return;
                    BeginS4SimulationCut();
                    foreach(var session in simulated)
                    {
                        session.Busy=true;s4WorldCaptureOwners.Add(session);session.Player.Avatar.ServerMovementAllowed=false;
                        var source=session.State.Copy();Capture(session,source);sources.Add(session.Character,source);radioAtCapture.Add(session.Character,session.RadioTxPending);
                        var owner=session;var player=session.Player;var authority=session.Authority;var body=source.BodyId;long version=session.Version;
                        Vector3 position=player.transform.position;
                        fences.Add(()=>S4WorldBodyFence(owner,player,authority,body,version)&&!HasQueuedCombat(owner)&&
                            (player.transform.position-position).sqrMagnitude<=.000001f);
                    }
                    var headRecord=await store.ReadEntityAsync(worldId,S4FrameHeadId,deadline.Token);
                    var previous=S4FrameDocument<S4DurableFrameHead>(headRecord,"s4-world-frame-head");
                    if(previous!=null&&(previous.World!=worldId||previous.Pending))throw new InvalidDataException("S4_FRAME_PENDING_BEFORE_CAPTURE");
                    // Disconnect во время чтения head снимает Ready, пока Busy ещё принадлежит frame.
                    // До seal отменяем этот private cut: dynamic Capture ниже требует прежнее живое тело.
                    if(stopping||s4FrameQuarantined||!fences.All(f=>f()))return;
                    var zone=s3Realm.Zone;
                    foreach(var session in simulated)
                    {
                        if(!zone.Bodies.TryGetValue(session.State.BodyId,out var body)||!s4ActiveWorldBodies.Contains(session.State.BodyId))zone=s4ZoneBridge.Admit(zone,session.Character);
                        else if(body.LastTickMilliseconds!=zone.RunningMilliseconds)throw new InvalidDataException("S4_FRAME_BODY_CLOCK");
                    }
                    long unix=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    var climate=S4ClimateRules.Advance(s3Realm.Climate,milliseconds,s4ClimateSettings);s4SamplingClimate=climate;
                    var frame=s4ZoneBridge.AdvanceWorld(zone,climate.RunningMilliseconds,unix,checked(zone.TickSequence+1),simulated.Select(s=>s.Character).ToArray());
                    var plan=new S4DurableFramePlan{World=worldId,Boot=s4WorldBoot,
                        Frame=S1InventoryCatalog.DeterministicId(worldId,"s4-durable-frame:"+s4WorldBoot.ToString("N")+":"+frame.TickSequence),
                        Coordinator=simulated[0].Character,ContentHash=S4FrameContentHash(),FromMilliseconds=zone.RunningMilliseconds,
                        ToMilliseconds=climate.RunningMilliseconds,TickSequence=frame.TickSequence,UnixSeconds=unix};
                    var bodies=new Dictionary<Guid,ExpeditionState>();var corpseWrites=new Dictionary<Guid,EntityWrite>();
                    var events=new Dictionary<Guid,S3AuthoritativeEvent>();zone=frame.Zone;
                    foreach(var session in simulated)
                    {
                        var proposal=s4ZoneBridge.Body(zone,frame,session.Character);zone=proposal.Zone;
                        var before=sources[session.Character];float dt=milliseconds/1000f,tx=Math.Min(dt,radioAtCapture[session.Character]);
                        if(proposal.Character.RadioActive){proposal.Character.ConsumeRadioCharge(dt-tx);proposal.Character.ConsumeRadioCharge(tx,true);}
                        float damage=Math.Max(0,before.Vitals.Parts.Sum()-proposal.Character.Vitals.Parts.Sum());
                        if(HasExternalInjury(before,proposal.Character)&&damage>0)
                        {var e=ResultEvent(proposal.OperationId,proposal.Character,S3ProgressEventKind.WorldAction,S3Skill.None,Math.Max(1,(int)Math.Ceiling(damage)),"zone-damage-taken");e.Unix=unix;events.Add(session.Character,e);}
                        if(proposal.Character.Vitals.Life==S2LifeState.Dead)
                        {
                            var death=S2LifeRules.ProposeDeath(proposal.Character,proposal.OperationId,S1InventoryCatalog.DeterministicId(proposal.OperationId,"corpse"),DateTimeOffset.FromUnixTimeSeconds(unix));
                            proposal.Character=death.Character;
                            corpseWrites.Add(session.Character,new EntityWrite(death.Corpse.Id,"corpse",0,S2Corpse.Format,death.Corpse.Encode(),false,DateTimeOffset.FromUnixTimeSeconds(death.Corpse.ExpiresUnixSeconds)));
                        }
                        if((proposal.Character.Vitals.Life==S2LifeState.Dead||HasExternalInjury(before,proposal.Character))&&session.SurvivalJob!=null)
                            interrupted.Add(session.Character,session.SurvivalJob);
                        presentations.Add(session.Character,proposal.Presentation);bodies.Add(session.Character,proposal.Character);
                        plan.Participants.Add(new S4DurableFrameParticipant{Character=session.Character,Body=before.BodyId,Admission=proposal.AdmissionId,
                            ExpectedVersion=session.Version,Before=before.Encode(),X=before.X,Y=before.Y,Z=before.Z,RadioTxPending=radioAtCapture[session.Character]});
                    }
                    // Все requests строятся ДО seal. Даже будущий ещё не отправленный batch после
                    // crash не нуждается в сцене, случайности, новой позиции или новых правилах.
                    var baseline=s3Realm;var versions=new Dictionary<string,long>(s3Versions);var stagedEventClaims=new HashSet<Guid>();
                    var accepted=new Dictionary<Guid,ExpeditionState>();var acceptedVersions=new Dictionary<Guid,long>();
                    var ordered=simulated.Skip(1).Concat(simulated.Take(1)).ToArray();
                    for(int start=0,index=0;start<ordered.Length;start+=S4FrameBodiesPerBatch,index++)
                    {
                        deadline.Token.ThrowIfCancellationRequested();var group=ordered.Skip(start).Take(S4FrameBodiesPerBatch).ToArray();
                        var writes=group.Select(s=>new CharacterWrite(s.Character,checked(s.Version+(s.Character==plan.Coordinator?1:0)),ExpeditionState.Format,bodies[s.Character].Encode())).ToArray();
                        var entities=group.Where(s=>corpseWrites.ContainsKey(s.Character)).Select(s=>corpseWrites[s.Character]).ToList();
                        // Пока shared Zone clock ещё не accepted, этот durable shard владеет
                        // уже записанными body timers (medicine/recharge/detector/offhand/lastTick).
                        // Он атомарен с char/corpse/progress, а финальная Zone содержит те же bytes.
                        entities.Add(new EntityWrite(S1InventoryCatalog.DeterministicId(plan.Frame,"s4-frame-body-state:"+index),"s4-world-frame-bodies",0,1,
                            S4FrameBytes(new{Format=1,World=worldId,Frame=plan.Frame,plan.FromMilliseconds,plan.ToMilliseconds,
                                Bodies=group.Select(s=>new{Character=s.Character,ExpectedVersion=s.Version,
                                    ZoneBody=zone.Bodies[s.State.BodyId].Copy(),RadioTransmitSeconds=Math.Min(milliseconds/1000f,radioAtCapture[s.Character])}).ToArray()})));
                        entities.Add(S4CursorWrite(plan.Frame,index+1,index+1));
                        var operation=S1InventoryCatalog.DeterministicId(plan.Frame,"s4-frame-body-batch:"+index);
                        var raw=new WorldTransaction(worldId,group[0].Character,operation,writes,entities,Encoding.UTF8.GetBytes("S4_FRAME_BODY_1:"+plan.Frame.ToString("N")+":"+index));
                        var batch=await PrepareS3EventCommit(raw,group.ToDictionary(s=>s.Character,s=>bodies[s.Character]),
                            group.Where(s=>events.ContainsKey(s.Character)).Select(s=>events[s.Character]).ToArray(),
                            edit:r=>{foreach(var s in group){DiscoverS4MapPlaces(r,s.Character,sources[s.Character]);if(interrupted.TryGetValue(s.Character,out var job)&&job.BunkerId!=Guid.Empty)EditS3JobReservation(r,job,false);}},
                            baseline:baseline,versions:versions,fixedUnix:unix,preparationToken:deadline.Token,stagedEventClaims:stagedEventClaims);
                        prepared.Add(batch);baseline=batch.Work.Realm;
                        foreach(var claim in batch.Request.Entities.Where(e=>e.Kind=="s3-event-receipt"))stagedEventClaims.Add(claim.EntityId);
                        foreach(var name in S3DocumentNames)if(batch.Request.Entities.Any(e=>e.EntityId==S3Entity(name)))versions[name]=checked(versions[name]+1);
                        foreach(var c in batch.Request.Characters){accepted[c.CharacterId]=ExpeditionState.Decode(c.State);acceptedVersions[c.CharacterId]=checked(c.ExpectedVersion+1);}
                        AddS4FrameRequest(plan,batch.Request);
                    }
                    var finished=new S4DurableFrameHead{World=worldId,Boot=plan.Boot,Frame=plan.Frame,Coordinator=plan.Coordinator,
                        ContentHash=plan.ContentHash,FromMilliseconds=plan.FromMilliseconds,ToMilliseconds=plan.ToMilliseconds,TickSequence=plan.TickSequence};
                    // Retire outbox payloads в ТОМ ЖЕ финале, что accepted clock. Число
                    // tombstones входит в план: небольшой монотонный fixed point, без лимита мира.
                    int pageCount=0;byte[] planBytes;
                    for(;;)
                    {
                        var finalEntities=new List<EntityWrite>{new EntityWrite(S3Entity("zone"),"s3-zone",versions["zone"],1,S3Bytes(zone)),
                            new EntityWrite(S3Entity("climate"),"s3-climate",versions["climate"],1,S3Bytes(climate)),
                            new EntityWrite(S4FrameHeadId,"s4-world-frame-head",checked((headRecord?.Version??0)+1),1,S4FrameBytes(finished)),
                            S4CursorWrite(plan.Frame,prepared.Count+1,prepared.Count+1,true)};
                        for(int page=0;page<pageCount;page++)finalEntities.Add(new EntityWrite(S4FramePageId(plan.Frame,page),"s4-world-frame-page",1,1,Encoding.ASCII.GetBytes("S4_FRAME_RETIRED_1"),true));
                        var final=new WorldTransaction(worldId,plan.Coordinator,S1InventoryCatalog.DeterministicId(plan.Frame,"s4-frame-finalize"),
                            new[]{new CharacterWrite(plan.Coordinator,acceptedVersions[plan.Coordinator],ExpeditionState.Format,prepared[prepared.Count-1].Request.Characters.Single(c=>c.CharacterId==plan.Coordinator).State)},finalEntities,
                            Encoding.UTF8.GetBytes("S4_FRAME_FINALIZE_1:"+plan.Frame.ToString("N")));
                        if(plan.Requests.Count>prepared.Count){plan.Requests.RemoveAt(prepared.Count);plan.RequestHashes.RemoveAt(prepared.Count);}
                        AddS4FrameRequest(plan,final);planBytes=S4FrameBytes(plan);
                        if(planBytes.Length>S4DurableWorldFrameCodec.MaximumPlanBytes)throw new InvalidOperationException("S4_FRAME_PLAN_BYTES_REQUIRES_PAGING_MIGRATION");
                        int needed=(planBytes.Length+S4DurableWorldFrameCodec.PageBytes-1)/S4DurableWorldFrameCodec.PageBytes;
                        if(needed==pageCount)break;
                        if(needed<pageCount||needed>S4DurableWorldFrameCodec.MaximumPages)throw new InvalidDataException("S4_FRAME_PLAN_PAGE_BOUND");
                        pageCount=needed;
                    }
                    acceptedVersions[plan.Coordinator]++;
                    var head=new S4DurableFrameHead{World=worldId,Boot=plan.Boot,Frame=plan.Frame,Coordinator=plan.Coordinator,Pending=true,
                        ContentHash=plan.ContentHash,FromMilliseconds=plan.FromMilliseconds,ToMilliseconds=plan.ToMilliseconds,TickSequence=plan.TickSequence,
                        PlanHash=S4DurableWorldFrameCodec.Hash(planBytes),PlanBytes=planBytes.Length,Requests=plan.Requests.Count};
                    var pages=new List<EntityWrite>();
                    for(int offset=0,page=0;offset<planBytes.Length;offset+=S4DurableWorldFrameCodec.PageBytes,page++)
                    {var bytes=planBytes.Skip(offset).Take(S4DurableWorldFrameCodec.PageBytes).ToArray();head.PageHashes.Add(S4DurableWorldFrameCodec.Hash(bytes));pages.Add(new EntityWrite(S4FramePageId(plan.Frame,page),"s4-world-frame-page",0,1,bytes));}
                    pages.Add(new EntityWrite(S4FrameHeadId,"s4-world-frame-head",headRecord?.Version??0,1,S4FrameBytes(head)));pages.Add(S4CursorWrite(plan.Frame,0,0));
                    var coordinator=simulated[0];
                    var seal=new WorldTransaction(worldId,plan.Coordinator,S1InventoryCatalog.DeterministicId(plan.Frame,"s4-frame-seal"),
                        new[]{new CharacterWrite(plan.Coordinator,coordinator.Version,ExpeditionState.Format,plan.Participants.Single(p=>p.Character==plan.Coordinator).Before)},pages,
                        Encoding.UTF8.GetBytes("S4_FRAME_SEAL_1:"+plan.Frame.ToString("N")+":"+head.PlanHash));
                    deadline.Token.ThrowIfCancellationRequested();
                    if(stopping||s4FrameQuarantined||!fences.All(f=>f())||combatHits.Count>0||combatRunning.Count>0)throw new InvalidOperationException("Сессия завершена до принятия действия");
                    // С этого места любое UNKNOWN хранится как тот же seal/request. Ни одной
                    // mutable проверки между неизвестной отправкой и точным durable retry.
                    sealedAttempted=true;s4FramePending=true;
                    var sealReceipt=await CommitWorldDurableAsync(seal,deadline.Token);S4DurableWorldFrameCodec.Receipt(seal,sealReceipt);
                    foreach(var encoded in plan.Requests)
                    {
                        deadline.Token.ThrowIfCancellationRequested();if(s4FrameQuarantined)throw new OperationCanceledException();
                        var request=S4DurableWorldFrameCodec.Decode(encoded);
                        var receipt=await CommitWorldDurableAsync(request,deadline.Token);S4DurableWorldFrameCodec.Receipt(request,receipt);
                    }
                    // Shared clock публикуется только после финального durable ACK.
                    s3Realm=baseline;s3Realm.Zone=zone;s3Realm.Climate=climate;s3WeaponCatalogPending=false;
                    foreach(var name in S3DocumentNames)s3Versions[name]=versions[name];s3Versions["zone"]++;s3Versions["climate"]++;
                    s4ClockAnchor+=milliseconds/1000d;s4ActiveWorldBodies.Clear();
                    foreach(var batch in prepared){CompleteS4VehicleCommit(batch.Work);CompleteS4TerritoryCommit(batch.Work);}
                    foreach(var session in simulated)
                    {
                        var next=accepted[session.Character];AcceptSurvivor(session,next,acceptedVersions[session.Character],next.Vitals.Life==S2LifeState.Dead?"Персонаж погиб; вещи сохранены на теле":session.Player.Message.Value.ToString());
                        session.Player.Avatar.ServerMovementAllowed=false; // Busy ещё принадлежит frame.
                        session.RadioTxPending=next.RadioActive?Math.Max(0,session.RadioTxPending-Math.Min(milliseconds/1000f,radioAtCapture[session.Character])):0;
                        if(HasExternalInjury(sources[session.Character],next))session.ExternalDamageRevision++;
                        if(interrupted.ContainsKey(session.Character)){session.SurvivalJob=null;session.Player.ActionEnds.Value=0;}
                        if(next.Vitals.Life==S2LifeState.Dead){session.Pending=null;session.Player.ActionEnds.Value=0;}
                        session.LastSimulation=Time.realtimeSinceStartupAsDouble;s4LastBodySteps[next.BodyId]=presentations[session.Character];s4ActiveWorldBodies.Add(next.BodyId);
                    }
                    await ReloadS4FrameCorpses(plan,deadline.Token);
                    completed=true;s4FramePending=false;
                }
                catch
                {
                    if(sealedAttempted)QuarantineS4DurableWorldFrame();
                    throw;
                }
                finally
                {
                    s4SamplingClimate=null;
                    if(!sealedAttempted||completed)
                    {
                        try{EndS4SimulationCut();}catch{QuarantineS4DurableWorldFrame();throw;}
                        s4FramePending=false;s4FrameRequested=false;
                        foreach(var batch in prepared)
                        {
                            AbortS4VehicleWork(batch.Work);
                            foreach(var reservation in batch.Work.Reservations)if(reservation!=null){foreach(var collider in reservation.GetComponents<Collider>())collider.enabled=false;Destroy(reservation);}
                        }
                        foreach(var session in simulated)if(s4WorldCaptureOwners.Remove(session))
                        {session.Busy=false;if(session.Player!=null)session.Player.Project(session.State,session.Player.Message.Value.ToString());}
                        foreach(var batch in prepared)ProjectS4VehicleSeatsAfterUnlock(batch.Work);
                        s3Lane.Release();
                    }
                    // UNKNOWN: lane/Busy принадлежат pending frame до restart. Нормального
                    // сохранения/продолжения в этом процессе после quarantine больше нет.
                }
            }
            foreach(var session in simulated.Where(CurrentS3Admission))SendS4WorldProjection(session);
        }
        static void AddS4FrameRequest(S4DurableFramePlan plan,WorldTransaction request)
        {byte[] bytes=S4DurableWorldFrameCodec.Encode(request);plan.Requests.Add(bytes);plan.RequestHashes.Add(S4DurableWorldFrameCodec.Hash(bytes));}

        async Task WaitS4DurableFrameAdmission()
        {
            while(s4FramePending||s4FrameRequested){if(stopping||s4FrameQuarantined)throw new OperationCanceledException();await Task.Delay(25,lifetime.Token);}
            if(stopping||s4FrameQuarantined)throw new OperationCanceledException();
        }
        async Task ConnectAfterS4DurableFrame(ulong client)
        {
            try{await WaitS4DurableFrameAdmission();if(sessions.ContainsKey(client)&&!stopping)Connected(client);}
            catch(OperationCanceledException){} // Обычный lease/connection cleanup остаётся владельцем Session.
        }
        async Task RecoverS4DurableWorldFrameBeforeRestore()
        {
            if(!S4WorldEnabled)return;
            // Даже RestoreSurvivalWorld — writer (expiry/migration/craft cancellation).
            // Recovery не создаёт realm и не применяет live settings/rules до воспроизведения.
            await RecoverS4DurableWorldFrame();
        }

        // Boot-only, до любых deadline/import/vehicle commits и до StartServer. Никаких живых
        // Session/Unity physics для воспроизведения уже сохранённого плана не требуется.
        async Task RecoverS4DurableWorldFrame()
        {
            if(!S4WorldEnabled)return;
            var record=await store.ReadEntityAsync(worldId,S4FrameHeadId,lifetime.Token);
            var head=S4FrameDocument<S4DurableFrameHead>(record,"s4-world-frame-head");
            if(head==null)return;
            if(head.Format!=1||head.World!=worldId||head.Frame==Guid.Empty||head.Boot==Guid.Empty||head.Coordinator==Guid.Empty)throw new InvalidDataException("S4_FRAME_HEAD");
            if(!head.Pending)return;
            if(head.ContentHash!=S4FrameContentHash()||head.PageHashes==null||head.PageHashes.Count<1||head.PageHashes.Count>S4DurableWorldFrameCodec.MaximumPages||
                head.PlanBytes<1||head.PlanBytes>S4DurableWorldFrameCodec.MaximumPlanBytes)throw new InvalidDataException("S4_FRAME_CONTENT_OR_PAGES");
            byte[] bytes;var savedPages=new List<EntityWrite>();
            using(var stream=new MemoryStream())
            {
                for(int page=0;page<head.PageHashes.Count;page++)
                {
                    var part=await store.ReadEntityAsync(worldId,S4FramePageId(head.Frame,page),lifetime.Token);
                    if(part==null||part.Kind!="s4-world-frame-page"||part.FormatVersion!=1||part.Version!=1||part.Tombstone||part.Payload.Length>S4DurableWorldFrameCodec.PageBytes||
                        S4DurableWorldFrameCodec.Hash(part.Payload)!=head.PageHashes[page])throw new InvalidDataException("S4_FRAME_PAGE_HASH");
                    var payload=part.Payload;savedPages.Add(new EntityWrite(part.EntityId,part.Kind,0,part.FormatVersion,payload));stream.Write(payload,0,payload.Length);
                    if(stream.Length>head.PlanBytes)throw new InvalidDataException("S4_FRAME_PLAN_LENGTH");
                }
                bytes=stream.ToArray();
            }
            if(bytes.Length!=head.PlanBytes||S4DurableWorldFrameCodec.Hash(bytes)!=head.PlanHash)throw new InvalidDataException("S4_FRAME_PLAN_HASH");
            var plan=JsonConvert.DeserializeObject<S4DurableFramePlan>(Encoding.UTF8.GetString(bytes))??throw new InvalidDataException("S4_FRAME_PLAN_EMPTY");
            ValidateS4FramePlan(head,plan);
            // Seal тоже проходит настоящий fingerprint ledger; его actor version+1 не может
            // возникнуть из приблизительного восстановления coordinator state.
            var coordinator=plan.Participants.Single(p=>p.Character==plan.Coordinator);
            savedPages.Add(new EntityWrite(S4FrameHeadId,"s4-world-frame-head",record.Version-1,1,record.Payload));
            savedPages.Add(S4CursorWrite(plan.Frame,0,0));
            var seal=new WorldTransaction(worldId,plan.Coordinator,S1InventoryCatalog.DeterministicId(plan.Frame,"s4-frame-seal"),
                new[]{new CharacterWrite(plan.Coordinator,coordinator.ExpectedVersion,ExpeditionState.Format,coordinator.Before)},savedPages,
                Encoding.UTF8.GetBytes("S4_FRAME_SEAL_1:"+plan.Frame.ToString("N")+":"+head.PlanHash));
            var sealReceipt=await CommitWorldDurableAsync(seal,lifetime.Token);S4DurableWorldFrameCodec.Receipt(seal,sealReceipt);
            if(!sealReceipt.Replayed)throw new InvalidDataException("S4_FRAME_SEAL_RECEIPT_MISSING");
            var cursorRecord=await store.ReadEntityAsync(worldId,S4FrameCursorId(head.Frame),lifetime.Token);
            var cursor=S4FrameDocument<S4DurableFrameCursor>(cursorRecord,"s4-world-frame-cursor");
            if(cursor==null||cursor.Format!=1||cursor.World!=worldId||cursor.Frame!=head.Frame||cursor.Finalized||cursor.Next<0||cursor.Next>=plan.Requests.Count||cursorRecord.Version!=cursor.Next+1)
                throw new InvalidDataException("S4_FRAME_CURSOR");
            s4FramePending=true;
            // Prefix receipts проверяются точным запросом через store fingerprint, не новым
            // расчётом и не приблизительным actor/result match. Replay не меняет версии/XP/dose.
            for(int i=0;i<plan.Requests.Count;i++)
            {
                var request=S4DurableWorldFrameCodec.Decode(plan.Requests[i]);
                var receipt=await CommitWorldDurableAsync(request,lifetime.Token);S4DurableWorldFrameCodec.Receipt(request,receipt);
                if(i<cursor.Next&&!receipt.Replayed)throw new InvalidDataException("S4_FRAME_PREFIX_RECEIPT_MISSING");
            }
            var zoneRecord=await store.ReadEntityAsync(worldId,S3Entity("zone"),lifetime.Token);
            var climateRecord=await store.ReadEntityAsync(worldId,S3Entity("climate"),lifetime.Token);
            if(zoneRecord?.Kind!="s3-zone"||climateRecord?.Kind!="s3-climate")throw new InvalidDataException("S4_FRAME_FINAL_DOCUMENTS");
            var zone=S3Decode<S4ZoneState>(zoneRecord);var climate=S3Decode<S4ClimateState>(climateRecord);zone.Validate();
            if(zone.ServerId!=worldId||climate.ServerId!=worldId||zone.RunningMilliseconds!=plan.ToMilliseconds||climate.RunningMilliseconds!=plan.ToMilliseconds||zone.TickSequence!=plan.TickSequence)
                throw new InvalidDataException("S4_FRAME_FINAL_CLOCK");
            // Следующий штатный RestoreSurvivalWorld загрузит все corpses уже из завершённого frame.
            s4FramePending=false;
        }
        void ValidateS4FramePlan(S4DurableFrameHead head,S4DurableFramePlan plan)
        {
            if(plan.Format!=1||plan.World!=worldId||plan.Boot!=head.Boot||plan.Frame!=head.Frame||plan.Coordinator!=head.Coordinator||plan.ContentHash!=head.ContentHash||
                plan.FromMilliseconds!=head.FromMilliseconds||plan.ToMilliseconds!=head.ToMilliseconds||plan.TickSequence!=head.TickSequence||plan.UnixSeconds<=0||
                plan.ToMilliseconds<=plan.FromMilliseconds||plan.ToMilliseconds-plan.FromMilliseconds>10000||plan.Participants==null||plan.Participants.Count<1||plan.Participants.Count>S4DurableWorldMaximumBodies||
                plan.Participants.Select(p=>p.Character).Distinct().Count()!=plan.Participants.Count||plan.Participants.Select(p=>p.Body).Distinct().Count()!=plan.Participants.Count||
                plan.Requests==null||plan.Requests.Count!=head.Requests||plan.Requests.Count<2||plan.RequestHashes==null||plan.RequestHashes.Count!=plan.Requests.Count)
                throw new InvalidDataException("S4_FRAME_PLAN_BINDING");
            var written=new HashSet<Guid>();
            for(int i=0;i<plan.Requests.Count;i++)
            {
                if(S4DurableWorldFrameCodec.Hash(plan.Requests[i])!=plan.RequestHashes[i])throw new InvalidDataException("S4_FRAME_REQUEST_HASH");
                var request=S4DurableWorldFrameCodec.Decode(plan.Requests[i]);bool final=i==plan.Requests.Count-1;
                Guid operation=S1InventoryCatalog.DeterministicId(plan.Frame,final?"s4-frame-finalize":"s4-frame-body-batch:"+i);
                var cursor=request.Entities.SingleOrDefault(e=>e.EntityId==S4FrameCursorId(plan.Frame));
                if(request.ServerId!=worldId||request.OperationId!=operation||cursor==null||cursor.Kind!="s4-world-frame-cursor"||cursor.FormatVersion!=1||cursor.Tombstone||cursor.ExpectedVersion!=i+1||
                    !cursor.Payload.SequenceEqual(S4FrameBytes(S4Cursor(plan.Frame,i+1,final))))throw new InvalidDataException("S4_FRAME_REQUEST_CURSOR");
                foreach(var c in request.Characters)
                {
                    var participant=plan.Participants.SingleOrDefault(p=>p.Character==c.CharacterId)??throw new InvalidDataException("S4_FRAME_UNKNOWN_PARTICIPANT");
                    long expected=checked(participant.ExpectedVersion+(c.CharacterId==plan.Coordinator?1:0)+(final?1:0));
                    if(c.ExpectedVersion!=expected||ExpeditionState.Decode(c.State).CharacterId!=c.CharacterId||ExpeditionState.Decode(c.State).BodyId!=participant.Body||(!final&&!written.Add(c.CharacterId)))throw new InvalidDataException("S4_FRAME_PARTICIPANT_VERSION");
                    if(!final&&c.CharacterId==plan.Coordinator&&i!=plan.Requests.Count-2)throw new InvalidDataException("S4_FRAME_COORDINATOR_MUST_BE_LAST");
                    if(final&&(request.Characters.Count!=1||c.CharacterId!=plan.Coordinator))throw new InvalidDataException("S4_FRAME_FINAL_ACTOR");
                }
            }
            var finalRequest=S4DurableWorldFrameCodec.Decode(plan.Requests[plan.Requests.Count-1]);
            var coordinatorBatch=S4DurableWorldFrameCodec.Decode(plan.Requests[plan.Requests.Count-2]);
            if(!finalRequest.Characters.Single().State.SequenceEqual(coordinatorBatch.Characters.Single(c=>c.CharacterId==plan.Coordinator).State))
                throw new InvalidDataException("S4_FRAME_FINAL_COORDINATOR_STATE");
            var finalHead=finalRequest.Entities.SingleOrDefault(e=>e.EntityId==S4FrameHeadId);
            for(int i=0;i<plan.Requests.Count-1;i++)
            {
                var request=S4DurableWorldFrameCodec.Decode(plan.Requests[i]);
                if(!request.Entities.Any(e=>e.EntityId==S1InventoryCatalog.DeterministicId(plan.Frame,"s4-frame-body-state:"+i)&&e.Kind=="s4-world-frame-bodies"&&e.ExpectedVersion==0&&!e.Tombstone))
                    throw new InvalidDataException("S4_FRAME_BODY_TIMER_SHARD_MISSING");
            }
            var retired=finalRequest.Entities.Where(e=>e.Kind=="s4-world-frame-page").ToArray();
            if(finalHead==null||finalHead.Kind!="s4-world-frame-head"||finalHead.Tombstone||retired.Length!=head.PageHashes.Count||
                retired.Any(e=>!e.Tombstone||e.ExpectedVersion!=1)||
                Enumerable.Range(0,head.PageHashes.Count).Any(i=>!retired.Any(e=>e.EntityId==S4FramePageId(plan.Frame,i))))
                throw new InvalidDataException("S4_FRAME_FINAL_METADATA");
            var finished=JsonConvert.DeserializeObject<S4DurableFrameHead>(Encoding.UTF8.GetString(finalHead.Payload));
            if(finished==null||finished.Pending||finished.World!=worldId||finished.Frame!=plan.Frame||finished.Boot!=plan.Boot||finished.ContentHash!=plan.ContentHash||finished.ToMilliseconds!=plan.ToMilliseconds)
                throw new InvalidDataException("S4_FRAME_FINAL_HEAD");
            foreach(var p in plan.Participants)
            {
                var before=ExpeditionState.Decode(p.Before);
                if(p.Character==Guid.Empty||p.Body==Guid.Empty||p.Admission==Guid.Empty||p.ExpectedVersion<1||before.CharacterId!=p.Character||before.BodyId!=p.Body||
                    before.X!=p.X||before.Y!=p.Y||before.Z!=p.Z||!written.Contains(p.Character))throw new InvalidDataException("S4_FRAME_PARTICIPANT_SNAPSHOT");
            }
        }
        async Task ReloadS4FrameCorpses(S4DurableFramePlan plan,CancellationToken token)
        {
            foreach(var entity in plan.Requests.Select(S4DurableWorldFrameCodec.Decode).SelectMany(r=>r.Entities).Where(e=>e.Kind=="corpse"&&!e.Tombstone))
            {
                var saved=await store.ReadEntityAsync(worldId,entity.EntityId,token);
                if(saved==null||saved.Tombstone||saved.Kind!="corpse"||!saved.Payload.SequenceEqual(entity.Payload))throw new InvalidDataException("S4_FRAME_CORPSE_MISSING");
                corpses[saved.EntityId]=saved;
            }
        }
    }
}
