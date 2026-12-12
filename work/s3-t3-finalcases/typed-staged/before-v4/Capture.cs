using DevGame.S1;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Npgsql;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

// Scoped production reader: ровно actors1/2/3/10/11/12, семь документов, bounded ledger/history.
internal sealed partial class Capture
{
    internal JObject Input=null!, Snapshot=null!;
    internal Guid World, Foreign;
    internal string Run="", Mode="", Output="";
    internal readonly Dictionary<int,ExpeditionState> States=new();
    internal readonly Dictionary<string,JObject> Docs=new();
    internal readonly Dictionary<Guid,JObject> Ledger=new();
    internal readonly List<JObject> History=new();
    internal PostgreSqlCharacterStore Store=null!;
    internal readonly List<string> Checks=new();
    internal readonly CancellationTokenSource Deadline=new(TimeSpan.FromSeconds(120));
    internal static string Env(string key)=>Environment.GetEnvironmentVariable(key)??throw new InvalidOperationException("ENV");
    internal static string Hash(byte[] bytes)=>Convert.ToHexStringLower(SHA256.HashData(bytes));
    internal void Need(bool value,string code){if(!value)throw new InvalidOperationException(code);Checks.Add(code);}
    internal static JObject Obj(object value)=>JObject.FromObject(value);
    internal static Guid D(Guid id,string role)=>S1InventoryCatalog.DeterministicId(id,role);
    internal static int Bits(float value)=>BitConverter.SingleToInt32Bits(value);
    internal static Dictionary<string,string> Decoders()=>new(){["ScenarioFixture.dll"]=Hash(File.ReadAllBytes(typeof(ExpeditionState).Assembly.Location)),["Npgsql.dll"]=Hash(File.ReadAllBytes(typeof(NpgsqlConnection).Assembly.Location)),["Newtonsoft.Json.dll"]=Hash(File.ReadAllBytes(typeof(JsonConvert).Assembly.Location))};
    internal static JObject Items(ExpeditionState s)=>new(s.Items.OrderBy(i=>i.Id.ToString("D")).Select(i=>new JProperty(i.Id.ToString("D"),Obj(new {
        template=(int)i.Template,slot=(int)i.Slot,parent=i.ParentId.ToString("D"),quantity=i.Quantity,
        h=Bits(i.H),m=Bits(i.M),water=i.WaterMl,charge=Bits(i.ChargeSeconds),
        bolt=(int)i.BoltState,chamber=(int)i.ChamberState,contaminated=i.Contaminated,origin=i.Origin}))));
    internal static JObject Core(ExpeditionState s)=>Obj(new {body=s.BodyId.ToString("D"),public_id=s.PublicCharacterId,money=s.Money,xp=s.Skills.GeneralXp,skills=Enum.GetValues<S3Skill>().Where(k=>k!=S3Skill.None).ToDictionary(k=>k.ToString(),s.GetSkillXp),identity=s.Identity,items=Items(s)});
    internal void MatchSealedBefore()
    {
        var bindings=(JObject)Input["bindings"]!;
        foreach(var pair in States){
            var old=(JObject)bindings["actors"]![pair.Key.ToString()]!;
            var actual=Core(pair.Value);actual.Remove("identity");
            var items=new JObject(((JArray)old["items"]!).Select(i=>new JProperty((string)i["uid"]!,Obj(new{
                template=(int)Enum.Parse<S1ItemTemplate>((string)i["template"]!),slot=(int)Enum.Parse<S1ItemSlot>((string)i["slot"]!),
                parent=(string)i["parent_uid"]!,quantity=(int)i["quantity"]!,h=Bits((float)i["h"]!),m=Bits((float)i["m"]!),
                water=(int)i["water_ml"]!,charge=Bits((float)i["charge_seconds"]!),bolt=(int)i["bolt"]!,chamber=(int)i["chamber"]!,
                contaminated=(bool)i["contaminated"]!,origin=(string)i["origin"]!}))));
            Need(JToken.DeepEquals(actual,new JObject{["body"]=old["body_id"],["public_id"]=old["public_id"],["money"]=old["money"],
                ["xp"]=old["general_xp"],["skills"]=old["skills"],["items"]=items}),"SEALED_BEFORE_CORE_FULL_UID_SINGLE_BITS");
        }
        var group=bindings["group_before"]!;Need(JToken.DeepEquals(((JArray)Docs["society"]["typed_state"]!["Groups"]!).Single(g=>(string?)g["Id"]==(string?)group["Id"]),group),"SEALED_ACTIVE_GROUP_RELATION_HISTORY");
        foreach(string key in new[]{"group_room_before","personal_room_before"})Need(JToken.DeepEquals(((JArray)Docs["storage"]["typed_state"]!["Bunkers"]!).Single(r=>(string?)r["Id"]==(string?)bindings[key]!["Id"]),bindings[key]),"SEALED_GROUP_AND_PERSONAL_ROOM");
    }
    internal void Save(string name,object data)
    {
        using var stream=new FileStream(Path.Combine(Output,name),new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite});
        using var writer=new StreamWriter(stream);writer.Write(JsonConvert.SerializeObject(data,Formatting.Indented));writer.Write('\n');
    }
    NpgsqlConnectionStringBuilder Options(string key,string kind)
    {
        var p=new NpgsqlConnectionStringBuilder(Env(key));
        Need(p.Host=="127.0.0.1"&&p.Port==55432&&p.Database=="s3qa_"+Run+"_"+kind&&p.Username==p.Database&&!string.IsNullOrEmpty(p.Password),"CANONICAL_OWNED_PG");
        p.Pooling=false;p.Timeout=5;p.CommandTimeout=15;p.Options="-c default_transaction_read_only=on -c statement_timeout=15000 -c lock_timeout=2000";return p;
    }
    async Task<NpgsqlConnection> Open(string key,string kind)
    {
        var p=Options(key,kind);var db=new NpgsqlConnection(p.ConnectionString);await db.OpenAsync(Deadline.Token);
        await using var cmd=new NpgsqlCommand("SELECT current_database(),current_setting('default_transaction_read_only'),current_setting('transaction_read_only'),purpose,run_id::text,server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true",db);
        await using var r=await cmd.ExecuteReaderAsync(Deadline.Token);
        Need(await r.ReadAsync(Deadline.Token)&&r.GetString(0)==p.Database&&r.GetString(1)=="on"&&r.GetString(2)=="on"&&r.GetString(3)=="devgame-s3-qa-v1"&&Guid.Parse(r.GetString(4)).ToString("N")==Run&&r.GetString(5)==World.ToString("D")&&r.GetString(6)==kind,"ACTUAL_BOTH_READONLY_FLAGS_ISOLATION");
        Need(!await r.ReadAsync(Deadline.Token),"SINGLE_MARKER");return db;
    }
    internal async Task<string> StableDigest(NpgsqlConnection db,Guid[] ids)
    {
        const string sql="SELECT encode(sha256(convert_to(coalesce(string_agg(h,'' ORDER BY h),''),'UTF8')),'hex') FROM (SELECT encode(sha256(convert_to(v,'UTF8')),'hex') h FROM (SELECT 'c:'||to_jsonb(c)::text v FROM devgame_world.characters c WHERE server_id=@world AND character_id=ANY(@actors) UNION ALL SELECT 'o:'||to_jsonb(o)::text FROM devgame_world.operations o WHERE server_id=@world AND character_id=ANY(@actors) UNION ALL SELECT 'e:'||to_jsonb(e)::text FROM devgame_world.entities e WHERE server_id=@world AND kind=ANY(@kinds)) rows) hashes";
        await using var cmd=new NpgsqlCommand(sql,db);cmd.Parameters.AddWithValue("world",World);cmd.Parameters.AddWithValue("actors",ids);cmd.Parameters.AddWithValue("kinds",new[]{"s3-economy","s3-auction","s3-society","s3-storage","s3-progress","s3-administration","s3-spawn","s3-history-auction-custody","s3-history-society"});return (string)(await cmd.ExecuteScalarAsync(Deadline.Token))!;
    }
    object Decode(string name,byte[] payload)
    {
        T Read<T>()=>JsonConvert.DeserializeObject<T>(Encoding.UTF8.GetString(payload))??throw new InvalidOperationException("DOCUMENT_DECODE");
        switch(name){
            case "economy":var e=Read<S3EconomyState>();Need(e.ServerId==World.ToString("D"),"ECONOMY_WORLD");e.Validate();return e;
            case "auction":var a=Read<S3AuctionState>();Need(a.ServerId==World.ToString("D"),"AUCTION_WORLD");a.Validate();return a;
            case "society":var g=Read<S3SocietyState>();Need(g.ServerId==World,"SOCIETY_WORLD");S3SocietyRules.Validate(g);return g;
            case "storage":var s=Read<S3StorageState>();Need(s.ServerId==World,"STORAGE_WORLD");S3StorageRules.Validate(s);return s;
            case "progress":var p=Read<S3ProgressState>();Need(p.ServerId==World,"PROGRESS_WORLD");S3ProgressRules.ValidateForPersistence(p);return p;
            case "administration":var d=Read<S3AdministrationState>();Need(d.ServerId==World&&d.Values!=null&&d.Roles!=null&&d.RecentAudit!=null,"ADMIN_WORLD");return d;
            case "spawn":var r=Read<S3SpawnState>();Need(r.ServerId==World,"SPAWN_WORLD");S3SpawnRules.Validate(r,S3SpawnRules.CreateDefaultSettings(World));return r;
            default:throw new InvalidOperationException("DOCUMENT_NAME");
        }
    }
    internal async Task Read()
    {
        Run=Env("DEVGAME_S3_QA_RUN_ID");World=Guid.ParseExact(Env("DEVGAME_S3_QA_SERVER_ID"),"D");Foreign=Guid.ParseExact((string)Input["foreign_server_id"]!,"D");
        Need(Env("DEVGAME_S3_QA_PURPOSE")=="devgame-s3-qa-v1"&&Env("DEVGAME_S3_QA_RUN_NAME")=="t3-r1"&&Env("DEVGAME_S3_QA_FINALCASES_READ_ONLY")=="1"&&Guid.TryParseExact(Run,"N",out var run)&&run!=Guid.Empty&&run.ToString("N")==Run,"EXPLICIT_OWNED_READONLY_SCOPE");
        Need(World!=Guid.Empty&&Foreign!=Guid.Empty&&Foreign!=World&&World.ToString("D")!="75e6925e-44e7-4786-9a25-6cb21ff6f904"&&Env("DEVGAME_WORLD_ID")==World.ToString("D")&&Env("DEVGAME_SERVER_ID")==World.ToString("D")&&(string?)Input["run_id"]==Run&&(string?)Input["server_id"]==World.ToString("D"),"NAMESPACE");
        var actors=(JObject)Input["actors"]!;int[] roles={1,2,3,10,11,12};var ids=roles.Select(i=>Guid.ParseExact((string)actors[i.ToString()]!,"D")).ToArray();
        Need(actors.Count==6&&ids.Distinct().Count()==6&&ids.All(i=>i!=Guid.Empty&&i!=Guid.Parse(Env("DEVGAME_WORLD_OWNER_CHARACTER_ID"))),"SIX_FIXED_ORDINARY_ACTORS");
        await using var common=await Open("DEVGAME_PLATFORM_DB","common");
        await using(var cmd=new NpgsqlCommand("SELECT count(*) FROM platform_accounts WHERE id=ANY(@actors)",common)){cmd.Parameters.AddWithValue("actors",ids);Need((long)(await cmd.ExecuteScalarAsync(Deadline.Token))! == 6,"ACTUAL_ACCOUNT_OWNERSHIP");}
        await using var db=await Open("DEVGAME_WORLD_DATABASE","world");var options=Options("DEVGAME_WORLD_DATABASE","world");Store=new PostgreSqlCharacterStore(()=>new NpgsqlConnection(options.ConnectionString));
        string digest=await StableDigest(db,ids);var chars=new JObject();
        foreach(int role in roles){
            Guid id=Guid.Parse((string)actors[role.ToString()]!);
            var row=await Store.LoadAsync(World,id,Deadline.Token);
            Need(row!=null&&row.FormatVersion is >=1 and <=6,"CHARACTER_PRESENT_FORMAT");
            var state=ExpeditionState.Decode(row!.State);state.Validate();
            Need(state.CharacterId==id&&state.SourceFormat==row.FormatVersion&&await Store.LoadAsync(Foreign,id,Deadline.Token)==null,"CHARACTER_OWNER_FOREIGN_MISSING");
            States.Add(role,state);
            chars[role.ToString()]=new JObject{["version"]=row.Version,["format"]=row.FormatVersion,["state_base64"]=Convert.ToBase64String(row.State),["state_sha256"]=Hash(row.State),["core"]=Core(state)};
        }
        foreach(string name in new[]{"economy","auction","society","storage","progress","administration","spawn"}){
            var row=await Store.ReadEntityAsync(World,D(World,"s3-"+name),Deadline.Token);
            Need(row!=null&&row.Kind=="s3-"+name&&row.FormatVersion==1&&!row.Tombstone&&await Store.ReadEntityAsync(Foreign,D(Foreign,"s3-"+name),Deadline.Token)==null,"DOCUMENT_ENVELOPE_FOREIGN_MISSING");
            Docs[name]=new JObject{["version"]=row!.Version,["payload_sha256"]=Hash(row.Payload),["typed_state"]=JToken.Parse(JsonConvert.SerializeObject(Decode(name,row.Payload)))};
        }
        await using(var cmd=new NpgsqlCommand("SELECT operation_id,character_id,version,result,world_receipt IS NOT NULL,encode(sha256(convert_to(to_jsonb(o)::text,'UTF8')),'hex') FROM devgame_world.operations o WHERE server_id=@world AND character_id=ANY(@actors) ORDER BY operation_id LIMIT 4097",db)){
            cmd.Parameters.AddWithValue("world",World);cmd.Parameters.AddWithValue("actors",ids);await using var r=await cmd.ExecuteReaderAsync(Deadline.Token);
            while(await r.ReadAsync(Deadline.Token)){
                JToken? result=null;
                try{result=JToken.Parse(Encoding.UTF8.GetString((byte[])r.GetValue(3)));}catch(JsonException){}
                Ledger.Add(r.GetGuid(0),new JObject{["actor"]=r.GetGuid(1).ToString("D"),["version"]=r.GetInt64(2),["result"]=result,["world_receipt"]=r.GetBoolean(4),["row_sha256"]=r.GetString(5)});
            }
            Need(Ledger.Count<=4096,"BOUNDED_TARGET_LEDGER");
        }
        Guid? cursor=null;bool complete=false;
        for(int page=0;page<8;page++){var rows=await Store.ReadEntitiesPageByKindAsync(World,new[]{"s3-history-auction-custody","s3-history-society"},cursor,128,Deadline.Token);foreach(var row in rows){cursor=row.EntityId;Need(row.FormatVersion==1&&!row.Tombstone,"HISTORY_ROW");var body=JObject.Parse(Encoding.UTF8.GetString(row.Payload));Need((int?)body["format"]==1&&(string?)body["server"]==World.ToString("D")&&row.Kind=="s3-history-"+(string)body["kind"]!,"HISTORY_NAMESPACE");History.Add(new JObject{["id"]=row.EntityId.ToString("D"),["sha256"]=Hash(row.Payload),["body"]=body});}if(rows.Count<128){complete=true;break;}}
        Need(complete,"BOUNDED_HISTORY_COMPLETE");Need(await StableDigest(db,ids)==digest,"ATOMIC_STABLE_SCOPED_ROW_DIGEST");
        Snapshot=new JObject{["purpose"]="devgame-s3-finalcases-readonly-v1",["run_id"]=Run,["server_id"]=World.ToString("D"),["readonly_verified"]=true,["mode"]=Mode,["characters"]=chars,["documents"]=JObject.FromObject(Docs),["ledger"]=new JObject(Ledger.Select(p=>new JProperty(p.Key.ToString("D"),p.Value))),["history"]=JArray.FromObject(History),["stable_digest"]=digest,["captured_unix"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d};
    }
    internal static async Task<int> Execute(string[] args,Func<Capture,Task>? after)
    {
        var c=new Capture();bool privateOutput=false;try{
            c.Need(args.Length==3&&args[0]=="--execute-owned-read-only","EXPLICIT_FLAG");c.Input=JObject.Parse(await File.ReadAllTextAsync(args[1]));c.Output=Path.GetFullPath(args[2]);c.Mode=(string)c.Input["mode"]!;
            c.Need((string?)c.Input["purpose"]=="devgame-s3-finalcases-readonly-v1"&&c.Mode==(after==null?"before":"after")&&File.GetUnixFileMode(args[1])==(UnixFileMode.UserRead|UnixFileMode.UserWrite)&&File.GetUnixFileMode(c.Output)==(UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute),"MODE_PRIVATE_FILES");privateOutput=true;
            await c.Read();if(after!=null)await after(c);else{c.MatchSealedBefore();c.Need(((JObject)c.Input["operations"]!).Properties().All(p=>!c.Ledger.ContainsKey(Guid.Parse((string)p.Value!))),"BEFORE_ALL_FUTURE_CASE_OPS_ABSENT");}
            await using(var db=await c.Open("DEVGAME_WORLD_DATABASE","world"))c.Need(await c.StableDigest(db,c.States.Values.Select(s=>s.CharacterId).ToArray())==(string?)c.Snapshot["stable_digest"],"RECEIPTS_AND_FINAL_READ_STABLE");
            c.Save("capture.json",c.Snapshot);c.Save("summary.json",new{status=after==null?"SCOPED_TYPED_BEFORE_CAPTURED":"SCOPED_TYPED_FINALCASES_PASS",checks=c.Checks.Count,check_names=c.Checks,readonly_verified=true,decoder_sha256=Decoders()});Console.WriteLine(JsonConvert.SerializeObject(new{status="READONLY_COMPLETE",checks=c.Checks.Count}));return 0;
        }catch(Exception error){
            string code=error is InvalidOperationException&&System.Text.RegularExpressions.Regex.IsMatch(error.Message,"^[A-Z0-9_]{1,100}$")?error.Message:
                error is PostgresException pg?"PG_"+pg.SqlState:error.GetType().Name;
            var failure=new{code,last_check=c.Checks.LastOrDefault()??"NONE",checks=c.Checks.Count,states=c.States.Count,documents=c.Docs.Count,ledger=c.Ledger.Count,history=c.History.Count};
            if(privateOutput){try{c.Save("failure.json",failure);}catch{}}
            Console.Error.WriteLine(JsonConvert.SerializeObject(failure));return 1;
        }finally{c.Deadline.Dispose();}
    }
}
