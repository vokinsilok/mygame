using System.Security.Cryptography;
using System.Runtime.Versioning;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

if(!OperatingSystem.IsMacOS()&&!OperatingSystem.IsLinux()){Console.Error.WriteLine("UNIX_REQUIRED");return 1;}
return ChargeReadback.Run(args);

[SupportedOSPlatform("macos"),SupportedOSPlatform("linux")]
static class ChargeReadback
{
    const string Purpose="devgame-s3-qa-v1";
    const string NativeSha="12d3fabc768872dffc4ba927ba52d6efd746e869701dcfc0d9b394965c0e4a2a";
    const string FixtureSha="344be254ee29b37d85af8e68b4c84fb214278a68eda4a395be7e6a8726178e45";
    const string RouteSha="6c9f233981ea6a659e54c15b05c5a333422d0f335125e377d9f1c125d5e79789";
    static readonly Dictionary<string,int> Checks=new();
    static readonly Dictionary<string,string> Inputs=new();
    static void Need(bool ok,string code){if(!ok)throw new InvalidDataException(code);Checks[code]=Checks.GetValueOrDefault(code)+1;}
    static string Sha(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    static string Text(JToken? token,string key)=>(string?)token?[key]??"";
    static long Int(JToken? token){Need(token?.Type==JTokenType.Integer,"INTEGER_TYPE");return (long)token!;}
    static float Single(JToken? token){Need(token?.Type is JTokenType.Float or JTokenType.Integer,"SINGLE_TYPE");var v=token!.Value<float>();Need(float.IsFinite(v),"FINITE_SINGLE");return v;}
    static void SameSingle(JToken? a,JToken? b,string code)=>Need(BitConverter.SingleToInt32Bits(Single(a))==BitConverter.SingleToInt32Bits(Single(b)),code);
    static Guid Id(JToken? token){var value=(string?)token;Need(Guid.TryParseExact(value,"D",out var id)&&id.ToString("D")==value,"CANONICAL_UID");return id;}
    static T Named<T>(JToken? token) where T:struct,Enum
    {string s=(string?)token??"";Need(token?.Type==JTokenType.String&&Enum.TryParse<T>(s,false,out _) ,"PRODUCTION_ENUM_NAME");var e=Enum.Parse<T>(s);Need(Enum.IsDefined(e)&&e.ToString()==s,"DEFINED_PRODUCTION_ENUM");return e;}
    static T Number<T>(JToken? token) where T:struct,Enum
    {var e=(T)Enum.ToObject(typeof(T),checked((int)Int(token)));Need(Enum.IsDefined(e),"DEFINED_PRODUCTION_ENUM");return e;}
    static JObject Read(string path)
    {
        var file=new FileInfo(path);Need(file.Exists&&file.LinkTarget==null&&file.Length is >1 and <=4194304,"PRIVATE_FILE_BOUND");
        for(var d=file.Directory;d!=null;d=d.Parent)Need(d.LinkTarget==null,"NO_ANCESTOR_SYMLINK");
        Need(File.GetUnixFileMode(path)==(UnixFileMode.UserRead|UnixFileMode.UserWrite),"PRIVATE_FILE_MODE");
        Inputs[Path.GetFullPath(path)]=Sha(path);
        using var reader=new JsonTextReader(new StringReader(File.ReadAllText(path))){DateParseHandling=DateParseHandling.None};
        return JObject.Load(reader,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
    }
    static void Write(string path,object value)
    {
        using var f=new FileStream(path,new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,Share=FileShare.None,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite});
        using var writer=new StreamWriter(f);writer.WriteLine(JsonConvert.SerializeObject(value,Formatting.Indented));writer.Flush();f.Flush(true);
    }
    static Dictionary<Guid,JObject> Items(JObject packet)
    {
        var items=(JArray)packet["response"]!["inventory"]!["items"]!;Need(items.Count==21,"EXACT_21_NATIVE_ITEMS");
        var result=items.OfType<JObject>().ToDictionary(x=>Id(x["id"]));Need(result.Count==21&&!result.ContainsKey(Guid.Empty),"UNIQUE_NATIVE_UIDS");return result;
    }
    public static int Run(string[] args)
    {
        try
        {
            if(args.SequenceEqual(new[]{"--help"})){Console.WriteLine("Offline scoped charge: --input ACTUAL_R1_DIR --out NEW_PRIVATE_DIR");return 0;}
            Need(args.Length==4&&args[0]=="--input"&&args[2]=="--out","ARGUMENTS");
            string input=Path.GetFullPath(args[1]),output=Path.GetFullPath(args[3]);
            Need(Directory.Exists(input)&&File.GetUnixFileMode(input)==(UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute),"PRIVATE_INPUT_DIRECTORY");
            Need(!Directory.Exists(output)&&!File.Exists(output),"CREATE_NEW_OUTPUT");
            Directory.CreateDirectory(output,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
            var binding=Read(Path.Combine(input,"binding.json"));
            Need(Text(binding,"purpose")==Purpose&&Text(binding,"fixture_sha256")==FixtureSha
                &&Text(binding,"source_native_summary_sha256")==NativeSha&&(bool?)binding["original_mismatch_untouched"]==true,"ROOT_READONLY_BINDING");
            Need(Sha(Path.Combine(AppContext.BaseDirectory,"ScenarioFixture.dll"))==FixtureSha,"FROZEN_PRODUCTION_ASSEMBLY_SHA");
            foreach(string name in new[]{"actor-0.json","native-stable.json"})Need(Sha(Path.Combine(input,name))==Text(binding["files"],name),"CAPTURE_INPUT_SHA");
            var actor=Read(Path.Combine(input,"actor-0.json"));var stable=Read(Path.Combine(input,"native-stable.json"));var pg=(JObject)actor["result"]!["snapshot"]!;
            var summaryPath=Text(binding,"source_native_summary");var summary=Read(summaryPath);Need(Sha(summaryPath)==NativeSha,"ACTUAL_NATIVE_SUMMARY_SHA");
            string directory=Path.GetDirectoryName(summaryPath)!;
            Need(Path.GetFileName(directory)=="native-43c2bc188d884d79b805fddd021ad124"&&Text(summary,"evidence_directory")==directory
                &&(int?)summary["ordinal"]==0&&(bool?)summary["route_complete"]==true&&summary["failure"]!.Type==JTokenType.Null
                &&(bool?)summary["headless"]==true&&(int?)summary["client"]?["native_exit_code"]==0
                &&(bool?)summary["client"]?["lease_cleanup_confirmed"]==true,"ACTUAL_NATIVE_ROUTE_AND_CLEANUP");
            var steps=(JArray)summary["steps"]!;Need(steps.Count==10&&steps.All(s=>(bool?)s["passed"]==true),"TEN_ACTUAL_STEPS_PASSED");
            JObject Step(string id)
            {
                var row=steps.Single(s=>Text(s,"id")==id);string name=Text(row,"evidence");Need(Path.GetFileName(name)==name,"NATIVE_EVIDENCE_BASENAME");return Read(Path.Combine(directory,name));
            }
            var before=Step("before");var hands=Step("hands");var after=Step("after");var wait=Step("settle");var nativeStable=Step("stable");var final=Step("finalSnapshot");
            Need(JToken.DeepEquals(nativeStable,stable),"FRESH_STABLE_IS_ACTUAL_NATIVE_PACKET");
            var routePath=Path.Combine(Directory.GetParent(input)!.FullName,"actor0-hands-route.json");var route=Read(routePath);Need(Sha(routePath)==RouteSha,"REVIEWED_ORDINARY_HANDS_ROUTE_SHA");
            var handIntent=route["steps"]!.Single(s=>Text(s,"id")=="hands");Guid operation=Id(handIntent["operation"]),rifle=Id(handIntent["item"]);
            string world=Text(binding,"server_id"),run=Text(binding,"run_id"),owner=Text(pg,"public_id");Need(Id(binding["server_id"])!=Guid.Empty,"OWN_WORLD_NONEMPTY");
            foreach(var packet in new[]{before,hands,after,wait,nativeStable,final,stable})
                Need(Text(packet,"purpose")==Purpose&&Text(packet,"run_id")==run&&Text(packet,"server_id")==world&&Text(packet,"owner_public_id")==owner
                    &&(bool?)packet["ready"]==true&&(bool?)packet["complete"]==true&&(int?)packet["protocol"]==204&&!Text(packet,"failure").Any(),"ACTUAL_OWNER_PACKET_BINDING");
            Need(Text(actor,"purpose")==Purpose&&Text(actor,"action")=="inspect"&&Text(actor,"run_id")==run&&Text(actor,"server_id")==world
                &&(bool?)actor["result"]?["readonly_inspection"]==true&&(bool?)actor["result"]?["foreign_namespace_character_missing"]==true
                &&Id(actor["result"]?["account_id"])==Id(pg["character_id"]),"PRODUCTION_DECODED_READONLY_ACCOUNT_OWNERSHIP");
            Need(Text(hands,"status")=="item_action_confirmed"&&Id(hands["response"]?["operation"])==operation
                &&(bool?)hands["response"]?["ack_observed"]==true&&(int?)hands["response"]?["result"]==1
                &&Id(hands["last_action_operation"])==operation&&(int?)hands["last_action_result"]==1
                &&before["last_action_operation"]?.Type==JTokenType.String
                &&Text(before,"last_action_operation")!=operation.ToString("D"),"FRESH_ACTUAL_HANDS_OWNER_ACK");
            var pre=Items(before);var post=Items(after);var current=Items(stable);
            var pgItems=(JArray)pg["items"]!;Need(pgItems.Count==21,"EXACT_21_PG_ITEMS");
            Need(pre.Keys.ToHashSet().SetEquals(post.Keys)&&pre.Keys.ToHashSet().SetEquals(current.Keys)
                &&pre.Keys.ToHashSet().SetEquals(pgItems.Select(i=>Id(i["uid"]))),"EXACT_WHOLE_UID_SETS_BEFORE_AFTER_STABLE_PG");
            var detector=pre.Single(x=>Int(x.Value["template"])==(int)S1ItemTemplate.Detector).Key;
            var battery=pre.Single(x=>Int(x.Value["template"])==(int)S1ItemTemplate.Battery&&Id(x.Value["parent"])==detector).Key;
            Need(Int(pre[rifle]["template"])==(int)S1ItemTemplate.Rifle&&Int(pre[rifle]["slot"])==(int)S1ItemSlot.Weapon
                &&Int(pre[detector]["slot"])==(int)S1ItemSlot.Hands&&Int(post[rifle]["slot"])==(int)S1ItemSlot.Hands
                &&Int(post[detector]["slot"])==(int)S1ItemSlot.Storage&&Int(current[rifle]["slot"])==(int)S1ItemSlot.Hands
                &&Int(current[detector]["slot"])==(int)S1ItemSlot.Storage,"ORDINARY_EXISTING_RIFLE_HANDS_DETECTOR_STORAGE");
            Need(Single(post[battery]["charge"])<=Single(pre[battery]["charge"])
                &&Single(pre[battery]["charge"])<=1741.7994f,"NO_CHARGE_INCREASE_FROM_CAPTURED_LOWER_STATE");
            SameSingle(post[battery]["charge"],current[battery]["charge"],"EXACT_BATTERY_STABLE_CHARGE_BITS");
            Need(Text(wait,"status")=="wait_complete"&&(double?)steps.Single(s=>Text(s,"id")=="settle")["elapsed_seconds"]>=6
                &&(double)stable["unix_seconds"]!-(double)after["unix_seconds"]!>=6,"ACTUAL_BOUNDED_SIX_SECOND_STABILITY_WINDOW");
            foreach(var packet in new[]{before,after,stable})
                Need(Int(packet["response"]?["self"]?["money"])==Int(pg["money"])&&Text(packet["response"]?["self"],"publicId")==owner
                    &&Text(packet["response"],"server")==world,"EXACT_WALLET_PUBLIC_ID_ALL_PHASES");
            foreach(JObject item in pgItems)
            {
                Guid id=Id(item["uid"]);var actual=current[id];var template=Named<S1ItemTemplate>(item["template"]);
                Need((int)template==Int(actual["template"])&&(int)Named<S1ItemSlot>(item["slot"])==Int(actual["slot"]),"EXACT_PRODUCTION_TEMPLATE_SLOT");
                Need(Id(item["parent_uid"])==Id(actual["parent"])&&Int(item["quantity"])==Int(actual["quantity"]),"EXACT_PARENT_QUANTITY");
                SameSingle(item["h"],actual["condition"],"EXACT_H_BITS");SameSingle(item["m"],actual["maximum"],"EXACT_M_BITS");
                Need(Int(item["water_ml"])==Int(actual["waterMl"]),"EXACT_WATER_ML");
                SameSingle(template==S1ItemTemplate.Water?item["water_ml"]:item["charge_seconds"],actual["charge"],"EXACT_CHARGE_BITS_OR_WATER_ALIAS");
                Need(Number<S3BoltState>(item["bolt"])==Number<S3BoltState>(actual["boltState"])
                    &&Number<S3ChamberState>(item["chamber"])==Number<S3ChamberState>(actual["chamberState"]),"EXACT_PRODUCTION_BOLT_CHAMBER");
                Need(item["contaminated"]?.Type==JTokenType.Boolean&&actual["contaminated"]?.Type==JTokenType.Boolean
                    &&(bool)item["contaminated"]! == (bool)actual["contaminated"]!,"EXACT_CONTAMINATION");
                foreach(var earlier in new[]{pre[id],post[id]})
                {
                    foreach(string field in new[]{"id","parent","template","quantity","condition","maximum","waterMl","boltState","chamberState","contaminated"})
                        Need(JToken.DeepEquals(earlier[field],actual[field]),"NATIVE_NON_SLOT_NON_CHARGE_FIELDS_PRESERVED");
                    if(id!=battery)SameSingle(earlier["charge"],actual["charge"],"NATIVE_OTHER_CHARGE_BITS_PRESERVED");
                    if(id!=rifle&&id!=detector)Need(Int(earlier["slot"])==Int(actual["slot"]),"NATIVE_OTHER_SLOTS_PRESERVED");
                }
            }
            foreach(var pair in Inputs)Need(Sha(pair.Key)==pair.Value,"IMMUTABLE_INPUT_UNCHANGED");
            Write(Path.Combine(output,"input-sha256.json"),Inputs);
            Write(Path.Combine(output,"summary.json"),new{status="SCOPED_CHARGE_READBACK_EXACT",purpose=Purpose,actors=1,items=21,checks=Checks,
                successful_assertions=Checks.Values.Sum(),fixture_sha256=FixtureSha,native_summary_sha256=NativeSha,
                exact_single_bits_charge=true,exact_wallet_public_id_uid_fields=true,actual_hands_ack=true,no_charge_increase=true,
                bounded_native_six_second_stability=true,inputs_unchanged=true,db_connections=0,direct_detector_nv_verified=false,
                native_origin_verified=false,water_charge_seconds_independently_verified=false,original_full_econ_retroactive_pass=false,full_t3_pass=false});
            Console.WriteLine($"SCOPED_CHARGE_READBACK_EXACT actors=1 items=21 checks={Checks.Values.Sum()}; {Path.Combine(output,"summary.json")}");return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e is InvalidDataException&&System.Text.RegularExpressions.Regex.IsMatch(e.Message,"^[A-Z0-9_]{3,96}$")?e.Message:"OFFLINE_CHARGE_NOT_VERIFIED");return 1;}
    }
}
