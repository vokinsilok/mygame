using DevGame.Launcher;
using System.Text.Json;
using System.Runtime.InteropServices;
if(args[0]=="--retention"){RetentionChecks.Run();return;}
if(args[0]=="--rate-limit"){
 using var client=new S1PlatformClient("http://127.0.0.1:5081/");
 try{await client.Login("synthetic",new string('x',12));throw new Exception("rate limit accepted");}
 catch(InvalidOperationException ex){if(ex.Message!="RATE_LIMITED")throw;Console.WriteLine("PASS actual launcher client handles common429 without JsonException");return;}
}
using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(5));
var json=S1PlatformClient.Json;
using var selected=JsonDocument.Parse(File.ReadAllBytes(args[0]));var d=selected.RootElement;
using var trust=JsonDocument.Parse(File.ReadAllBytes(args[1]));var t=trust.RootElement;
var comp=d.GetProperty("compatibility").Deserialize<ReleaseCompatibility>(json)!;
var keys=t.GetProperty("keys").EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value.GetString()!);
var revoked=t.GetProperty("revoked").EnumerateArray().Select(x=>x.GetString()!).ToArray();
var origin=new Uri("http://127.0.0.1:5081/");
ReleaseContext Context(Dictionary<string,string>? pins=null)=>new(d.GetProperty("release_id").GetString()!,d.GetProperty("payload_sha256").GetString()!,comp,new("macos",RuntimeInformation.ProcessArchitecture==Architecture.Arm64?"arm64":"x86_64"),pins??keys,revoked,t.GetProperty("trust_until").GetInt64(),DateTimeOffset.UtcNow.ToUnixTimeSeconds(),d.GetProperty("sequence").GetInt64(),origin,allowDevelopmentLoopback:true);
var context=Context(); var store=new InstallStore(args[2],()=>context);int checks=0;
void Check(bool valid,string label){if(!valid)throw new Exception(label);Console.WriteLine("PASS "+label);checks++;}
using(var handle=await store.InstallAsync(context,timeout.Token)){
 await handle.RevalidateAsync(timeout.Token);Check(File.Exists(handle.Entrypoint),"signed actual Unity build install and pre-spawn revalidation");
 // Corrupt only isolated QA copy. Author release and owner's install are never edited.
 var victim=handle.Entrypoint;await File.AppendAllTextAsync(victim,"\nT1_SYNTHETIC_TAMPER",timeout.Token);
 try{await handle.RevalidateAsync(timeout.Token);throw new Exception("tamper accepted");}catch(InstallException){Check(true,"installed file tamper blocks pre-spawn capability");}
}
using(var repaired=await store.InstallAsync(context,timeout.Token)){await repaired.RevalidateAsync(timeout.Token);Check(File.Exists(repaired.Entrypoint),"repair restores verified actual Unity build");}
using(var transport=new ReleaseTransport(context)){
 var envelope=await transport.ManifestAsync(context,timeout.Token);var bad=envelope.ToArray();bad[^10]^=1;
 try{ReleaseVerifier.Verify(bad,context);throw new Exception("manifest tamper accepted");}catch(InstallException){Check(true,"manifest tamper rejected");}
 using var wrong=System.Security.Cryptography.RSA.Create(3072);var wrongPins=keys.ToDictionary(x=>x.Key,x=>wrong.ExportSubjectPublicKeyInfoPem());
 try{ReleaseVerifier.Verify(envelope,Context(wrongPins));throw new Exception("wrong key accepted");}catch(InstallException){Check(true,"wrong pinned signing key rejected");}
}
using(var platform=new S1PlatformClient(origin.ToString())){
 // Common's strict JSON binding emits 400; client must surface a handled platform error.
 try{await platform.Register("bad","invalid",new string('x',12));throw new Exception("invalid account accepted");}catch(InvalidOperationException){Check(true,"common validation error becomes handled launcher error");}
}
Console.WriteLine($"checks={checks}");
