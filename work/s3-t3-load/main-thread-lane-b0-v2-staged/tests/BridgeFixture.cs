using System.Text;

public partial class GateExperiment
{
    // Только границы production member. Здесь нет реализации игровых правил/SQL.
    sealed class S3EventCommitResult
    {
        public bool Replayed;
        public Dictionary<Guid,ExpeditionState> Characters;
        public Dictionary<Guid,long> Versions;
    }
    sealed class Session { public Guid Character=Guid.NewGuid();public long Version=7;public ExpeditionState State=new();public S2ActionJob SurvivalJob; }
    sealed class ExpeditionState
    {
        public const int Format=6;public int Published=1;public Craft Craft;
        public byte[] Encode()=>new byte[]{(byte)Published};
        public static ExpeditionState Decode(byte[] state)=>new(){Published=state[0]};
    }
    sealed class Craft { public Guid Id; }
    sealed class S2ActionJob { public Guid BunkerId,Operation,Request;public S2Action Action; }
    enum S2Action { ProfessionalRepair,ProcessNutrition }
    sealed class S3AuthoritativeEvent {}
    sealed class S3Realm {}
    sealed class EntityWrite {}
    sealed class WorldResourceMutation {}
    sealed class CharacterWrite { public CharacterWrite(Guid id,long version,int format,byte[] data){} }
    sealed class WorldTransaction
    {
        public WorldTransaction(Guid world,Guid actor,Guid operation,IEnumerable<CharacterWrite> characters,IEnumerable<EntityWrite> entities,byte[] receipt,WorldResourceMutation mutation){}
    }
    sealed class Stored { public byte[] State=new byte[]{9};public long Version=9; }
    sealed class VersionRow { public Guid Id;public long Version; }
    sealed class Committed { public bool Replayed;public List<VersionRow> Characters=new(); }
    sealed class Store
    {
        public int Loads;public Task<Stored> LoadAsync(Guid world,Guid character,CancellationToken token){Loads++;return Task.FromResult(new Stored());}
    }
    readonly Guid worldId=Guid.NewGuid();readonly CancellationTokenSource lifetime=new();readonly Store store=new();
    Func<Task<S3EventCommitResult>> eventFactory;Task<S3EventCommitResult> lastEventTask;int eventCalls,directCalls;
    Committed directResult;
    S3AuthoritativeEvent SurvivalResultEvent(ExpeditionState before,ExpeditionState after,S2ActionJob job)=>null;
    static byte[] SurvivalReceipt(S2ActionJob job,string message)=>Encoding.UTF8.GetBytes(message);
    static void EditS3JobReservation(S3Realm realm,S2ActionJob job,bool add){}
    Task<Committed> CommitWorldDurableAsync(WorldTransaction raw,CancellationToken token){directCalls++;return Task.FromResult(directResult);}
    Task<S3EventCommitResult> CommitS3EventsAsync(WorldTransaction raw,Dictionary<Guid,ExpeditionState> chars,S3AuthoritativeEvent[] events,Dictionary<Guid,ExpeditionState> before,Action<S3Realm> edit)
    {eventCalls++;return lastEventTask=eventFactory();}

    static void ProductionBridgePublication()
    {
        int cases=0;
        foreach(bool useEvent in new[]{false,true})foreach(bool reserve in new[]{false,true})
        {
            if(!useEvent&&!reserve)continue;
            var fixture=new GateExperiment();var e=new Engine();var lane=e.Lane();
            var database=new TaskCompletionSource<bool>();int realm=0,state=0;bool viewed=false,mixed=false;
            var session=new Session();var next=new ExpeditionState();
            var job=reserve?new S2ActionJob{BunkerId=Guid.NewGuid()}:null;
            async Task<S3EventCommitResult> Commit()
            {
                await lane.WaitAsync(CancellationToken.None);
                try{await database.Task;realm=1;return new S3EventCommitResult{Characters=new(){{session.Character,next}},Versions=new(){{session.Character,8}}};}
                finally{lane.Release();}
            }
            fixture.eventFactory=Commit;
            async Task Caller()
            {
                var actual=fixture.CommitSurvivalResult(session,next,Guid.NewGuid(),"test",job,extraEvent:useEvent?new S3AuthoritativeEvent():null);
                Need(ReferenceEquals(actual,fixture.lastEventTask),"EVENT_TASK_HAS_EXTRA_ASYNC_BRIDGE");
                var result=await actual;state=result.Characters[session.Character].Published;
            }
            async Task View(){await lane.WaitAsync(CancellationToken.None);try{viewed=true;mixed=realm!=state;}finally{lane.ReleaseInline();}}
            SynchronizationContext.SetSynchronizationContext(e.Context.CreateCopy());var caller=Caller();
            SynchronizationContext.SetSynchronizationContext(e.Context);var view=View();
            database.TrySetResult(true);e.Next(lane);Need(!viewed,"VIEW_DURING_EVENT_RETURN");
            e.Finish(lane,new[]{caller,view});
            Need(viewed&&!mixed&&state==1&&realm==1&&fixture.eventCalls==1&&fixture.directCalls==0,"ACTUAL_MEMBER_PUBLICATION_ORDER");cases++;
        }
        Results["actual_complete_production_bridge_member_event_or_reserve"]=new{cases,exactTaskIdentity=true,mixedObserved=false,realUnityRuntime=false};
    }
    static void DirectFallback()
    {
        foreach(bool replay in new[]{false,true})
        {
            var fixture=new GateExperiment();var session=new Session();var next=new ExpeditionState{Published=3};
            fixture.directResult=new Committed{Replayed=replay,Characters=new(){new VersionRow{Id=session.Character,Version=8}}};
            var result=fixture.CommitSurvivalResult(session,next,Guid.NewGuid(),"direct",null).GetAwaiter().GetResult();
            Need(fixture.eventCalls==0&&fixture.directCalls==1,"DIRECT_FALLBACK_BOUNDARY_CHANGED");
            Need(result.Replayed==replay&&result.Versions[session.Character]==(replay?9:8),"DIRECT_FALLBACK_VERSION_REPLAY");
            Need(replay?result.Characters[session.Character].Published==9:ReferenceEquals(result.Characters[session.Character],next),"DIRECT_FALLBACK_POSTSTATE_CHANGED");
            Need(fixture.store.Loads==(replay?1:0),"DIRECT_FALLBACK_RELOAD_CHANGED");
        }
        Results["actual_member_direct_commit_and_replayed_reload"]=true;
    }
}
