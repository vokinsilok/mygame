using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DevGame.World.Server;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        sealed class S3AcknowledgedState
        {
            public Guid Operation;public ExpeditionState State;public long Version;public string Hash;public bool Detector,Moved,Replayed;
        }
        sealed class S3AcknowledgementScope
        {
            public Session Session;public Guid Character,Body;public long Version;
        }
        sealed class S3AcknowledgementPlan
        {
            public WorldTransaction Request;public S3Work Work;public S3Realm Realm;
            public Dictionary<Guid,ExpeditionState> Characters;
            public S3AcknowledgementScope[] Scope;
        }
        sealed class S3CommittedRecoveryRequired:Exception
        {
            public readonly Guid Operation;public readonly bool Replayed;
            public S3CommittedRecoveryRequired(Guid operation,bool replayed,Exception inner):base("Операция сохранена. Мир остановлен до восстановления подтверждённого состояния",inner)
            {Operation=operation;Replayed=replayed;}
        }
        bool s3AcknowledgementQuarantined;
        // Точный последний receipt entity-version set; не новый persistent store/cache всех entities мира.
        IReadOnlyDictionary<Guid,long> s3AcknowledgedEntityVersions=new Dictionary<Guid,long>();
        IReadOnlyDictionary<Guid,long> S3AcknowledgedEntityVersions=>s3AcknowledgedEntityVersions;
        S3AcknowledgementScope[] CaptureS3AcknowledgementScope(IEnumerable<Guid> ids,IEnumerable<Session> retained=null)
        {
            var written=new HashSet<Guid>(ids);
            return sessions.Values.Concat(retained??Array.Empty<Session>()).Where(s=>s!=null&&written.Contains(s.Character)).Distinct()
                .Select(s=>new S3AcknowledgementScope{Session=s,Character=s.Character,Body=s.State?.BodyId??Guid.Empty,Version=s.Version}).ToArray();
        }
        S3AcknowledgementPlan PrepareS3Acknowledgement(WorldTransaction request,S3Work work,S3AcknowledgementScope[] scope)
        {
            if(request.ServerId!=worldId)throw new InvalidDataException("S3_ACK_WORLD_NAMESPACE");
            if(work==null&&request.Entities.Any(e=>S3DocumentNames.Any(name=>e.EntityId==S3Entity(name))))throw new InvalidDataException("S3_ACK_REALM_PLAN_REQUIRED");
            var characters=request.Characters.ToDictionary(w=>w.CharacterId,w=>ExpeditionState.Decode(w.State));
            if(S4WorldEnabled&&(work?.Realm??s3Realm)?.Zone!=null)foreach(var state in characters.Values)S4ZoneArtifactRules.Bind(state,(work?.Realm??s3Realm).Zone.LiveSettings);
            if(characters.Any(p=>p.Key!=p.Value.CharacterId))throw new InvalidDataException("S3_ACK_CHARACTER_NAMESPACE");
            return new S3AcknowledgementPlan{Request=request,Work=work,Realm=work?.Realm,Characters=characters,Scope=scope};
        }
        S3EventCommitResult AdoptS3Acknowledgement(S3AcknowledgementPlan plan,WorldTransactionResult receipt)
        {
            try
            {
                S4DurableWorldFrameCodec.Receipt(plan.Request,receipt);
                var result=new S3EventCommitResult{Replayed=receipt.Replayed,CommitAttempted=true,Acknowledged=true,Operation=plan.Request.OperationId,Characters=plan.Characters,
                    Versions=receipt.Characters.ToDictionary(v=>v.Id,v=>v.Version),EntityVersions=receipt.Entities.ToDictionary(v=>v.Id,v=>v.Version)};
                // Request.State — sealed persisted bytes и при same-request durable replay; work read-cache не публикуется.
                PublishS3AcknowledgedState(plan.Request.OperationId,result,plan.Realm,null,plan.Scope,plan.Request,plan.Work);
                return result;
            }
            catch(Exception error)
            {QuarantineS3Acknowledgement(plan.Request.OperationId,error);throw new S3CommittedRecoveryRequired(plan.Request.OperationId,receipt?.Replayed??false,error);}
        }
        void PublishS3AcknowledgedState(Guid operation,S3EventCommitResult result,S3Realm realm,IDictionary<string,long> documentVersions,
            S3AcknowledgementScope[] scope,WorldTransaction request=null,S3Work work=null)
        {
            // Полная проверка/подготовка всех assignments до первой видимой RAM записи; ни Unity hooks, ни I/O.
            if(result.Characters.Count!=result.Versions.Count||result.Characters.Any(p=>p.Key!=p.Value.CharacterId||!result.Versions.TryGetValue(p.Key,out long version)||version<=0))
                throw new InvalidDataException("S3_ACK_STATE_VERSION_SET");
            if(scope.Any(s=>s.Session.Character!=s.Character))throw new InvalidDataException("S3_ACK_SESSION_CHARACTER_CHANGED");
            var targets=sessions.Values.Concat(scope.Select(s=>s.Session)).Where(s=>s!=null&&result.Characters.ContainsKey(s.Character)).Distinct().ToArray();
            bool newUnownedSession=work?.Request==null&&targets.Any(s=>!scope.Any(c=>ReferenceEquals(c.Session,s)));
            var assignments=new List<KeyValuePair<Session,S3AcknowledgedState>>();
            foreach(var session in targets)
            {
                var next=result.Characters[session.Character];long version=result.Versions[session.Character];var original=scope.FirstOrDefault(s=>ReferenceEquals(s.Session,session));
                if(session.State==null||session.State.CharacterId!=session.Character||session.Version>version||session.Version<0)
                    throw new InvalidDataException("S3_ACK_ONLINE_VERSION_FENCE");
                Guid expectedBody=original?.Body??scope.FirstOrDefault(s=>s.Session.Character==session.Character)?.Body??next.BodyId;
                if(work!=null&&work.Before.TryGetValue(session.Character,out var before))expectedBody=ExpeditionState.Decode(before).BodyId;
                bool sameVersion=session.Version==version;
                if(sameVersion?session.State.BodyId!=next.BodyId:session.State.BodyId!=expectedBody)
                    throw new InvalidDataException("S3_ACK_ONLINE_BODY_FENCE");
                if(original!=null&&session.Version!=original.Version&&!sameVersion)
                    throw new InvalidDataException("S3_ACK_ONLINE_GENERATION_CHANGED");
                if(request!=null&&!sameVersion&&session.Version>request.Characters.Single(c=>c.CharacterId==session.Character).ExpectedVersion)
                    throw new InvalidDataException("S3_ACK_ONLINE_REQUEST_VERSION");
                bool detector=next.HandsId!=Guid.Empty&&next.HandsId==next.DetectorId&&next.DetectorChargeSeconds>0;var acceptedRealm=realm??s3Realm;
                if(S4WorldEnabled&&acceptedRealm?.Zone!=null)detector=detector&&acceptedRealm.Zone.Bodies.TryGetValue(next.BodyId,out var zoneBody)&&zoneBody.DetectorActive;
                if(work?.Request!=null&&!work.Sessions.Contains(session)&&(session.Busy||session.Freezing||HasQueuedCombat(session)))throw new InvalidDataException("S3_ACK_NEW_SESSION_BUSY");
                assignments.Add(new KeyValuePair<Session,S3AcknowledgedState>(session,new S3AcknowledgedState{Operation=operation,State=next,Version=version,Hash=S4DurableWorldFrameCodec.Hash(next.Encode()),Detector=detector,Replayed=result.Replayed,Moved=session.State.BodyId!=next.BodyId||Math.Abs(session.State.X-next.X)>.1f||Math.Abs(session.State.Y-next.Y)>.1f||Math.Abs(session.State.Z-next.Z)>.1f}));
            }
            var versions=new Dictionary<string,long>(s3Versions);
            if(documentVersions!=null)
            {
                foreach(var name in S3DocumentNames){if(!documentVersions.TryGetValue(name,out long version)||version<0)throw new InvalidDataException("S3_ACK_DOCUMENT_VERSIONS");versions[name]=version;}
            }
            else foreach(var name in S3DocumentNames)if(result.EntityVersions.TryGetValue(S3Entity(name),out long version))versions[name]=version;
            if(work!=null&&result.Characters.Keys.Any(id=>!work.Characters.ContainsKey(id)))throw new InvalidDataException("S3_ACK_WORK_WRITE_SET");
            if(realm!=null){s3Realm=realm;if(documentVersions==null)s3WeaponCatalogPending=false;}
            foreach(var pair in versions)s3Versions[pair.Key]=pair.Value;
            s3AcknowledgedEntityVersions=result.EntityVersions;
            if(work!=null){foreach(var pair in result.Characters)work.Characters[pair.Key]=pair.Value;work.S3AcknowledgedAdopted=true;}
            result.Online=assignments.Select(p=>p.Key).ToArray();
            foreach(var pair in assignments)
            {
                var session=pair.Key;var accepted=pair.Value;
                if(work?.Request!=null&&!work.Sessions.Contains(session)){work.Sessions.Add(session);session.Busy=true;}
                session.State=accepted.State;session.Version=accepted.Version;session.Acknowledged=accepted;
                session.SimulationDirty=false;session.NextSnapshot=0;session.DetectorChargedAt=session.CapturedAt;
                session.Detector=accepted.Detector;
            }
            if(newUnownedSession)throw new InvalidDataException("S3_ACK_NEW_SESSION_PUBLICATION_REQUIRES_RECOVERY");
        }
        // Только подтверждённый character readback; без lane/realm/entity cache/vehicle reconciliation.
        // Caller не передаёт State/Version: все значения и новый ACK note выводятся из настоящего store.
        async Task<S3EventCommitResult> ReadbackS3AcknowledgedCharacters(Guid operation,Guid actor,byte[] binding,WorldTransactionResult prior,IEnumerable<Session> retained)
        {
            var retainedSessions=(retained??Array.Empty<Session>()).Where(s=>s!=null).Distinct().ToArray();
            var entryScope=CaptureS3AcknowledgementScope(retainedSessions.Select(s=>s.Character),retainedSessions);
            try
            {
                if(operation==Guid.Empty||actor==Guid.Empty||binding==null)throw new InvalidDataException("S3_READBACK_OPERATION_SCOPE");
                prior=prior??await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);
                if(prior==null||prior.ActorCharacterId!=actor||!prior.Result.SequenceEqual(binding)||prior.Characters.Count<1||prior.Characters.Count>WorldTransaction.MaximumCharacters||
                    prior.Characters.Any(c=>c.Id==Guid.Empty||c.Version<=0)||prior.Characters.Select(c=>c.Id).Distinct().Count()!=prior.Characters.Count||!prior.Characters.Any(c=>c.Id==actor))
                    throw new InvalidDataException("S3_READBACK_RECEIPT_BINDING");
                var ids=new HashSet<Guid>(prior.Characters.Select(c=>c.Id));
                var scope=entryScope.Where(c=>ids.Contains(c.Character)).Concat(CaptureS3AcknowledgementScope(ids,retainedSessions)).GroupBy(c=>c.Session).Select(g=>g.First()).ToArray();
                var beforeHashes=scope.ToDictionary(c=>c.Session,c=>c.Session.State==null?null:S4DurableWorldFrameCodec.Hash(c.Session.State.Encode()));
                var result=new S3EventCommitResult{Acknowledged=true,Replayed=true,Operation=operation};var hashes=new Dictionary<Guid,string>();
                foreach(var minimum in prior.Characters)
                {
                    var saved=await store.LoadAsync(worldId,minimum.Id,lifetime.Token);
                    if(saved==null||saved.Version<minimum.Version||saved.Version<=0)throw new InvalidDataException("S3_READBACK_MISSING_OR_OLDER");
                    var bytes=saved.State;var state=ExpeditionState.Decode(bytes);if(state.CharacterId!=minimum.Id||state.BodyId==Guid.Empty)throw new InvalidDataException("S3_READBACK_CHARACTER_BODY");
                    if(S4WorldEnabled&&s3Realm?.Zone!=null)S4ZoneArtifactRules.Bind(state,s3Realm.Zone.LiveSettings);
                    var canonical=state.Encode();if(state.SourceFormat==ExpeditionState.Format&&!canonical.SequenceEqual(bytes))throw new InvalidDataException("S3_READBACK_PERSISTED_BYTES");
                    result.Characters.Add(minimum.Id,state);result.Versions.Add(minimum.Id,saved.Version);hashes.Add(minimum.Id,S4DurableWorldFrameCodec.Hash(canonical));
                }
                if(S4WorldEnabled&&s3Realm?.Zone!=null)foreach(var state in result.Characters.Values)S4ZoneArtifactRules.Bind(state,s3Realm.Zone.LiveSettings);
                var targets=sessions.Values.Concat(scope.Select(c=>c.Session)).Where(s=>s!=null&&ids.Contains(s.Character)).Distinct().ToArray();
                if(scope.Any(c=>c.Session.Character!=c.Character))throw new InvalidDataException("S3_READBACK_SESSION_CHARACTER_CHANGED");
                var assignments=new List<KeyValuePair<Session,S3AcknowledgedState>>();
                foreach(var session in targets)
                {
                    var next=result.Characters[session.Character];long version=result.Versions[session.Character];string hash=hashes[session.Character];
                    if(session.State==null||session.State.CharacterId!=session.Character||session.Version<0||session.Version>version)throw new InvalidDataException("S3_READBACK_VERSION_REWIND");
                    string currentHash=S4DurableWorldFrameCodec.Hash(session.State.Encode());bool alreadyExact=session.Version==version&&session.State.BodyId==next.BodyId&&currentHash==hash;
                    var original=scope.FirstOrDefault(c=>ReferenceEquals(c.Session,session));
                    if(!alreadyExact&&(original==null||session.Version!=original.Version||session.State.BodyId!=original.Body||currentHash!=beforeHashes[session]))
                        throw new InvalidDataException("S3_READBACK_GENERATION_CHANGED");
                    if(session.Version==version&&!alreadyExact)throw new InvalidDataException("S3_READBACK_SAME_VERSION_STATE_MISMATCH");
                    var note=session.Acknowledged;
                    if(note!=null&&(note.Version>version||note.Version==version&&(note.Hash!=hash||note.State.BodyId!=next.BodyId||S4DurableWorldFrameCodec.Hash(note.State.Encode())!=hash)))
                        throw new InvalidDataException("S3_READBACK_ACK_PROOF_MISMATCH");
                    bool detector=next.HandsId!=Guid.Empty&&next.HandsId==next.DetectorId&&next.DetectorChargeSeconds>0;
                    if(S4WorldEnabled&&s3Realm?.Zone!=null)detector=detector&&s3Realm.Zone.Bodies.TryGetValue(next.BodyId,out var body)&&body.DetectorActive;
                    assignments.Add(new KeyValuePair<Session,S3AcknowledgedState>(session,new S3AcknowledgedState{Operation=operation,State=next,Version=version,Hash=hash,Detector=detector,Replayed=true}));
                }
                // Все stored bytes/minimum versions и все online fences уже проверены. Только RAM assignments.
                result.Online=assignments.Select(p=>p.Key).ToArray();
                foreach(var pair in assignments)
                {
                    var session=pair.Key;var note=pair.Value;session.State=note.State;session.Version=note.Version;session.Acknowledged=note;
                    session.SimulationDirty=false;session.NextSnapshot=0;session.DetectorChargedAt=session.CapturedAt;session.Detector=note.Detector;
                }
                return result;
            }
            catch(S3CommittedRecoveryRequired){throw;}
            catch(Exception error){QuarantineS3Acknowledgement(operation,error);throw new S3CommittedRecoveryRequired(operation,true,error);}
        }
        bool IsS3AcknowledgedAcceptance(Session session,ExpeditionState state,long version)
        {
            if(s3AcknowledgementQuarantined)throw new S3CommittedRecoveryRequired(session.Acknowledged?.Operation??Guid.Empty,session.Acknowledged?.Replayed??false,new InvalidOperationException("S3_ACK_QUARANTINED"));
            var accepted=session.Acknowledged;if(accepted==null||version>accepted.Version)return false;
            if(version!=accepted.Version||session.Version!=version||!ReferenceEquals(state,accepted.State)||!ReferenceEquals(session.State,state)||S4DurableWorldFrameCodec.Hash(state.Encode())!=accepted.Hash)
                throw new InvalidDataException("S3_ACK_ACCEPT_STATE_MISMATCH");
            return true;
        }
        void QuarantineS3Acknowledgement(Guid operation,Exception error)
        {
            // Флаги/RAM fence раньше fallible shutdown/presentation; busy/lane/physics ownership не снимается.
            s3AcknowledgementQuarantined=true;s3Ready=false;s4WorldEditQuarantined=true;s4WorldFailed=true;s4FrameQuarantined=true;stopping=true;
            foreach(var session in sessions.Values.ToArray())
            {
                session.Busy=true;session.Freezing=true;
                try{session.Authority?.Revoke();}catch(Exception){}
                try{if(session.Player!=null)session.Player.Avatar.StopServerSimulation();}catch(Exception){}
            }
            foreach(var vehicle in s4LiveVehicles.Values.ToArray())if(vehicle!=null)vehicle.Frozen=true;
            try{game.Status="S3_ACKNOWLEDGED_RECOVERY_REQUIRED";}catch(Exception){}
            Debug.LogError("S3_ACKNOWLEDGED_RECOVERY_REQUIRED operation="+operation.ToString("D")+" cause="+error.GetType().Name+" code="+SafeS3BootCode(error)+"; committed receipt retained; no rollback/business retry/pose save");
        }
        void FaultS3AcknowledgedPublication(Guid operation,bool replayed,string phase,S3EventCommitResult accepted)
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if(replayed||s3AcknowledgementFaultUsed||!Debug.isDebugBuild)return;
            string Env(string key)=>Environment.GetEnvironmentVariable(key)??"";
            string Arg(string key){var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,key);return at>=0&&at+1<args.Length?args[at+1]:"";}
            if(Env("DEVGAME_SYNTHETIC_TEST")!="1"||Env("DEVGAME_S4_T4_ACK_FAULT")!="1"||Env("DEVGAME_S3_QA_PURPOSE")!="devgame-s3-qa-v1"||
                worldId==Guid.Empty||worldId.ToString("D")=="75e6925e-44e7-4786-9a25-6cb21ff6f904"||Env("DEVGAME_WORLD_ID")!=worldId.ToString("D")||Env("DEVGAME_SERVER_ID")!=worldId.ToString("D")||Env("DEVGAME_S3_QA_SERVER_ID")!=worldId.ToString("D")||
                (Env("DEVGAME_COMMON_URL")!="http://host.docker.internal:5380"&&Env("DEVGAME_COMMON_URL")!="http://127.0.0.1:5380")||
                !System.Text.RegularExpressions.Regex.IsMatch(Env("DEVGAME_S3_QA_RUN_ID"),"^[0-9a-f]{32}$")||Env("DEVGAME_S3_QA_RUN_ID")==new string('0',32)||
                Env("DEVGAME_S4_T4_ACK_FAULT_OPERATION")!=operation.ToString("D")||operation==Guid.Empty||Env("DEVGAME_S4_T4_ACK_FAULT_PHASE")!=phase||
                Arg("--s4-t4-ack-fault-operation")!=operation.ToString("D")||Arg("--s4-t4-ack-fault-phase")!=phase)return;
            s3AcknowledgementFaultUsed=true;
            var proof=new JObject{["operation"]=operation.ToString("D"),["phase"]=phase,["written"]=new JArray(accepted.Characters.Select(p=>new JObject{["character"]=p.Key.ToString("D"),["version"]=accepted.Versions[p.Key],["stateHash"]=S4DurableWorldFrameCodec.Hash(p.Value.Encode()),["online"]=accepted.Online.Count(s=>s.Character==p.Key)})),["onlineRAMMatches"]=accepted.Online.All(s=>ReferenceEquals(s.State,accepted.Characters[s.Character])&&s.Version==accepted.Versions[s.Character])};
            Debug.Log("S4_T4_ACK_FAULT_AFTER_ADOPTION "+proof.ToString(Newtonsoft.Json.Formatting.None));
            throw new InvalidOperationException("S4_T4_ACK_PUBLICATION_INJECTED");
#endif
        }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        bool s3AcknowledgementFaultUsed;
#endif
        void SendS3AcknowledgedTerminal(Session actor,Guid operation,JObject request,S3Work work,bool replayed,string message)
        {
            var reply=new JObject{["operation"]=operation.ToString("D"),["accepted"]=true,["outcome"]="committed",["replayed"]=replayed,["deliveryPending"]=true,["message"]=message??"Действие сохранено миром"};
            try{SendS3(actor,S4WorldEditReply(request,operation,reply,"Accepted",work));}
            catch(Exception){try{SendS3(actor,reply);}catch(Exception error){Debug.LogWarning("S3_ACKNOWLEDGED_DELIVERY_PENDING "+error.GetType().Name);}}
        }
    }
}
