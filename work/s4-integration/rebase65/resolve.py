#!/usr/bin/env python3
"""Адресные решения пяти точных трёхсторонних конфликтов, только work/."""
from pathlib import Path
import hashlib,json,re
D=Path(__file__).resolve().parent
rx=re.compile(r'^<<<<<<<[^\n]*\n(.*?)^\|\|\|\|\|\|\|[^\n]*\n(.*?)^=======\n(.*?)^>>>>>>>[^\n]*\n',re.M|re.S)
def sha(x):return hashlib.sha256(x).hexdigest()
def replace_one(s,a,b):
    assert s.count(a)==1,(a,s.count(a));return s.replace(a,b)
for target in json.loads((D/'REBASE.json').read_text())['conflictTargets']:
    p=D/'conflicts'/(target+'.txt');s=p.read_text();name=Path(target).name;matches=list(rx.finditer(s));choices=[];reasons=[]
    for i,m in enumerate(matches):
        ours,base,theirs=m.groups();value=theirs
        if name=='S1Dedicated.cs':
            assert i==0
            value='''            long timingStep=S3TimingBegin();if(!S4WorldCaptureRequested)StepSurvival();S3TimingEnd(S3TimingPart.Survival,timingStep);
            StepS4WorldHost();
            if(!S4WorldCaptureRequested){StepS4PopulationHost();timingStep=S3TimingBegin();StepS3();S3TimingEnd(S3TimingPart.StepS3,timingStep);StepProjectiles();}
            if(!S4WorldEnabled)StepMutant(); // S4 использует PopulationHost; legacy actor не симулируется.
'''
            reasons.append('Сохранены S4 capture/world/population/legacy-mutant guards и Mac65 измерения StepSurvival/StepS3.')
        elif name=='S2SurvivalServer.cs':
            if i==0:
                value=replace_one(ours,'target.Player == null || Vector3.Distance','target.Player == null || S4WorldEnabled&&S4CharacterSpace(target.Character)!=S4CharacterSpace(s.Character) || Vector3.Distance')
                reasons.append('Проверка S4 space совмещена с Mac65 job-cancelled/job-due trace.')
            else:
                assert i==1
                value=replace_one(theirs,'            if(player.S3ControlBlocked.Value)return;\n',ours)
                reasons.append('S4 durable loot replay остаётся до mutable control/body/space gates; Mac65 control-blocked trace сохранён.')
        elif name=='S3CalendarServer.cs':
            assert i==0
            value=replace_one(ours,'            try{if(S3Auction.','            try{await DispatchS4ZoneCalendar();if(S3Auction.')
            value=replace_one(value,'S3TimingEnd(S3TimingPart.PlayedCheckpoint,timingPlayed);}','S3TimingEnd(S3TimingPart.PlayedCheckpoint,timingPlayed);await CheckpointS4Territories();KickS4AwardDelivery();}')
            reasons.append('S4 zone/territory calendar добавлен к Mac65 wait/hold/maintain/played timing; ReleaseInline остаётся после полной публикации.')
        elif name=='S3EventsServer.cs':
            if i==0:
                value=ours+'            S3Work work=null;\n'
                reasons.append('Mac65 events wait/hold timing охватывает верхний commit owner; S4 work принадлежит ему явно.')
            else:
                assert i==1
                reasons.append('В PrepareS3EventCommit сохранены только S4 corpse-scope request и подготовка; commit/preDispatch/replay остаются в верхнем методе. Удалён неверный auto-placement старого commit в refactored preparation.')
        elif name=='S3WorldServer.cs':
            if i==0:
                # Ephemeral heartbeat has its own 200 ms gate and must reach the
                # held action even while queued durable requests are waiting.
                reasons.append('Разбор immutable request/operation доступен для S4 heartbeat; Mac65 NextS3Message применён сразу после раннего heartbeat ниже.')
            elif i==1:
                value='''                    if((string)request["action"]=="population-harvest-hold"){ReceiveS4PopulationHold(session,operation,request);return;}
                    if(Time.realtimeSinceStartupAsDouble<session.NextS3Message)return;
                    session.NextS3Message=Time.realtimeSinceStartupAsDouble+.15;
                    if((string)request["action"]!="view"){
                        if(Time.realtimeSinceStartupAsDouble<session.NextIntent)return;
                        session.NextIntent=Time.realtimeSinceStartupAsDouble+.15;
                    }
                    TraceSurvivalCooldownQa(session.Player,operation.ToString("D"),(string)request["action"]=="view");
                    if(s3Queued>=64){S3TimingReject();SendS3(session,IsS4PopulationCommand((string)request["action"])?S4PopulationQueueReply(session,operation,"Мир занят. Повторите действие"):S4MenuQueueReply(session,operation,request,"Мир занят. Повторите действие"));return;}
'''
                reasons.append('NextS3Message независим от NextIntent: view не занимает action cooldown; S4 hold обрабатывается раньше обоих в своём finite gate. Queue64/timingReject и typed S4 replies сохранены.')
            elif i==2:
                value=replace_one(theirs,'                    s3Queued++;\n','                    s3Queued++;S3TimingQueue();\n')
                reasons.append('Mac65 queue metric совмещён с S4 vehicle fence и population/zone dispatch/typed errors.')
            elif i==3:
                value='''            if(!s4BoundaryHeld&&S4WorldEnabled&&IsS4WorldEdit((string)request["action"]))
            {await RunS4WorldEdit(actor,operation,request);return;}
            if(!await PrepareS4RequestPhysics(actor,operation,request)){s3Queued--;return;}
            long timingWait=S3TimingBegin();
            try{var timingLaneWait=s3Lane.WaitAsync(lifetime.Token);S3TimingWaiting(timingLaneWait);await timingLaneWait;S3TimingEnd(S3TimingPart.RequestWait,timingWait);}
            catch(OperationCanceledException){ReleaseS4RequestPhysics(operation);s3Queued--;return;}
            long timingHold=S3TimingBegin();S3TimingOwn(S3TimingPart.RequestHold,timingHold);
'''
                reasons.append('S4 world/physics admission предшествует lane, cancellation снимает physics/queue; Mac65 lane wait/hold ownership сохранено.')
            elif i==4:
                value=replace_one(theirs,'ProjectS3(actor,operation));return;}','ProjectS3(actor,operation,S3TimingPart.ProjectionRequestView));return;}')
                reasons.append('Vehicle private views/territory/menu dispatch сохранены вместе с Mac65 timed view.')
            elif i==5:
                value=replace_one(theirs,'                var previous=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);\n',ours.splitlines(keepends=True)[0])
                value=value.replace('ProjectS3(actor,operation);','ProjectS3(actor,operation,S3TimingPart.ProjectionRequestReply);')
                reasons.append('Lookup timing и timed replay совмещены с corpse-resolve refresh/world-edit Accepted; receipt до изменяемых token lookup.')
            elif i==6:
                value=replace_one(theirs,'                var resolved=await ResolveS3Request(vehicleRequest);\n','                timingStage=S3TimingBegin();var resolved=await ResolveS3Request(vehicleRequest);S3TimingEnd(S3TimingPart.Resolve,timingStage);\n')
                reasons.append('Resolve измеряет окончательный S4 vehicle-confirm request после сохранённого receipt; fence/quote проверки не вырезаны.')
            elif i==7:
                value=replace_one(theirs,'                work=await LockS3Work(actor.Character,operation,resolved,affected);\n',ours.splitlines(keepends=True)[0])
                value=replace_one(value,'                bool readOnly=await ApplyS3Command(work);\n',ours.splitlines(keepends=True)[1])
                reasons.append('LockWork/Apply timing совмещён с S4 vehicle prepare/confirmation/fence.')
            elif i==8:
                value=theirs.replace('ProjectS3(actor,operation);','ProjectS3(actor,operation,S3TimingPart.ProjectionRequestReply);')
                reasons.append('Timed reply сохраняет S4 world-edit Accepted/Rejected и очистку приватных transfer/trade полей.')
            elif i==9:
                value='''                if(!s4WorldEditQuarantined){UnlockS3Work(work);ReleaseS4RequestPhysics(operation);S3TimingRelease(S3TimingPart.RequestHold,timingHold);s3Queued--;s3Lane.ReleaseInline();}
                else s3Queued--;}
'''
                reasons.append('Mac65 decrement до ReleaseInline после publication/cleanup; S4 quarantine удерживает lane/physics и его timing owner до recovery.')
            else:
                assert i==10
                value='''            JObject s4Terminal=message["territoryCommand"] is JObject?S4MenuTerminalOnly(message):null;
            try{SanitizeS3CommunicationReply(session,message);}
            catch(Exception) when(s4Terminal!=null){message=s4Terminal;}
            long timingSerialize=S3TimingBegin();message["server"]=serverId;string json;
            try{json=message.ToString(Formatting.None);}
            catch(Exception) when(s4Terminal!=null){message=s4Terminal;json=message.ToString(Formatting.None);}
            int utf8Bytes=Encoding.UTF8.GetByteCount(json);int size=utf8Bytes*2+32;
            if(size>512000){
                if(s4Terminal==null){S3TimingJson(json.Length,utf8Bytes);S3TimingEnd(S3TimingPart.SendSerialize,timingSerialize);Debug.LogWarning("S3_PROJECTION_LIMIT");return;}
                message=s4Terminal;json=message.ToString(Formatting.None);utf8Bytes=Encoding.UTF8.GetByteCount(json);size=utf8Bytes*2+32;
            }
            S3TimingJson(json.Length,utf8Bytes);S3TimingEnd(S3TimingPart.SendSerialize,timingSerialize);
            long timingDispatch=S3TimingBegin();try{using(var writer=new FastBufferWriter(size,Allocator.Temp)){writer.WriteValueSafe(json);game.Network.CustomMessagingManager.SendNamedMessage("s3-result",session.Player.OwnerClientId,writer,NetworkDelivery.ReliableFragmentedSequenced);}}finally{S3TimingEnd(S3TimingPart.SendDispatch,timingDispatch);}
'''
                reasons.append('S4 terminal-only fallback и projection size guard сохранены; Mac65 JSON/UTF8/serialization/dispatch timing измеряет фактически отправленный payload.')
        else:raise ValueError(name)
        choices.append(value)
    out=[];at=0
    for m,value in zip(matches,choices):out.extend([s[at:m.start()],value]);at=m.end()
    out.append(s[at:]);resolved=''.join(out)
    if name=='S3EventsServer.cs':
        resolved=replace_one(resolved,'            }finally{AbortS4VehicleWork(work);s3Lane.Release();}\n','            }finally{AbortS4VehicleWork(work);S3TimingRelease(S3TimingPart.EventsHold,timingHold);s3Lane.Release();}\n')
        reasons.append('Верхний finally освобождает events timing и обычный Release publication fence. Mac65 CommitSurvivalResult сохраняет возврат того же Task, без лишнего await между commit и Accept.')
    if name=='S3WorldServer.cs':
        resolved=replace_one(resolved,'            // Events публикуют Session в вызывающем await-коде. Их обычный Release всегда оставляет fence.\n', '''            // S4 durable deadline использует ту же очередь: отменённый ticket не получает ownership.
            public async Task<bool> WaitAsync(TimeSpan timeout,CancellationToken token)
            {
                if(timeout==Timeout.InfiniteTimeSpan){await WaitAsync(token);return true;}
                if(timeout<TimeSpan.Zero)throw new ArgumentOutOfRangeException(nameof(timeout));
                using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(timeout);
                    try{await WaitAsync(deadline.Token);return true;}
                    catch(OperationCanceledException) when(!token.IsCancellationRequested){return false;}
                }
            }
            // Events публикуют Session в вызывающем await-коде. Их обычный Release всегда оставляет fence.
''')
        reasons.append('API drift к Mac65 custom lane: добавлен узкий WaitAsync(TimeSpan,token) через linked deadline и существующий ticket path. S4DurableWorldFrames timeout не заменяет очередь/8ms frame budget/publication fence.')
    assert not rx.search(resolved)
    path=D/'resolutions'/target;path.parent.mkdir(parents=True,exist_ok=True);path.write_text(resolved)
    where=D/'merge-inputs'/target
    record={'target':target,'baseSHA':sha((where/'base').read_bytes()),'oursSHA':sha((where/'ours').read_bytes()),'theirsSHA':sha((where/'theirs').read_bytes()),'resolvedSHA':sha(path.read_bytes()),'textConflictBlocks':len(matches),'decisions':reasons}
    Path(str(path)+'.json').write_text(json.dumps(record,ensure_ascii=False,indent=2)+'\n')
    print(name,len(matches),record['resolvedSHA'])
