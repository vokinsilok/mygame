using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

public partial class GateExperiment
{
    sealed class Context:SynchronizationContext
    {
        readonly Queue<(SendOrPostCallback callback,object state)> queue;
        public Context():this(new Queue<(SendOrPostCallback,object)>()){}
        Context(Queue<(SendOrPostCallback,object)> queue){this.queue=queue;}
        public override SynchronizationContext CreateCopy()=>new Context(queue);
        public override void Post(SendOrPostCallback callback,object state){lock(queue)queue.Enqueue((callback,state));}
        public void DelayedTasks()
        {
            (SendOrPostCallback callback,object state)[] work;
            lock(queue){work=queue.ToArray();queue.Clear();}
            foreach(var row in work)row.callback(row.state);
        }
    }
    sealed class Engine
    {
        public int Frame;public long Time;public Action ClockHook;
        public readonly Context Context=new Context();
        public Engine(){SynchronizationContext.SetSynchronizationContext(Context);}
        public long Clock(){var hook=ClockHook;ClockHook=null;hook?.Invoke();return Time;}
        public S3MainThreadLane Lane()=>new S3MainThreadLane(()=>Frame,Clock,1000);
        public void Next(S3MainThreadLane lane){Frame++;Context.DelayedTasks();lane.Tick();}
        public void Finish(S3MainThreadLane lane,IEnumerable<Task> tasks,int maximum=2000)
        {
            var all=tasks.ToArray();for(int i=0;i<maximum&&all.Any(t=>!t.IsCompleted);i++)Next(lane);
            Need(all.All(t=>t.IsCompleted),"TASKS_STRANDED");foreach(var task in all)task.GetAwaiter().GetResult();
        }
    }
    static readonly Dictionary<string,object> Results=new();static int Checks;
    static void Need(bool value,string code){Checks++;if(!value)throw new InvalidOperationException(code);}
    static void Owner(S3MainThreadLane lane)=>lane.WaitAsync(CancellationToken.None).GetAwaiter().GetResult();
    static void NoOwner(S3MainThreadLane lane)
    {bool failed=false;try{lane.ReleaseInline();}catch(InvalidOperationException e){failed=e.Message=="S3_LANE_RELEASE_WITHOUT_OWNER";}Need(failed,"RELEASE_WITHOUT_PERMIT_NOT_REJECTED");}
    static async Task Work(S3MainThreadLane lane,int id,List<int> seen,Action body=null,CancellationToken token=default,List<int> canceled=null)
    {
        bool acquired=false;
        try{await lane.WaitAsync(token);acquired=true;seen.Add(id);body?.Invoke();}
        catch(OperationCanceledException){canceled?.Add(id);}
        finally{if(acquired)lane.ReleaseInline();}
    }
    static void FifoBudget()
    {
        var e=new Engine();var lane=e.Lane();lane.Tick();Owner(lane);var seen=new List<int>();int active=0,maxActive=0;
        var jobs=Enumerable.Range(1,101).Select(i=>Work(lane,i,seen,()=>{active++;maxActive=Math.Max(maxActive,active);Need(active==1,"MULTIPLE_OWNERS");e.Time++;active--;})).ToArray();
        lane.ReleaseInline();Need(seen.SequenceEqual(Enumerable.Range(1,32)),"FIRST_FRAME_BUDGET");
        for(int i=0;i<10;i++)lane.Tick();Need(seen.Count==32,"SAME_FRAME_REPUMP_RESET_BUDGET");
        var barger=Work(lane,102,seen,()=>e.Time++);Need(!barger.IsCompleted&&seen.Count==32,"BARGED_RESERVED_LANE");
        e.Finish(lane,jobs.Append(barger));Need(seen.SequenceEqual(Enumerable.Range(1,102))&&maxActive==1,"FIFO_OR_OWNER");NoOwner(lane);
        Results["fifo_budget_no_barge"]=new{owners=seen.Count,frames=e.Frame,maxActive};
    }
    static void MultiplePumpsSameFrame()
    {
        var e=new Engine();var lane=e.Lane();var seen=new List<int>();Owner(lane);
        var a=Work(lane,1,seen,()=>e.Time+=12);var b=Work(lane,2,seen,()=>e.Time+=12);lane.ReleaseInline();Need(a.IsCompleted&&b.IsCompleted,"FIRST_TWO");
        Owner(lane);var c=Work(lane,3,seen,()=>e.Time+=12);var d=Work(lane,4,seen,()=>e.Time+=12);lane.ReleaseInline();
        Need(c.IsCompleted&&!d.IsCompleted&&seen.SequenceEqual(new[]{1,2,3}),"BUDGET_NOT_SHARED_ACROSS_PUMPS");Need(e.Time==36,"EXPECTED_SINGLE_OWNER_OVERSHOOT_NOT_EXERCISED");lane.Tick();Need(!d.IsCompleted,"SAME_FRAME_TICK_RESET");
        e.Next(lane);Need(d.IsCompleted&&seen.SequenceEqual(new[]{1,2,3,4}),"NEXT_FRAME_DRAIN");Results["shared_budget_multiple_pumps"]=new{thresholdMs=32,completedWorkBeforeYieldMs=36,singleOwnerOvershootAllowed=true};
    }
    static void Trampoline()
    {
        var e=new Engine();var lane=e.Lane();Owner(lane);var seen=new List<int>();var depths=new List<int>();int active=0;
        var jobs=Enumerable.Range(0,10000).Select(i=>Work(lane,i,seen,()=>{Need(++active==1,"TRAMPOLINE_MULTI_OWNER");if(i<2||i==32||i==100||i==9999)depths.Add(new StackTrace().FrameCount);active--;})).ToArray();
        lane.ReleaseInline();e.Finish(lane,jobs);Need(seen.SequenceEqual(Enumerable.Range(0,10000)),"TRAMPOLINE_FIFO");Need(depths.Max()-depths.Min()<8,"RECURSIVE_STACK_GROWTH");
        Results["ten_thousand_sync_release"]=new{owners=seen.Count,depths};
    }
    static void Cancellation()
    {
        var e=new Engine();var lane=e.Lane();using var before=new CancellationTokenSource();before.Cancel();Need(lane.WaitAsync(before.Token).IsCanceled,"CANCEL_BEFORE_ENQUEUE");NoOwner(lane);
        Owner(lane);using var queued=new CancellationTokenSource();var seen=new List<int>();var canceled=new List<int>();
        var a=Work(lane,1,seen,token:queued.Token,canceled:canceled);var b=Work(lane,2,seen);Task.Run(()=>queued.Cancel()).GetAwaiter().GetResult();lane.ReleaseInline();e.Finish(lane,new[]{a,b});
        Need(seen.SequenceEqual(new[]{2})&&canceled.SequenceEqual(new[]{1}),"QUEUED_CANCEL_OR_RELEASED_OTHER_OWNER");NoOwner(lane);
        Owner(lane);using var race=new CancellationTokenSource();seen.Clear();canceled.Clear();
        a=Work(lane,3,seen,token:race.Token,canceled:canceled);b=Work(lane,4,seen);
        e.ClockHook=()=>Task.Run(()=>race.Cancel()).GetAwaiter().GetResult();lane.ReleaseInline();e.Finish(lane,new[]{a,b});
        Need(seen.SequenceEqual(new[]{4})&&canceled.SequenceEqual(new[]{3}),"CANCEL_SELECTED_TICKET_GRANT_RACE");NoOwner(lane);
        Owner(lane);using var after=new CancellationTokenSource();var release=new TaskCompletionSource<bool>();bool acquired=false,second=false;
        async Task Hold(){await lane.WaitAsync(after.Token);acquired=true;try{await release.Task;}finally{lane.ReleaseInline();}}
        async Task Next(){await lane.WaitAsync(CancellationToken.None);try{second=true;}finally{lane.ReleaseInline();}}
        var first=Hold();var next=Next();lane.ReleaseInline();Need(acquired&&!second,"HOLDER_NOT_ACQUIRED");Task.Run(()=>after.Cancel()).GetAwaiter().GetResult();
        e.Context.DelayedTasks();Need(!first.IsCompleted&&!next.IsCompleted&&!second,"CANCEL_AFTER_GRANT_REVOKED_OWNER");release.TrySetResult(true);e.Finish(lane,new[]{first,next});Need(second,"NEXT_OWNER_LOST");
        Results["cancel_before_queued_grant_race_after_grant"]=true;
    }
    static void DeferredReservation()
    {
        var e=new Engine();var lane=e.Lane();Owner(lane);lane.Release();var seen=new List<int>();var job=Work(lane,1,seen);
        Need(!job.IsCompleted,"EMPTY_DEFERRED_RELEASE_BARGED");for(int i=0;i<10;i++)lane.Tick();Need(!job.IsCompleted,"DEFERRED_REENTERED_SAME_FRAME");e.Next(lane);Need(job.IsCompleted,"DEFERRED_NOT_DRAINED");
        Owner(lane);var eventDone=new List<int>();async Task Event(){await lane.WaitAsync(CancellationToken.None);eventDone.Add(2);lane.Release();}
        var ev=Event();job=Work(lane,3,eventDone);lane.ReleaseInline();Need(ev.IsCompleted&&!job.IsCompleted&&eventDone.SequenceEqual(new[]{2}),"REENTRANT_EVENT_RELEASE_IGNORED_YIELD");
        e.Next(lane);Need(job.IsCompleted&&eventDone.SequenceEqual(new[]{2,3}),"EVENT_YIELD_ORDER");Results["deferred_empty_and_reentrant_yield"]=true;
    }
    static bool Publication(bool unsafeInline)
    {
        var e=new Engine();var lane=e.Lane();var database=new TaskCompletionSource<bool>();int realm=0,state=0;bool mixed=false,viewed=false;
        async Task<int> Commit(){await lane.WaitAsync(CancellationToken.None);try{await database.Task;realm=1;return 1;}finally{if(unsafeInline)lane.ReleaseInline();else lane.Release();}}
        async Task Caller(){int result=await Commit();state=result;}
        async Task View(){await lane.WaitAsync(CancellationToken.None);try{viewed=true;mixed=realm!=state;}finally{lane.ReleaseInline();}}
        SynchronizationContext.SetSynchronizationContext(e.Context.CreateCopy());var caller=Caller();SynchronizationContext.SetSynchronizationContext(e.Context);var view=View();
        database.TrySetResult(true);Need(!viewed,"VIEW_BEFORE_DATABASE_RESUME");e.Next(lane);
        if(!unsafeInline)Need(!viewed,"VIEW_BEFORE_POSTSTATE_PUBLICATION");
        e.Finish(lane,new[]{caller,view});Need(viewed&&state==1&&realm==1,"PUBLICATION_CASE_NOT_EXERCISED");return mixed;
    }
    static void CloseAndThread()
    {
        var e=new Engine();var lane=e.Lane();bool rejected=Task.Run(()=>{try{lane.WaitAsync(CancellationToken.None);return false;}catch(InvalidOperationException x){return x.Message=="S3_LANE_MAIN_CONTEXT_REQUIRED";}}).GetAwaiter().GetResult();
        Need(rejected,"UNBOUND_OFFTHREAD_NOT_REJECTED");Owner(lane);
        rejected=Task.Run(()=>{var previous=SynchronizationContext.Current;SynchronizationContext.SetSynchronizationContext(e.Context.CreateCopy());try{lane.WaitAsync(CancellationToken.None);return false;}catch(InvalidOperationException x){return x.Message=="S3_LANE_MAIN_THREAD_REQUIRED";}finally{SynchronizationContext.SetSynchronizationContext(previous);}}).GetAwaiter().GetResult();Need(rejected,"BOUND_OFFTHREAD_NOT_REJECTED");
        var seen=new List<int>();var canceled=new List<int>();using var lifetime=new CancellationTokenSource();var jobs=Enumerable.Range(0,40).Select(i=>Work(lane,i,seen,token:lifetime.Token,canceled:canceled)).ToArray();
        lifetime.Cancel();lane.Close();e.Context.DelayedTasks();lane.ReleaseInline();e.Finish(lane,jobs);Need(seen.Count==0&&canceled.Count==40,"LIFETIME_CLOSE_OWNER_LEAK");Need(lane.WaitAsync(CancellationToken.None).IsCanceled,"ACQUIRE_AFTER_CLOSE");for(int i=0;i<4;i++)e.Next(lane);NoOwner(lane);
        var other=e.Lane();Owner(other);var never=Work(other,1,seen);other.Release();other.Close();e.Finish(other,new[]{never});for(int i=0;i<4;i++)e.Next(other);Need(!seen.Any(),"TICK_AFTER_CLOSE_GRANTED_TICKET");
        Results["lifetime_close_reserved_tick_and_thread_guards"]=true;
    }
    public static int Main()
    {
        var previous=SynchronizationContext.Current;
        try
        {
            FifoBudget();MultiplePumpsSameFrame();Trampoline();Cancellation();DeferredReservation();
            bool negative=Publication(true),safe=Publication(false);Need(negative&&!safe,"EVENT_PUBLICATION_COUNTEREXAMPLE_NOT_DISTINGUISHED");Results["event_publication_unsafe_control_vs_deferred"]=new{unsafeObservedMixed=negative,deferredObservedMixed=safe};CloseAndThread();ProductionBridgePublication();DirectFallback();
            var report=new{status="B0_BUDGET32_SHARED_FRAME_SOFT_BOUND_PROPERTIES_PASS",checks=Checks,cases=Results,limitations=new[]{"Verbatim algorithm under deterministic frame/clock and copyable snapshot-task synchronization context; notUnity runtime","Does not prove actualUnityinline execution, throughput, 500ms framecap,50active,physics,data persistence orT3"}};
            var path=Path.Combine("/Users/vokinsilok/DevGame/work/s3-t3-load/lane-frame-budget32-staged/tests","property-result.json");using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write);JsonSerializer.Serialize(stream,report,new JsonSerializerOptions{WriteIndented=true});Console.WriteLine(JsonSerializer.Serialize(report));return 0;
        }
        catch(Exception error){Console.Error.WriteLine(error.GetType().Name+": "+error.Message);return 1;}
        finally{SynchronizationContext.SetSynchronizationContext(previous);}
    }
}
