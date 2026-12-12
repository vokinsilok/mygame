using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
const string root="/Users/vokinsilok/DevGame";
var rows=new List<object>();
foreach(var entry in new[]{("common37",root+"/work/s5-completion/common37/bin/CommonServer.dll",207),("launcher37",root+"/apps/launcher/Builds/S5Current87/DevGameLauncher.app/Contents/MacOS/DevGame.Launcher.dll",207),("preservedLauncher36",root+"/apps/launcher/Builds/S5Current82/DevGameLauncher.app/Contents/MacOS/DevGame.Launcher.dll",206)})
{
 var context=new AssemblyLoadContext(entry.Item1,true);var resolver=new AssemblyDependencyResolver(entry.Item2);
 context.Resolving+=(_,name)=>resolver.ResolveAssemblyToPath(name) is string p?context.LoadFromAssemblyPath(p):null;
 var assembly=context.LoadFromAssemblyPath(entry.Item2);var type=assembly.GetType("DevGame.Compatibility.GameplayProfileCompatibility",true)!;
 var find=type.GetMethod("Find",BindingFlags.NonPublic|BindingFlags.Static)!;var profiles=new Dictionary<string,int>();
 foreach(var v in new[]{("s3.0.0-dev",204),("s4.0.0-dev",205),("s5.0.0-dev",entry.Item3)})
 {
  var value=find.Invoke(null,new object[]{v.Item1})!;int protocol=(int)value.GetType().GetProperty("NetworkProtocol")!.GetValue(value)!;
  if(protocol!=v.Item2)throw new IOException("BINARY_PROTOCOL_MISMATCH");profiles[v.Item1]=protocol;
 }
 if(find.Invoke(null,new object[]{"unknown"})!=null)throw new IOException("UNKNOWN_PROFILE_ACCEPTED");
 rows.Add(new{bundle=entry.Item1,profiles,assemblySha256=Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(entry.Item2))),entrypointInvoked=false,guiStarted=false});context.Unload();
}
var output=root+"/work/s5-completion/active-integration87/PROTOCOL-BINARIES.json";
using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write))JsonSerializer.Serialize(file,new{scope="ACTUAL_COMPILED_BINARY_PROFILE_CONTRACT_NOT_GAME_NETWORK_OR_GUI",rows},new JsonSerializerOptions{WriteIndented=true});
Console.WriteLine("ACTUAL_COMMON37_LAUNCHER37_PROTOCOL207_AND_PRESERVED_LAUNCHER36_PROTOCOL206_VERIFIED");
