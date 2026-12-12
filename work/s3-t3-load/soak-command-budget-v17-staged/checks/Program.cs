using System.Text.Json;
using Newtonsoft.Json.Linq;
var rows=new List<object>();
JObject Config(string name="t3-soak-meshy-r1",JToken supplies=null)=>new(){["run"]=name,["sustain_supplies"]=supplies??new JValue(true)};
void Case(string name,JObject config,int limit,float interval,bool allowed){bool actual=ActualGuard.New(config,limit,interval);if(actual!=allowed)throw new Exception(name);rows.Add(new{name,passed=true});}
Case("valid8h65536_interval2",Config(),65536,2,true);
Case("valid8h65536_interval_point2",Config(),65536,.2f,true);
Case("default4096_generic_interval10",Config("t3-load-meshy-r1",new JValue(false)),4096,10,true);
Case("zero_limit_rejected",Config(),0,2,false);
Case("4097_rejected",Config(),4097,2,false);
Case("65535_rejected",Config(),65535,2,false);
Case("65537_rejected",Config(),65537,2,false);
Case("65536_wrong_namespace_rejected",Config("t3-load-meshy-r1"),65536,2,false);
Case("65536_namespace_lookalike_rejected",Config("t3-soak-meshy-r1-copy"),65536,2,false);
Case("65536_false_supplies_rejected",Config(supplies:new JValue(false)),65536,2,false);
Case("65536_integer_supplies_rejected",Config(supplies:new JValue(1)),65536,2,false);
Case("65536_string_supplies_rejected",Config(supplies:new JValue("true")),65536,2,false);
Case("65536_null_supplies_rejected",Config(supplies:JValue.CreateNull()),65536,2,false);
var missing=Config();missing.Remove("sustain_supplies");Case("65536_missing_supplies_rejected",missing,65536,2,false);
Case("65536_status_above2_rejected",Config(),65536,2.01f,false);
Case("65536_status_below_min_rejected",Config(),65536,.1f,false);
Case("65536_NaN_rejected",Config(),65536,float.NaN,false);
Case("65536_Infinity_rejected",Config(),65536,float.PositiveInfinity,false);
foreach(var config in new[]{Config(),Config("t3-load-meshy-r1",new JValue(false)),new JObject()})
 foreach(int cap in new[]{-1,0,1,256,4094,4096})foreach(float interval in new[]{.1f,.2f,2,10,10.1f,float.NaN})
  if(ActualGuard.New(config,cap,interval)!=ActualGuard.Old(config,cap,interval))throw new Exception("DEFAULT_GUARD_EQUIVALENCE");
rows.Add(new{name="default_guard108_inputs_equivalent_to_original",passed=true});
string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!,"private-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);File.SetUnixFileMode(temp,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
try{
 foreach(var entry in new[]{("step-9999.json",true),("step-10000.json",true),("step-65534.json",true),("step-100000.json",false),("ordinary.json",false)}){
  string path=Path.Combine(temp,entry.Item1);File.WriteAllText(path,"{\"ok\":true}");File.SetUnixFileMode(path,UnixFileMode.UserRead|UnixFileMode.UserWrite);
  using var handle=File.OpenHandle(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);File.Delete(path);
  bool valid=true;
  try{typeof(DevGame.S3.Verification.S3PrivateFiles).GetMethod("ValidateDescriptor",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!.Invoke(null,new object[]{handle.DangerousGetHandle().ToInt32(),false,ActualGuard.IsIpcFile(entry.Item1)});}
  catch(System.Reflection.TargetInvocationException e)when(e.InnerException is IOException){valid=false;}
  if(valid!=entry.Item2)throw new Exception("ACTUAL_UNLINKED_FD_"+entry.Item1);
  rows.Add(new{name="actual_CSharp_descriptor_and_classifier_"+entry.Item1,passed=true});
 }
 string ordinary=Path.Combine(temp,"step-10000.json");File.WriteAllText(ordinary,"{\"ok\":true}");File.SetUnixFileMode(ordinary,UnixFileMode.UserRead|UnixFileMode.UserWrite);
 if((bool?)DevGame.S3.Verification.S3PrivateFiles.Json(ordinary,600*1024)["ok"]!=true)throw new Exception("ACTUAL_CSHARP_READER");
 rows.Add(new{name="actual_full_CSharp_private_reader_step10000",passed=true});
 File.SetUnixFileMode(ordinary,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.GroupRead|UnixFileMode.OtherRead);
 try{DevGame.S3.Verification.S3PrivateFiles.Json(ordinary,600*1024);throw new Exception("PERMISSIONS_NOT_REJECTED");}catch(IOException){}
 rows.Add(new{name="actual_full_CSharp_private_reader_wrong_mode_reject",passed=true});
}finally{Directory.Delete(temp,true);}
using(var output=new StreamWriter(new FileStream(args[0],FileMode.CreateNew,FileAccess.Write)))
 output.Write(JsonSerializer.Serialize(new{status="ACTUAL_EXTRACTED_GUARD_CASES_PASS_NOT_UNITY",cases=rows,no_Unity_native_services_or_soak_namespace=true},new JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine($"actual_guard_cases={rows.Count}; default_equivalence_inputs=108");
