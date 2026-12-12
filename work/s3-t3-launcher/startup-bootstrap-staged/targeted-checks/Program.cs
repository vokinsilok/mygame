using System.Diagnostics;
using System.Reflection;
using DevGame.Launcher;
var method=typeof(S1GameBridge).GetMethod("ObserveBootstrap",BindingFlags.Instance|BindingFlags.NonPublic)!;
var field=typeof(S1GameBridge).GetField("bootstrapClock",BindingFlags.Instance|BindingFlags.NonPublic)!;
string Observe(S1GameBridge b,string? kind=null)=>(string)method.Invoke(b,new object?[]{kind})!.ToString()!;
void Need(bool ok,string code){if(!ok)throw new Exception(code);}
var normal=new S1GameBridge(null!,_=>{});var expired=new S1GameBridge(null!,_=>{});
((Stopwatch)field.GetValue(normal)!).Start();((Stopwatch)field.GetValue(expired)!).Start();
Need(Observe(normal)=="AwaitingBootstrap","WAIT_FOR_FIRST_PACKET");
foreach(var kind in new[]{"unknown","select","admission"})Need(Observe(normal,kind)=="AwaitingBootstrap","NON_READY_KINDS_CANNOT_BOOTSTRAP");
await Task.Delay(12100);
Need(Observe(normal,"pong")=="Ready","VALID_PACKET_AFTER_OLD_RUNTIME10_BEFORE_STARTUP30_ACCEPTED");
Need(Observe(normal,"catalog")=="Ready","READY_REMAINS_READY");
await Task.Delay(18100);
Need(Observe(expired,"pong")=="Expired","LATE_PONG_REJECTED");
((Stopwatch)field.GetValue(expired)!).Restart();
Need(Observe(expired,"catalog")=="Expired","EXPIRY_LATCHED_EVEN_IF_CLOCK_RESTARTED");
Console.WriteLine("BOOTSTRAP_TARGETED_BOUNDARIES_PASS earlyUnknown3 after12sReady after30sExpired latched actualBuiltAssembly noNetwork noGame");
