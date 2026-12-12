from pathlib import Path
import hashlib,json,difflib
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent;S=R/'apps/unity/DevGame/Assets/DevGame/S1/Server'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
pins=json.loads((R/'work/s3-t3-integration/candidate-42-packet-queues/source-pins.json').read_text())
assert len(pins)==587 and all(sha(R/k)==h for k,h in pins.items())
changes=[]
def edit(name,reps):
    p=S/name;before=p.read_text();after=before
    for a,b in reps:
        assert after.count(a)==1,(name,a[:100],after.count(a));after=after.replace(a,b)
    reverse=after
    for a,b in reversed(reps):assert reverse.count(b)==1;reverse=reverse.replace(b,a)
    assert reverse==before
    (D/'before').mkdir(exist_ok=True);(D/'after').mkdir(exist_ok=True)
    (D/'before'/name).write_text(before);(D/'after'/name).write_text(after)
    changes.append({'path':str(p.relative_to(R)),'before_sha256':sha(p),'after_sha256':sha(D/'after'/name),'meta_sha256':sha(Path(str(p)+'.meta')),'literal_replacements':reps,'inverse_exact':True})
    with (D/'change.patch').open('a') as f:f.write(''.join(difflib.unified_diff(before.splitlines(keepends=True),after.splitlines(keepends=True),fromfile='a/'+name,tofile='b/'+name)))
helper='''
        // Ограниченные замеры времени: без аргументов запросов, идентификаторов и сохранённых данных.
        enum S3TimingPart { RequestWait,RequestHold,Lookup,Resolve,LockWork,Apply,Commit,CalendarWait,CalendarHold,CalendarMaintain,PlayedCheckpoint,EventsWait,EventsHold,Projection,Spawns,Inventory,Availability,SendSerialize,SendDispatch,Navigation,PoseSave,Survival,StepS3,Count }
        [Serializable] sealed class S3TimingRow { public string name;public long count;public double elapsed_ms_total,elapsed_ms_max; }
        [Serializable] sealed class S3TimingReport {
            public bool valid;public int queue_current,queue_max;public long queue_rejected,serialized_json_chars,serialized_json_utf8_bytes;
            public string lane_owner;public double lane_current_age_ms;public S3TimingRow[] parts;
        }
        readonly long[] s3TimingCounts=new long[(int)S3TimingPart.Count],s3TimingTicks=new long[(int)S3TimingPart.Count],s3TimingMaxTicks=new long[(int)S3TimingPart.Count];
        bool s3TimingValid=true;int s3TimingQueueMax,s3TimingOwner=-1;long s3TimingRejected,s3TimingJsonChars,s3TimingUtf8Bytes,s3TimingOwnedAt;
        static long S3TimingBegin()=>System.Diagnostics.Stopwatch.GetTimestamp();
        void S3TimingEnd(S3TimingPart part,long began) {
            try { long ticks=S3TimingBegin()-began;if(ticks<0){s3TimingValid=false;return;}int i=(int)part;
                unchecked{s3TimingCounts[i]++;s3TimingTicks[i]+=ticks;}if(ticks>s3TimingMaxTicks[i])s3TimingMaxTicks[i]=ticks;
            }catch(Exception){s3TimingValid=false;}
        }
        void S3TimingOwn(S3TimingPart part,long began){s3TimingOwner=(int)part;s3TimingOwnedAt=began;}
        void S3TimingRelease(S3TimingPart part,long began){S3TimingEnd(part,began);s3TimingOwner=-1;s3TimingOwnedAt=0;}
        void S3TimingReject(){unchecked{s3TimingRejected++;}}
        void S3TimingQueue(){if(s3Queued>s3TimingQueueMax)s3TimingQueueMax=s3Queued;}
        void S3TimingJson(int chars,int bytes){unchecked{s3TimingJsonChars+=chars;s3TimingUtf8Bytes+=bytes;}}
        S3TimingReport CaptureS3Timing() {
            try {
                double ms=1000d/System.Diagnostics.Stopwatch.Frequency;
                var report=new S3TimingReport{valid=s3TimingValid,queue_current=s3Queued,queue_max=Math.Max(s3Queued,s3TimingQueueMax),queue_rejected=s3TimingRejected,
                    serialized_json_chars=s3TimingJsonChars,serialized_json_utf8_bytes=s3TimingUtf8Bytes,
                    lane_owner=s3TimingOwner<0?"":((S3TimingPart)s3TimingOwner).ToString(),lane_current_age_ms=s3TimingOwnedAt==0?0:Math.Max(0,(S3TimingBegin()-s3TimingOwnedAt)*ms),
                    parts=new S3TimingRow[(int)S3TimingPart.Count]};
                for(int i=0;i<report.parts.Length;i++){report.parts[i]=new S3TimingRow{name=((S3TimingPart)i).ToString(),count=s3TimingCounts[i],elapsed_ms_total=s3TimingTicks[i]*ms,elapsed_ms_max=s3TimingMaxTicks[i]*ms};s3TimingCounts[i]=s3TimingTicks[i]=s3TimingMaxTicks[i]=0;}
                s3TimingQueueMax=s3Queued;s3TimingRejected=s3TimingJsonChars=s3TimingUtf8Bytes=0;return report;
            }catch(Exception){s3TimingValid=false;return null;}
        }
'''
edit('S3WorldServer.cs',[
 ('        int s3Queued;','        int s3Queued;\n'+helper),
 ('if(s3Queued>=64){SendS3(session,','if(s3Queued>=64){S3TimingReject();SendS3(session,'),
 ('s3Queued++;_ = RunS3Request(session,operation,request);','s3Queued++;S3TimingQueue();_ = RunS3Request(session,operation,request);'),
 ('            await s3Lane.WaitAsync(lifetime.Token);','            long timingWait=S3TimingBegin();await s3Lane.WaitAsync(lifetime.Token);S3TimingEnd(S3TimingPart.RequestWait,timingWait);\n            long timingHold=S3TimingBegin();S3TimingOwn(S3TimingPart.RequestHold,timingHold);'),
 ('                var previous=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);','                long timingStage=S3TimingBegin();var previous=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);S3TimingEnd(S3TimingPart.Lookup,timingStage);'),
 ('                var resolved=await ResolveS3Request(request);','                timingStage=S3TimingBegin();var resolved=await ResolveS3Request(request);S3TimingEnd(S3TimingPart.Resolve,timingStage);'),
 ('                work=await LockS3Work(actor.Character,operation,resolved,affected);','                timingStage=S3TimingBegin();work=await LockS3Work(actor.Character,operation,resolved,affected);S3TimingEnd(S3TimingPart.LockWork,timingStage);'),
 ('                bool readOnly=await ApplyS3Command(work);','                timingStage=S3TimingBegin();bool readOnly=await ApplyS3Command(work);S3TimingEnd(S3TimingPart.Apply,timingStage);'),
 ('                    await CommitS3Work(work,intent);','                    timingStage=S3TimingBegin();await CommitS3Work(work,intent);S3TimingEnd(S3TimingPart.Commit,timingStage);'),
 ('                UnlockS3Work(work);s3Lane.Release();s3Queued--;}','                UnlockS3Work(work);S3TimingRelease(S3TimingPart.RequestHold,timingHold);s3Lane.Release();s3Queued--;}'),
 ('message["server"]=serverId;string json=message.ToString(Formatting.None);int size=Encoding.UTF8.GetByteCount(json)*2+32;','long timingSerialize=S3TimingBegin();message["server"]=serverId;string json=message.ToString(Formatting.None);int utf8Bytes=Encoding.UTF8.GetByteCount(json);int size=utf8Bytes*2+32;S3TimingJson(json.Length,utf8Bytes);S3TimingEnd(S3TimingPart.SendSerialize,timingSerialize);'),
 ('            using(var writer=new FastBufferWriter(size,Allocator.Temp)){writer.WriteValueSafe(json);game.Network.CustomMessagingManager.SendNamedMessage("s3-result",session.Player.OwnerClientId,writer,NetworkDelivery.ReliableFragmentedSequenced);}',
  '            long timingDispatch=S3TimingBegin();try{using(var writer=new FastBufferWriter(size,Allocator.Temp)){writer.WriteValueSafe(json);game.Network.CustomMessagingManager.SendNamedMessage("s3-result",session.Player.OwnerClientId,writer,NetworkDelivery.ReliableFragmentedSequenced);}}finally{S3TimingEnd(S3TimingPart.SendDispatch,timingDispatch);}')])
edit('S3ProjectionServer.cs',[
 ('            var reply=S3ProjectionEnvelope(operation);','            long timingProjection=S3TimingBegin();var reply=S3ProjectionEnvelope(operation);'),
 ('                reply["spawns"]=ProjectS3Spawns(actor);','                long timingPart=S3TimingBegin();reply["spawns"]=ProjectS3Spawns(actor);S3TimingEnd(S3TimingPart.Spawns,timingPart);'),
 ('                reply["inventory"]=ProjectS3Inventory(actor);','                timingPart=S3TimingBegin();reply["inventory"]=ProjectS3Inventory(actor);S3TimingEnd(S3TimingPart.Inventory,timingPart);'),
 ('                var availability=ProjectS3Availability(actor);','                timingPart=S3TimingBegin();var availability=ProjectS3Availability(actor);S3TimingEnd(S3TimingPart.Availability,timingPart);'),
 ('                return S3ProjectionError(operation,"Сведения временно недоступны. Повторите обновление");\n            }','                return S3ProjectionError(operation,"Сведения временно недоступны. Повторите обновление");\n            }finally{S3TimingEnd(S3TimingPart.Projection,timingProjection);}')])
edit('S3CalendarServer.cs',[
 ('            await s3Lane.WaitAsync(lifetime.Token);','            long timingWait=S3TimingBegin();await s3Lane.WaitAsync(lifetime.Token);S3TimingEnd(S3TimingPart.CalendarWait,timingWait);\n            long timingHold=S3TimingBegin();S3TimingOwn(S3TimingPart.CalendarHold,timingHold);'),
 ('if(S3Auction.DueLotIds(s3Realm.Auction,DateTimeOffset.UtcNow.ToUnixTimeSeconds()).Count==0)await MaintainS3Calendar(true);await CheckpointS3PlayedTime();','if(S3Auction.DueLotIds(s3Realm.Auction,DateTimeOffset.UtcNow.ToUnixTimeSeconds()).Count==0){long timingPart=S3TimingBegin();await MaintainS3Calendar(true);S3TimingEnd(S3TimingPart.CalendarMaintain,timingPart);}long timingPlayed=S3TimingBegin();await CheckpointS3PlayedTime();S3TimingEnd(S3TimingPart.PlayedCheckpoint,timingPlayed);'),
 ('finally{s3MaintenanceRunning=false;s3Lane.Release();}','finally{s3MaintenanceRunning=false;S3TimingRelease(S3TimingPart.CalendarHold,timingHold);s3Lane.Release();}')])
edit('S3EventsServer.cs',[
 ('            await s3Lane.WaitAsync(lifetime.Token);','            long timingWait=S3TimingBegin();await s3Lane.WaitAsync(lifetime.Token);S3TimingEnd(S3TimingPart.EventsWait,timingWait);\n            long timingHold=S3TimingBegin();S3TimingOwn(S3TimingPart.EventsHold,timingHold);'),
 ('            }finally{s3Lane.Release();}','            }finally{S3TimingRelease(S3TimingPart.EventsHold,timingHold);s3Lane.Release();}')])
edit('S3ClockServer.cs',[
 ('            ExpireS3DocumentDeliveries();','            long timingNavigation=S3TimingBegin();try{ExpireS3DocumentDeliveries();'),
 ('                SendS3(session,new JObject{["type"]="navigation-update",["map"]=map,["navigation"]=S3NavigationEnvelope(session)});\n            }','                SendS3(session,new JObject{["type"]="navigation-update",["map"]=map,["navigation"]=S3NavigationEnvelope(session)});\n            }}finally{S3TimingEnd(S3TimingPart.Navigation,timingNavigation);}')])
edit('S1Dedicated.cs',[
 ('            StepSurvival();\n            StepS3();','            long timingStep=S3TimingBegin();StepSurvival();S3TimingEnd(S3TimingPart.Survival,timingStep);\n            timingStep=S3TimingBegin();StepS3();S3TimingEnd(S3TimingPart.StepS3,timingStep);'),
 ('        async Task<bool> SavePose(ulong client, Session s)\n        {\n            s.Busy = true;','        async Task<bool> SavePose(ulong client, Session s)\n        {\n            long timingPose=S3TimingBegin();s.Busy = true;'),
 ('            finally { s.Busy = false; }\n        }\n        public void Intent','            finally { s.Busy = false;S3TimingEnd(S3TimingPart.PoseSave,timingPose); }\n        }\n        public void Intent')])
edit('S2RuntimeMetricsServer.cs',[
 ('                working_set_bytes=workingSet}));','                working_set_bytes=workingSet,s3=CaptureS3Timing()}));'),
 ('            public string purpose,run_id,server_id,version;','            public S3TimingReport s3;\n            public string purpose,run_id,server_id,version;')])
m={'purpose':'BOUNDED_S3_LANE_AND_PROJECTION_ELAPSED_TIMINGS_ONLY','status':'SOURCE_ONLY_REVIEW_PENDING','base_source_sha256':'a53fe7a39e85d2d251e1360e43602ab1c898b1e0005e03f67a19f88b4f0dd53f','source_files':587,'changes':changes,'existing_file_count':len(changes),'new_source_or_meta_files':0,'queue64_traffic_retry_deadline_physics_cadence_or_gameplay_changed':False,'metadata_only_no_arguments_UUID_or_state_payloads':True,'async_elapsed_includes_await_and_Unity_scheduling':True,'sync_elapsed_is_not_OS_CPU_time':True,'completed_subspans_only_total_finally_spans_cover_failures':True,'window':'same existing2s WorldMetrics publish;23fixed rows/no dynamic tags; valid=false/null on observer failure; total/max percompletedspan, nestedspans overlap','format_or_schema_or_scene_or_data_writes':False}
(D/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'manifest_sha256':sha(D/'manifest.json'),'files':len(changes),'sources':{x['path']:x['after_sha256'] for x in changes}}))
