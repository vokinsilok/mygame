using DevGame.Launcher;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
var root=Path.GetFullPath("work/s1-t1-review/pair");Directory.CreateDirectory(root);File.SetUnixFileMode(root,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
var stopped=Path.Combine(root,"stop");if(File.Exists(stopped))throw new InvalidOperationException("Previous stop marker exists");
using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(10));
using var http=new HttpClient{BaseAddress=new Uri("http://127.0.0.1:5080/"),Timeout=TimeSpan.FromSeconds(10)};
var json=S1PlatformClient.Json;
var descriptor=await http.GetByteArrayAsync("s1/v1/releases/current",deadline.Token);
using var selected=JsonDocument.Parse(descriptor);var d=selected.RootElement;
using var trust=JsonDocument.Parse(File.ReadAllBytes("/Users/vokinsilok/DevGame-local-s1/releases/dev-trust.json"));var t=trust.RootElement;
if(t.GetProperty("channel").GetString()!="TEST_ONLY")throw new InvalidOperationException("TEST_ONLY_REQUIRED");
var comp=d.GetProperty("compatibility").Deserialize<ReleaseCompatibility>(json)!;
if(comp.Protocol!="s1-v1"||comp.ProfileId!="s1"||comp.ProfileRevision!="s1.0.1-dev")throw new InvalidOperationException("PROFILE_INCOMPATIBLE");
var context=new ReleaseContext(d.GetProperty("release_id").GetString()!,d.GetProperty("payload_sha256").GetString()!,comp,new("macos",RuntimeInformation.ProcessArchitecture==Architecture.Arm64?"arm64":"x86_64"),t.GetProperty("keys").EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value.GetString()!),t.GetProperty("revoked").EnumerateArray().Select(x=>x.GetString()!),t.GetProperty("trust_until").GetInt64(),DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Math.Max(t.GetProperty("minimum_sequence").GetInt64(),d.GetProperty("sequence").GetInt64()),http.BaseAddress!,allowDevelopmentLoopback:true);
var store=new InstallStore(Path.Combine(root,"install"),()=>context,32L*1024*1024*1024);
using var install=await store.InstallAsync(context,deadline.Token);
using var platform=new S1PlatformClient(http.BaseAddress!.ToString());
var login="pair_"+Guid.NewGuid().ToString("N")[..16];var password=Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
await platform.Register(login,login+"@example.invalid",password);await platform.Login(login,password);password="";
var statusPath=Path.Combine(root,"status.jsonl");var statusLock=new object();
await using var bridge=new S1GameBridge(platform,message=>{lock(statusLock)File.AppendAllText(statusPath,JsonSerializer.Serialize(new{at=DateTimeOffset.UtcNow,message})+"\n");});
await bridge.StartVerified(install);
var child=(Process)typeof(S1GameBridge).GetField("game",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(bridge)!;
var metadata=new{login,pid=child.Id,account_id=platform.Access!.AccountId,executable=install.Entrypoint,app=Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(install.Entrypoint))),release_id=install.ReleaseId,payload_sha256=install.RuntimePayloadSha256,started_at=DateTimeOffset.UtcNow,deadline_minutes=10};
var meta=Path.Combine(root,"metadata.json");await File.WriteAllTextAsync(meta,JsonSerializer.Serialize(metadata,new JsonSerializerOptions{WriteIndented=true}));File.SetUnixFileMode(meta,UnixFileMode.UserRead|UnixFileMode.UserWrite);
Console.WriteLine(JsonSerializer.Serialize(new{login,pid=child.Id,app=metadata.app,executable=install.Entrypoint}));
try{
 while(bridge.Running&&!File.Exists(stopped))await Task.Delay(500,deadline.Token);
}catch(OperationCanceledException){}
finally{
 await bridge.Stop();await platform.Logout();
 await File.WriteAllTextAsync(Path.Combine(root,"result.json"),JsonSerializer.Serialize(new{stopped_at=DateTimeOffset.UtcNow,child_exited=child.HasExited,stop_marker=File.Exists(stopped),deadline=deadline.IsCancellationRequested}));
}
