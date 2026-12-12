using DevGame.Launcher;
using System.Text.Json;
using System.Runtime.InteropServices;
var folder=args[0];var json=S1PlatformClient.Json;
using var selected=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder,"selected.json")));var d=selected.RootElement;
using var trust=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder,"dev-trust.json")));var t=trust.RootElement;
var comp=d.GetProperty("compatibility").Deserialize<ReleaseCompatibility>(json)!;
if(comp.ProfileRevision!="s1.0.3-dev"||comp.ProfileSha256!="a53a5fba58a621935a9a907e0688c823468b41ec6b5e97407bc2652182f1e4cc")throw new Exception("WRONG_PROFILE");
ReleaseContext Context(string id,string hash)=>new(id,hash,comp,new("macos",RuntimeInformation.ProcessArchitecture==Architecture.Arm64?"arm64":"x86_64"),t.GetProperty("keys").EnumerateObject().ToDictionary(x=>x.Name,x=>x.Value.GetString()!),t.GetProperty("revoked").EnumerateArray().Select(x=>x.GetString()!),t.GetProperty("trust_until").GetInt64(),DateTimeOffset.UtcNow.ToUnixTimeSeconds(),0,new Uri(args[2]),allowDevelopmentLoopback:true);
var current=Context(d.GetProperty("release_id").GetString()!,d.GetProperty("payload_sha256").GetString()!);
var old=File.ReadAllBytes(Path.Combine(folder,"s1.0.2-dev-macos-r7/manifest.json"));using var oldDoc=JsonDocument.Parse(old);var payload=oldDoc.RootElement.GetProperty("payload").GetString()!;var raw=Convert.FromBase64String(payload.Replace('-','+').Replace('_','/')+new string('=',(4-payload.Length%4)%4));var hash=InstallCheck.Hash(raw);
try{ReleaseVerifier.Verify(old,Context("s1.0.2-dev-macos-r7",hash));throw new Exception("OLD_PROFILE_ACCEPTED");}catch(InstallException ex){Console.WriteLine("PASS old r7 exact signed payload rejected by current .3 compatibility: "+ex.Code);}
using var ct=new CancellationTokenSource(TimeSpan.FromMinutes(4));var store=new InstallStore(args[1],()=>current,32L*1024*1024*1024);using var installed=await store.InstallAsync(current,ct.Token);await installed.RevalidateAsync(ct.Token);Console.WriteLine("PASS actual .3 r8 signed install + pre-spawn revalidation");
