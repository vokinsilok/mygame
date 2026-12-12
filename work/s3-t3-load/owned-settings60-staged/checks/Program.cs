using System.Diagnostics;
using System.Security.Cryptography;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
static class Checks {
 static readonly Guid World=new("8c602664-a183-4e3e-8b49-37dc65132e67"),Actor=new("11111111-2222-3333-4444-555555555555");
 static int cases,successes,errors;
 static string Json(object x)=>JsonConvert.SerializeObject(x);
 static void Need(bool b,string m){if(!b)throw new Exception(m);}
 static S3AdministrationState Admin()=>S3Administration.Create(World,Actor);
 static S3SocietySettings Society(){var s=new S3SocietySettings{ServerId=World,DocumentsDistance=2.125f,PersonalNoteLimit=137};s.Eligibility.Add(Actor,new S3SocietyEligibility{ServerId=World,Level=15,RegistrarReputation=124,PlayedSeconds=45678,IntroductoryChainCompleted=true,CompletedQuests=new(){"zastava-supply","zastava-workshop"},DiscoveredPlaces=new(){"road","backup"},Reputation=new(){{"registrar",124}}});s.FactionEntranceIds.Add("custom-faction");return s;}
 static S3StorageSettings Storage(){var s=S3StorageRules.CreateDefaultSettings(World,Society());s.Entrances[0].Interior.Y=.09f;s.SafeExits.Add(Actor,new S3StoragePoint{X=4.125f,Y=.09f,Z=-8});s.TravelReservations.Add(Actor,new S3StorageTravelReservation{ActorId=Actor,OperationId=Actor,RouteId="camp-road",DestinationId="backup",ExpiresUnixSeconds=1794260000});s.RoomSlots=new[]{4,9,14};return s;}
 static S3SpawnSettings Spawn(){var s=S3SpawnRules.CreateDefaultSettings(World);s.Society=Society();s.Points[0].X=7.125f;s.Points[0].Y=.09f;s.MaximumPersonalRights=4096;s.MaximumGroupRights=1024;s.MaximumKitIssues=2048;return s;}
 static (string result,string error) Call<T>(Func<T,S3AdministrationState,T> apply,T p,S3AdministrationState a){try{return(Json(apply(p,a)),null);}catch(Exception e){return(null,e.GetType().FullName+":"+e.Message);}}
 static void Compare<T>(string name,Func<T> factory,Func<T,S3AdministrationState,T> baseline,Func<T,S3AdministrationState,T> candidate,Func<T,S3AdministrationState,T> owned,S3AdministrationState admin){
  var a=factory();var b=factory();var c=factory();string aj=Json(a),bj=Json(b),adminBefore=Json(admin);var x=Call(baseline,a,admin);var y=Call(candidate,b,admin);var z=Call(owned,c,admin);Need(x==y&&y==z,"FULL_DTO_OR_ERROR_ORDER_"+name);Need(Json(a)==aj&&Json(b)==bj,"IMMUTABLE_PUBLIC_API_"+name);Need(Json(admin)==adminBefore,"ADMIN_MUTATED_"+name);cases++;if(x.error==null){successes++;Need(object.ReferenceEquals(owned(factory(),admin),null)==false,"OWNED_NULL");}else errors++;
 }
 static void All(S3AdministrationState a,string tag){Compare(tag+"-society",Society,BaselineLiveConfiguration.ApplySociety,CandidateLiveConfiguration.ApplySociety,CandidateLiveConfiguration.ApplySocietyOwned,a);Compare(tag+"-storage",Storage,BaselineLiveConfiguration.ApplyStorage,CandidateLiveConfiguration.ApplyStorage,CandidateLiveConfiguration.ApplyStorageOwned,a);Compare(tag+"-spawn",Spawn,BaselineLiveConfiguration.ApplySpawn,CandidateLiveConfiguration.ApplySpawn,CandidateLiveConfiguration.ApplySpawnOwned,a);}
 static object Bench<T>(string name,Func<T> factory,Func<T,S3AdministrationState,T> baseline,Func<T,S3AdministrationState,T> owned){
  var admin=Admin();var rows=new JArray();for(int warm=0;warm<20;warm++){baseline(factory(),admin);owned(factory(),admin);}for(int batch=0;batch<4;batch++)foreach(bool next in batch%2==0?new[]{false,true}:new[]{true,false}){long allocated=GC.GetAllocatedBytesForCurrentThread();var sw=Stopwatch.StartNew();for(int i=0;i<300;i++)GC.KeepAlive((next?owned:baseline)(factory(),admin));sw.Stop();rows.Add(new JObject{["owned"]=next,["iterations"]=300,["elapsed_ms"]=sw.Elapsed.TotalMilliseconds,["allocated_bytes_current_thread"]=GC.GetAllocatedBytesForCurrentThread()-allocated});}return new JObject{["kind"]=name,["runs"]=rows};
 }
 public static int Main(string[] args){try{
  Need(args.Length==1,"EXPLICIT_REPORT");All(Admin(),"default");foreach(var d in BaselineLiveConfiguration.Definitions)foreach(var v in new[]{d.Minimum,d.Maximum}){var a=Admin();a.Values[d.Key]=v;All(a,d.Key+":"+v);}
  var wrong=Admin();wrong.ServerId=Guid.NewGuid();All(wrong,"wrong-world");All(null,"null-admin");
  Compare("null-society",()=> (S3SocietySettings)null,BaselineLiveConfiguration.ApplySociety,CandidateLiveConfiguration.ApplySociety,CandidateLiveConfiguration.ApplySocietyOwned,Admin());
  Compare("null-storage",()=> (S3StorageSettings)null,BaselineLiveConfiguration.ApplyStorage,CandidateLiveConfiguration.ApplyStorage,CandidateLiveConfiguration.ApplyStorageOwned,Admin());
  Compare("null-spawn",()=> (S3SpawnSettings)null,BaselineLiveConfiguration.ApplySpawn,CandidateLiveConfiguration.ApplySpawn,CandidateLiveConfiguration.ApplySpawnOwned,Admin());
  Compare("bad-storage-geometry",()=>{var p=Storage();p.Entrances[0].Radius=-1;return p;},BaselineLiveConfiguration.ApplyStorage,CandidateLiveConfiguration.ApplyStorage,CandidateLiveConfiguration.ApplyStorageOwned,Admin());
  Compare("bad-spawn-kit",()=>{var p=Spawn();p.Kits[0].Items[0].Quantity=0;return p;},BaselineLiveConfiguration.ApplySpawn,CandidateLiveConfiguration.ApplySpawn,CandidateLiveConfiguration.ApplySpawnOwned,Admin());
  Compare("bad-society-distance",()=>{var p=Society();p.DocumentsDistance=float.NaN;return p;},BaselineLiveConfiguration.ApplySociety,CandidateLiveConfiguration.ApplySociety,CandidateLiveConfiguration.ApplySocietyOwned,Admin());
  var input=Storage();var nested=input.Society;var geometry=input.Entrances[0].Interior;var first=CandidateLiveConfiguration.ApplyStorageOwned(input,Admin());var second=CandidateLiveConfiguration.ApplyStorageOwned(Storage(),Admin());Need(ReferenceEquals(input,first)&&ReferenceEquals(nested,first.Society)&&ReferenceEquals(geometry,first.Entrances[0].Interior),"OWNED_GRAPH_NOT_REPLACED");string secondBefore=Json(second);first.Entrances[0].Interior.X+=10;first.SafeExits[Actor].X+=10;first.RoomSlots[0]++;first.Society.Eligibility[Actor].CompletedQuests.Add("changed-only-first");Need(Json(second)==secondBefore,"PROPOSALS_SHARED_MUTABLE_CHILD");
  var benches=new JArray{JToken.FromObject(Bench("society",Society,BaselineLiveConfiguration.ApplySociety,CandidateLiveConfiguration.ApplySocietyOwned)),JToken.FromObject(Bench("storage",Storage,BaselineLiveConfiguration.ApplyStorage,CandidateLiveConfiguration.ApplyStorageOwned)),JToken.FromObject(Bench("spawn",Spawn,BaselineLiveConfiguration.ApplySpawn,CandidateLiveConfiguration.ApplySpawnOwned))};
  var report=new JObject{["status"]="ACTUAL_SOURCE_BASELINE_AND_CANDIDATE_FULL_DTO_ERROR_AND_OWNERSHIP_EQUIVALENT",["cases"]=cases,["success_cases"]=successes,["same_error_cases"]=errors,["immutable_public_inputs_and_administration"]=true,["owned_root_and_nested_graph_preserved"]=true,["independent_proposals_geometry_reservation_arrays_and_eligibility"]=true,["source_aliasing_only_class_names"]=true,["benchmarks"]=benches,["offline_dotnet_not_Unity_or_capacity_PASS"]=true};
  using var file=new FileStream(args[0],FileMode.CreateNew);using var writer=new StreamWriter(file);writer.WriteLine(report.ToString(Formatting.Indented));Console.WriteLine($"PASS {cases} cases ({successes} exactDTO/{errors} identical errors),3x4paired benchmarks");return 0;
 }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+": "+e.Message);return 1;}}
}
