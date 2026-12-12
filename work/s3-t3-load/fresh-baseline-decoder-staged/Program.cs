using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

static class RetakeDecoder
{
    const int Cap=2*1024*1024;
    const string FixtureSha="debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507",JsonSha="7292d3eb508652d14726749dd27094f2d481aeccf2db6427b62f68a71460897e";
    static readonly Stopwatch Clock=Stopwatch.StartNew();
    static void Need(bool ok,string code){if(!ok)throw new InvalidOperationException(code);if(Clock.Elapsed.TotalSeconds>=30)throw new TimeoutException("OFFLINE_DECODE30_TIMEOUT");}
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static Guid Id(JToken? t){string s=(string?)t??"";Need(Guid.TryParseExact(s,"D",out var id)&&id!=Guid.Empty&&id.ToString("D")==s,"CANONICAL_NONZERO_ID");return id;}
    static byte[] Hex(JToken? t,int maximum){string s=(string?)t??"";Need(s.Length>0&&s.Length<=maximum*2&&s.Length%2==0,"BOUNDED_HEX");return Convert.FromHexString(s);}
    static string Bits(float value){Need(float.IsFinite(value),"FINITE_SINGLE");return BitConverter.SingleToInt32Bits(value).ToString("x8");}
    static JToken Typed(object value)=>JToken.FromObject(value);
    public static async Task<int> Main(string[] args)
    {
        try{
            Need(args.Length==8&&args[0]=="--run"&&args[2]=="--expected-run-id"&&args[4]=="--expected-server"&&args[6]=="--population-sha256","EXACT_FRESH_CLI8_NAMED_FLAGS");
            string RunName=args[1],Run=args[3],World=args[5],PopulationSha=args[7];
            Need(RunName is "t3-load-meshy-r1" or "t3-soak-meshy-r1","FRESH_RUN_ALLOWLIST");
            Need(Regex.IsMatch(Run,@"\A[0-9a-f]{32}\z")&&Run!="00000000000000000000000000000000","EXPECTED_RUN_ID32");
            Need(Guid.TryParseExact(World,"D",out var worldId)&&worldId!=Guid.Empty&&worldId.ToString("D")==World,"EXPECTED_SERVER_UUID");
            Need(Regex.IsMatch(PopulationSha,@"\A[0-9a-f]{64}\z"),"EXPECTED_POPULATION_SHA256");
            Need(Hash(File.ReadAllBytes(typeof(ExpeditionState).Assembly.Location))==FixtureSha&&Hash(File.ReadAllBytes(typeof(JsonConvert).Assembly.Location))==JsonSha,"EXACT_LOADED_OLD_PRODUCTION_DECODERS");
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(30));using var input=Console.OpenStandardInput();using var memory=new MemoryStream();var buffer=new byte[8192];
            while(true){int count=await input.ReadAsync(buffer,deadline.Token);if(count==0)break;Need(memory.Length+count<=Cap,"INPUT2M");memory.Write(buffer,0,count);}
            byte[] raw=memory.ToArray();using var text=new StringReader(new UTF8Encoding(false,true).GetString(raw));using var reader=new JsonTextReader(text){MaxDepth=64};var b=JObject.Load(reader);Need(!reader.Read(),"ONE_INPUT_JSON_OBJECT");
            Need((string?)b["purpose"]=="devgame-s3-load-retake-decoder-input-v1"&&(string?)b["run_id"]==Run&&(string?)b["server_id"]==World,"FIXED_CURRENT_LOAD_NAMESPACE");
            byte[] population=Convert.FromBase64String((string?)b["population_base64"]??"");Need(population.Length<=262144&&Hash(population)==PopulationSha,"EXACT_SEALED_CURRENT_POPULATION");var pop=JObject.Parse(Encoding.UTF8.GetString(population));var accounts=(JArray)pop["accounts"]!;
            Need((string?)pop["run"]==RunName&&(string?)pop["run_id"]==Run&&(string?)pop["server_id"]==World&&(bool?)pop["seeded"]==true&&accounts.Count==50&&accounts.Select((r,i)=>(int?)r["ordinal"]==i).All(x=>x),"SEALED_POPULATION50_ORDINALS");
            var ids=accounts.Select(r=>Id(r["account_id"])).ToArray();Need(ids.Distinct().Count()==50,"POPULATION50_IDS_UNIQUE");var c=(JObject)b["world_capture"]!;var marker=c["marker"]!;
            Need((string?)c["default_transaction_read_only"]=="on"&&(string?)c["transaction_read_only"]=="on"&&(string?)c["isolation"]=="repeatable read"&&(string?)c["database"]=="s3qa_"+Run+"_world"&&(string?)c["role"]==(string?)c["database"]&&(string?)marker["purpose"]=="devgame-s3-qa-v1"&&Id(marker["run_id"])==Guid.ParseExact(Run,"N")&&(string?)marker["server_id"]==World&&(string?)marker["database_kind"]=="world","SUPPLIED_CAPTURE_READONLY_ROLE_MARKER_METADATA");
            var rows=(JArray)c["characters"]!;Need(rows.Count==50&&rows.Select(r=>Id(r["character_id"])).ToHashSet().SetEquals(ids),"ACTUAL50_CHARACTER_ROWS_ID_SET");var pr=c["progress"]!;
            Guid progressId=S1InventoryCatalog.DeterministicId(Guid.Parse(World),"s3-progress");Need((string?)pr["server_id"]==World&&Id(pr["entity_id"])==progressId&&(string?)pr["kind"]=="s3-progress"&&(int?)pr["format_version"]==1&&(long?)pr["version"]>0&&(bool?)pr["tombstone"]==false,"CURRENT_PROGRESS_ENTITY_WORLD_FORMAT");
            byte[] progressBytes=Hex(pr["payload_hex"],1048576);var pg=JsonConvert.DeserializeObject<S3ProgressState>(Encoding.UTF8.GetString(progressBytes))??throw new InvalidOperationException("PROGRESS_DECODE");Need(pg.ServerId==Guid.Parse(World),"PRODUCTION_PROGRESS_WORLD");S3ProgressRules.ValidateForPersistence(pg);Need(pg.Characters.Keys.ToHashSet().SetEquals(ids),"PROGRESS50_CHARACTER_IDENTITY_SET");
            var bodies=new HashSet<Guid>();var publicIds=new HashSet<string>();var allItems=new HashSet<Guid>();var outputRows=new JArray();
            for(int ordinal=0;ordinal<50;ordinal++){
                var row=rows.Single(r=>Id(r["character_id"])==ids[ordinal]);Need((string?)row["server_id"]==World&&(int?)row["format_version"]==6&&(long?)row["version"]>0,"CURRENT_ROW_FORMAT6_POSITIVE_ANY_VERSION");byte[] state=Hex(row["state_hex"],16384);var s=ExpeditionState.Decode(state);s.Validate();
                Need(s.SourceFormat==6&&s.CharacterId==ids[ordinal]&&s.BodyId!=Guid.Empty&&bodies.Add(s.BodyId)&&!string.IsNullOrEmpty(s.PublicCharacterId)&&publicIds.Add(s.PublicCharacterId),"PRODUCTION_CURRENT_BODY_PUBLIC_ID_UNIQUENESS");Need(s.Items.Count<=64&&s.Items.All(i=>allItems.Add(i.Id)),"SCOPED_ALL50_ITEM_UIDS_UNIQUE");
                outputRows.Add(new JObject{["ordinal"]=ordinal,["character_id"]=s.CharacterId.ToString("D"),["body_id"]=s.BodyId.ToString("D"),["public_id"]=s.PublicCharacterId,["row_version"]=(long)row["version"]!,["format"]=s.SourceFormat,["state_sha256"]=Hash(state),
                    ["position"]=new JObject{["x"]=s.X,["y"]=s.Y,["z"]=s.Z},["position_single_bits"]=new JArray(Bits(s.X),Bits(s.Y),Bits(s.Z)),["money"]=s.Money,["ammunition"]=s.Ammunition,["health"]=s.Health,["identity"]=Typed(s.Identity),["vitals"]=Typed(s.Vitals),["body_parts_order"]=new JArray(Enum.GetNames<S2BodyPart>()),["body_parts_single_bits"]=new JArray(s.Vitals.Parts.Select(Bits)),
                    ["general_xp"]=s.Skills.GeneralXp,["skills"]=Typed(Enum.GetValues<S3Skill>().Where(k=>k!=S3Skill.None).ToDictionary(k=>k.ToString(),s.GetSkillXp)),["played_seconds"]=pg.Characters[s.CharacterId].PlayedSeconds,["weight_grams"]=s.WeightGrams,["carry_limit_grams"]=s.CarryLimitGrams,["combat_until_unix_seconds"]=s.CombatUntilUnixSeconds,["death"]=s.Death==null?JValue.CreateNull():Typed(s.Death),["nlr_zones"]=Typed(s.NlrZones),
                    ["items"]=Typed(s.Items.OrderBy(i=>i.Id).ToArray()),["item_single_bits"]=new JArray(s.Items.OrderBy(i=>i.Id).Select(i=>new JObject{["id"]=i.Id.ToString("D"),["H"]=Bits(i.H),["M"]=Bits(i.M),["charge"]=Bits(i.ChargeSeconds)}))});
            }
            var result=new JObject{["purpose"]="devgame-s3-current-retake-offline-production-baseline-v1",["status"]="OFFLINE_CURRENT_TYPED_BASELINE_DECODED_NOT_GAMEPLAY_PASS",["run_id"]=Run,["server_id"]=World,["input_sha256"]=Hash(raw),["sealed_population_sha256"]=PopulationSha,["loaded_fixture_sha256"]=FixtureSha,["decoded_character_identity_count"]=50,["unique_body_ids"]=bodies.Count,["unique_public_ids"]=publicIds.Count,["scoped_unique_item_uids"]=allItems.Count,["characters"]=outputRows,["progress_entity_version"]=(long)pr["version"]!,["progress_payload_sha256"]=Hash(progressBytes),["whole_typed_progress"]=Typed(pg),["supplied_readonly_capture_metadata_checked"]=true,["SQL_executed_by_decoder"]=false,["common_generation_and_lease_proof_required_separately"]=true,["seed1_or_generation0_assumed"]=false};
            string output=result.ToString(Formatting.None);Need(Encoding.UTF8.GetByteCount(output)<=Cap,"OUTPUT2M");Console.WriteLine(output);return 0;
        }catch(Exception e){Console.WriteLine(JsonConvert.SerializeObject(new{status="REJECTED",code=(e is InvalidOperationException or TimeoutException)&&Regex.IsMatch(e.Message,"\\A[A-Z0-9_]{1,96}\\z")?e.Message:e.GetType().Name}));return 2;}
    }
}
