using System.Text.Json;
using System.Security.Cryptography;
using System.Threading.Tasks;
class Flag{public bool Value;}
class S1Player{public ulong OwnerClientId=7;public Flag S3ControlBlocked=new(),ArrivalSelectionAllowed=new();}
class AuthorityWindow{public bool Active=true;public bool IsActive(double t)=>Active;}
static class Time{public static double realtimeSinceStartupAsDouble=0;}
class State{public Guid BodyId=Guid.NewGuid();}
class Session{public bool Busy,Closing;public S1Player Player=new();public AuthorityWindow Authority=new();public State State=new();public Guid Character=Guid.NewGuid();public object Pending,SurvivalJob;}
class S2ActionJob{public Guid Operation=Guid.NewGuid(),Request,Item=Guid.NewGuid();public S2Action Action=S2Action.Use;public ulong Target=ulong.MaxValue;public S2BodyPart Part=S2BodyPart.Chest;}
class WorldTransactionResult{public Guid ActorCharacterId;public byte[] Result;}
class Store{public int Calls;public TaskCompletionSource<WorldTransactionResult> Read=new(TaskCreationOptions.RunContinuationsAsynchronously);public Task<WorldTransactionResult> LoadWorldOperationAsync(Guid w,Guid op,CancellationToken token){Calls++;return Read.Task;}}
partial class Harness{
 bool stopping=false,combat=false;Guid worldId=Guid.NewGuid();CancellationTokenSource lifetime=new();Store store=new();Dictionary<ulong,Session> sessions=new();public List<(Guid op,bool rejected)> Acks=new();public List<string> Messages=new();public int Began,Closed;public bool BeginBusy;public S2ActionJob LastBegan;
 bool HasQueuedCombat(Session s)=>combat;
 void TraceSurvivalQa(string p,S1Player player,string op,int action){}
 void Say(Session s,string text)=>Messages.Add(text);
 void AckS3UiAction(Session s,Guid op,S2Action action,bool rejected)=>Acks.Add((op,rejected));
 void Close(ulong client,Session s){Closed++;s.Closing=true;}
 void BeginSurvivalJob(Session s,S2ActionJob job){Began++;BeginBusy=s.Busy;LastBegan=job;}
 static void Need(bool ok,string code){if(!ok)throw new Exception(code);}
 static List<object> cases=new();
 static (Harness h,Session s,S2ActionJob j) Fresh(){var h=new Harness();var s=new Session();h.sessions.Add(s.Player.OwnerClientId,s);var j=new S2ActionJob();j.Request=j.Operation;return(h,s,j);}
 static WorldTransactionResult Receipt(Session s,S2ActionJob j)=>new(){ActorCharacterId=s.Character,Result=SurvivalReceipt(j,"Сохранённый результат")};
 static async Task Case(string name,Func<Task> run){await run();cases.Add(new{ name,passed=true});}
 static async Task Resolve(Harness h,Session s,S2ActionJob j,WorldTransactionResult result,Action during=null){var task=h.ResolveItemSurvivalIntent(s,j);Need(s.Busy,"LOOKUP_OWNS_BUSY");during?.Invoke();h.store.Read.SetResult(result);await task;Need(!s.Busy,"BUSY_RELEASED");}
 public static async Task<int> Main(string[] args){try{
  Need(args.Length==2,"REPORT_AND_ACTUAL_RECEIPT_INPUT");var raw=File.ReadAllBytes(args[1]);Need(Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant()=="2e7747a5d162da1d1b12b03b69a75735337081f583fc82a62b6650a1fe961a7b","ACTUAL_RECEIPT_PIN");using var doc=JsonDocument.Parse(raw);var real=doc.RootElement.GetProperty("rows").EnumerateArray().Single(x=>x.GetProperty("operation_id").GetString()=="b844af38-36f0-5278-8bb0-7c4c9a47a3a7");
  await Case("actual_committed_food_receipt_without_item_replays_ACK1_without_timer_or_effect",async()=>{var(h,s,j)=Fresh();s.Character=Guid.Parse(real.GetProperty("character_id").GetString());j.Operation=j.Request=Guid.Parse("b844af38-36f0-5278-8bb0-7c4c9a47a3a7");j.Item=Guid.Parse("30c2bfa0-7934-4423-93b4-87be93b21d5b");await Resolve(h,s,j,new(){ActorCharacterId=s.Character,Result=Convert.FromHexString(real.GetProperty("result_hex").GetString())});Need(h.Acks.SequenceEqual(new[]{(j.Request,false)})&&h.Began==0&&h.Closed==0&&h.Messages.Single()=="Порция еды съедена","ACTUAL_MATCHING_REPLAY");});
  await Case("Aid_saved_receipt_needs_no_mutable_item_or_patient",async()=>{var(h,s,j)=Fresh();j.Action=S2Action.Aid;j.Target=13;j.Part=S2BodyPart.LeftArm;await Resolve(h,s,j,Receipt(s,j));Need(h.Acks.Single()==(j.Request,false)&&h.Began==0,"AID_REPLAY");});
  foreach(string mismatch in new[]{"owner","action","item","target","part"})await Case("receipt_"+mismatch+"_mismatch_rejects_without_begin",async()=>{var(h,s,j)=Fresh();var original=Receipt(s,j);if(mismatch=="owner")original.ActorCharacterId=Guid.NewGuid();else{var other=new S2ActionJob{Action=j.Action,Item=j.Item,Target=j.Target,Part=j.Part};if(mismatch=="action")other.Action=S2Action.Aid;if(mismatch=="item")other.Item=Guid.NewGuid();if(mismatch=="target")other.Target=18;if(mismatch=="part")other.Part=S2BodyPart.Head;original.Result=SurvivalReceipt(other,"foreign");}await Resolve(h,s,j,original);Need(h.Acks.Single()==(j.Request,true)&&h.Began==0&&h.Closed==0,"MISMATCH_REJECTED");});
  await Case("new_operation_defers_to_original_begin_after_busy_release_once",async()=>{var(h,s,j)=Fresh();await Resolve(h,s,j,null);Need(h.Began==1&&!h.BeginBusy&&ReferenceEquals(j,h.LastBegan)&&h.Acks.Count==0,"NEW_JOB_DEFERRED");});
  foreach(string change in new[]{"authority","session","player","body","pending","survival","control","arrival","combat"})await Case("suspended_lookup_"+change+"_guard",async()=>{var(h,s,j)=Fresh();Session replacement=null;await Resolve(h,s,j,null,()=>{switch(change){case "authority":s.Authority.Active=false;break;case "session":replacement=new Session{Busy=true};h.sessions[s.Player.OwnerClientId]=replacement;break;case "player":s.Player=new S1Player();break;case "body":s.State.BodyId=Guid.NewGuid();break;case "pending":s.Pending=new();break;case "survival":s.SurvivalJob=new();break;case "control":s.Player.S3ControlBlocked.Value=true;break;case "arrival":s.Player.ArrivalSelectionAllowed.Value=true;break;case "combat":h.combat=true;break;}});Need(h.Began==0,"NO_STALE_BEGIN");Need(replacement==null||replacement.Busy,"REPLACEMENT_SESSION_UNTOUCHED");Need(h.Acks.Count==(change is "body" or "pending" or "survival"?1:0),"GUARD_ACK_SCOPE");});
  await Case("inactive_entry_no_database_read",async()=>{var(h,s,j)=Fresh();s.Authority.Active=false;await h.ResolveItemSurvivalIntent(s,j);Need(h.store.Calls==0&&h.Began==0&&h.Acks.Count==0&&!s.Busy,"INACTIVE_READ_DENIED");});
  await Case("corrupt_receipt_closes_same_active_session_without_ACK_or_begin",async()=>{var(h,s,j)=Fresh();await Resolve(h,s,j,new(){ActorCharacterId=s.Character,Result=new byte[]{1}});Need(h.Closed==1&&h.Began==0&&h.Acks.Count==0,"CORRUPT_RECEIPT_CLOSED");});
  await Case("database_failure_closes_same_active_session_and_releases_busy",async()=>{var(h,s,j)=Fresh();var task=h.ResolveItemSurvivalIntent(s,j);h.store.Read.SetException(new IOException("simulated"));await task;Need(h.Closed==1&&!s.Busy&&h.Began==0,"DATABASE_FAILURE_CLOSED");});
  using var file=new FileStream(args[0],FileMode.CreateNew);await JsonSerializer.SerializeAsync(file,new{status="ACTUAL_EXTRACTED_PREFIX_AND_RECEIPT_METHODS_PASS",cases, actual_receipt_sha256=Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant(), no_Unity_SQL_native_services_or_capacity_PASS=true},new JsonSerializerOptions{WriteIndented=true});Console.WriteLine($"PASS {cases.Count} actual-prefix cases");return 0;
 }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+": "+e.Message);return 1;}}
}
