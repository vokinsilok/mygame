using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DevGame.S1;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Npgsql;

internal sealed partial class Reader
{
    internal const string Purpose="devgame-s3-qa-v1";
    internal readonly JObject Input;
    internal readonly Guid Server,Actor;
    internal readonly string Run,Mode,Output;
    internal readonly List<string> Checks=new();
    internal readonly CancellationToken Token;
    internal readonly PostgreSqlCharacterStore Store;
    readonly NpgsqlConnectionStringBuilder connection;
    internal JObject Snapshot=null!;
    internal ExpeditionState State=null!;
    internal S3ProgressState Progress=null!;
    internal S3EconomyState Economy=null!;
    internal readonly Dictionary<Guid,WorldTransactionResult> Receipts=new();
    internal readonly Dictionary<Guid,S3AuthoritativeEvent> Events=new();
    internal readonly List<JObject> Histories=new();
    internal static bool CanonicalScope(string run,Guid actor,Guid bootstrapOwner)
        =>run=="t3-r1"&&actor!=Guid.Empty&&bootstrapOwner!=Guid.Empty&&actor!=bootstrapOwner;
    internal Reader(JObject input,string mode,string output,CancellationToken token)
    {
        Input=input;Mode=mode;Output=output;Token=token;
        Run=Env("DEVGAME_S3_QA_RUN_ID");Server=Guid.ParseExact(Env("DEVGAME_S3_QA_SERVER_ID"),"D");Actor=Guid.ParseExact((string)input["actor_id"]!,"D");
        Check(Guid.TryParseExact((string?)input["bootstrap_owner_id"],"D",out var owner)
            &&CanonicalScope((string?)input["run"]??"",Actor,owner),"CANONICAL_T3_R1_ORDINARY_NOT_BOOTSTRAP_OWNER");
        Check(Regex.IsMatch(Run,"^[0-9a-f]{32}$")&&Run!=new string('0',32)&&Server!=Guid.Empty&&Actor!=Guid.Empty
            &&Server.ToString("D")!="75e6925e-44e7-4786-9a25-6cb21ff6f904"&&Env("DEVGAME_S3_QA_PURPOSE")==Purpose
            &&Env("DEVGAME_WORLD_ID")==Server.ToString("D")&&Env("DEVGAME_SERVER_ID")==Server.ToString("D")
            &&(string?)input["purpose"]==Purpose&&(string?)input["run_id"]==Run&&(string?)input["server_id"]==Server.ToString("D")
            &&(int?)input["actor_ordinal"] is 8 or 9,"OWNED_NAMESPACE");
        connection=new NpgsqlConnectionStringBuilder(Env("DEVGAME_WORLD_DATABASE"));
        Check(connection.Host=="127.0.0.1"&&connection.Port==55432&&connection.Database=="s3qa_"+Run+"_world"&&connection.Username==connection.Database,"OWNED_PG");
        connection.Options="-c default_transaction_read_only=on -c statement_timeout=15000 -c lock_timeout=2000";
        connection.Pooling=false;connection.ApplicationName="devgame-s3-provenance-readback";
        Store=new PostgreSqlCharacterStore(()=>new NpgsqlConnection(connection.ConnectionString));
    }
    internal static string Env(string key)=>Environment.GetEnvironmentVariable(key)??throw new ReadbackFailure("ENV_MISSING");
    internal static string Hash(byte[] bytes)=>Convert.ToHexStringLower(SHA256.HashData(bytes));
    internal static Guid D(Guid id,string role)=>S1InventoryCatalog.DeterministicId(id,role);
    internal void Check(bool value,string code){if(!value)throw new ReadbackFailure(code);Checks.Add(code);}
    internal void Save(string name,object value)
    {
        string path=Path.Combine(Output,name);File.WriteAllText(path,JsonConvert.SerializeObject(value,Formatting.Indented)+"\n");
        File.SetUnixFileMode(path,UnixFileMode.UserRead|UnixFileMode.UserWrite);
    }
    internal static JObject Core(ExpeditionState state)=>new(){["money"]=state.Money,["items"]=new JArray(state.Items.OrderBy(i=>i.Id.ToString("D"),StringComparer.Ordinal).Select(i=>new JObject{
        ["id"]=i.Id.ToString("D"),["parent"]=i.ParentId.ToString("D"),["template"]=(int)i.Template,["slot"]=(int)i.Slot,["quantity"]=i.Quantity,
        ["condition"]=i.H,["maximum"]=i.M,["charge"]=i.Template==S1ItemTemplate.Water?i.WaterMl:i.ChargeSeconds,["waterMl"]=i.WaterMl,
        ["boltState"]=(int)i.BoltState,["chamberState"]=(int)i.ChamberState}))};
    internal static JObject Xp(ExpeditionState state)
    {
        var result=new JObject{["GeneralXp"]=state.Skills.GeneralXp};
        foreach(var skill in Enum.GetValues<S3Skill>().Where(s=>s!=S3Skill.None))result[skill+"Xp"]=state.GetSkillXp(skill);
        return result;
    }
    internal void MatchCore(ExpeditionState state,JObject expected,string code)
    {
        Check(state.Money==(int)expected["money"]!,code+"_MONEY");
        var rows=((JArray)expected["items"]!).Cast<JObject>().ToDictionary(i=>Guid.Parse((string)i["id"]!));
        Check(rows.Count==state.Items.Count&&state.Items.Select(i=>i.Id).Distinct().Count()==rows.Count&&state.Items.All(i=>rows.ContainsKey(i.Id)),code+"_ALL_UIDS");
        foreach(var item in state.Items)
        {
            var row=rows[item.Id];float charge=item.Template==S1ItemTemplate.Water?item.WaterMl:item.ChargeSeconds;
            Check(Guid.Parse((string)row["parent"]!)==item.ParentId&&(int)row["template"]! == (int)item.Template&&(int)row["slot"]! == (int)item.Slot
                &&(int)row["quantity"]! == item.Quantity&&(float)row["condition"]! == item.H&&(float)row["maximum"]! == item.M
                &&(float)row["charge"]! == charge&&(int)row["waterMl"]! == item.WaterMl&&(int)row["boltState"]! == (int)item.BoltState
                &&(int)row["chamberState"]! == (int)item.ChamberState,code+"_ITEM_"+Checks.Count);
        }
    }
    static JObject Entity(WorldEntityRecord row)=>new(){["id"]=row.EntityId.ToString("D"),["kind"]=row.Kind,["version"]=row.Version,["format"]=row.FormatVersion,
        ["tombstone"]=row.Tombstone,["payload_base64"]=Convert.ToBase64String(row.Payload),["payload_sha256"]=Hash(row.Payload)};
    internal async Task Capture()
    {
        await using var db=new NpgsqlConnection(connection.ConnectionString);await db.OpenAsync(Token);
        await using(var cmd=new NpgsqlCommand("SELECT current_database(),current_setting('default_transaction_read_only'),current_setting('transaction_read_only')",db))
        await using(var read=await cmd.ExecuteReaderAsync(Token))
        {await read.ReadAsync(Token);Check(read.GetString(0)==connection.Database&&read.GetString(1)=="on"&&read.GetString(2)=="on","PG_BOTH_READ_ONLY_FLAGS");}
        var stored=await Store.LoadAsync(Server,Actor,Token);
        Check(stored!=null&&stored.FormatVersion>=1&&stored.FormatVersion<=6,"STORED_READ1_TO6");
        State=ExpeditionState.Decode(stored!.State);State.Validate();
        Check(State.CharacterId==Actor&&State.SourceFormat==stored.FormatVersion,"DECODE_SOURCE_FORMAT_MATCHES_STORED_NO_MIGRATION_WRITE");
        var docs=new JObject();
        foreach(var name in new[]{"progress","economy"})
        {
            var row=await Store.ReadEntityAsync(Server,D(Server,"s3-"+name),Token);
            Check(row!=null&&row.Kind=="s3-"+name&&row.FormatVersion==1&&!row.Tombstone,"TYPED_DOCUMENT_"+name);
            docs[name]=Entity(row!);
        }
        var settings=new JsonSerializerSettings{ObjectCreationHandling=ObjectCreationHandling.Replace};
        Progress=JsonConvert.DeserializeObject<S3ProgressState>(Encoding.UTF8.GetString(Convert.FromBase64String((string)docs["progress"]!["payload_base64"]!)),settings)!;
        Economy=JsonConvert.DeserializeObject<S3EconomyState>(Encoding.UTF8.GetString(Convert.FromBase64String((string)docs["economy"]!["payload_base64"]!)),settings)!;
        Check(Progress.ServerId==Server&&Economy.ServerId==Server.ToString("D"),"DOCUMENT_NAMESPACE");S3ProgressRules.ValidateForPersistence(Progress);Economy.Validate();
        var ledger=new JArray();
        await using(var cmd=new NpgsqlCommand("SELECT operation_id,version,fingerprint,result,world_receipt FROM devgame_world.operations WHERE server_id=@server AND character_id=@actor ORDER BY version LIMIT 1025",db))
        {
            cmd.Parameters.AddWithValue("server",Server);cmd.Parameters.AddWithValue("actor",Actor);
            await using var read=await cmd.ExecuteReaderAsync(Token);
            while(await read.ReadAsync(Token))
            {
                byte[] fp=(byte[])read.GetValue(2),result=(byte[])read.GetValue(3);Check(fp.Length==32,"PERSISTED_FINGERPRINT32");
                ledger.Add(new JObject{["operation"]=read.GetGuid(0).ToString("D"),["version"]=read.GetInt64(1),["fingerprint"]=Convert.ToHexStringLower(fp),
                    ["result_sha256"]=Hash(result),["world_receipt_sha256"]=read.IsDBNull(4)?null:Hash((byte[])read.GetValue(4))});
            }
        }
        Check(ledger.Count<1025&&ledger.Select(r=>(string)r["operation"]!).Distinct().Count()==ledger.Count,"BOUNDED_UNIQUE_ACTOR_LEDGER");
        var entityRows=new JArray();Guid? cursor=null;
        for(int page=0;page<16;page++)
        {
            var rows=await Store.ReadEntitiesPageByKindAsync(Server,new[]{"s3-event-receipt","s3-history-provenance"},cursor,128,Token);
            foreach(var row in rows)
            {
                cursor=row.EntityId;var body=JObject.Parse(Encoding.UTF8.GetString(row.Payload));
                if(row.Kind=="s3-event-receipt")
                {
                    var evt=body["Event"]!.ToObject<S3AuthoritativeEvent>()!;if(evt.Actor!=Actor)continue;
                    Check((string?)body["ServerId"]==Server.ToString("D")&&(string?)body["ActorId"]==Actor.ToString("D")
                        &&row.FormatVersion==1&&!row.Tombstone&&row.Version==1&&row.EntityId==D(evt.Id,"s3-event-receipt"),"TYPED_EVENT_ENVELOPE");
                    Check(Events.TryAdd(evt.Id,evt),"UNIQUE_EVENT_ID");
                    var saved=Entity(row);saved["decoded"]=body;entityRows.Add(saved);
                }
                else
                {
                    var own=((JArray)body["rows"]!).Where(r=>Guid.TryParse((string?)r["ProofBefore"]?["ProducerId"],out var producer)&&producer==Actor).ToArray();
                    if(own.Length==0)continue;
                    Check((string?)body["server"]==Server.ToString("D")&&(string?)body["kind"]=="provenance"&&(int?)body["format"]==1
                        &&row.FormatVersion==1&&!row.Tombstone&&row.Version==1,"TYPED_HISTORY_ENVELOPE");
                    foreach(var proof in own)Histories.Add(new JObject{["entity_id"]=row.EntityId.ToString("D"),["operation"]=body["operation"]!.DeepClone(),["row"]=proof.DeepClone()});
                    var saved=Entity(row);saved["decoded"]=body;entityRows.Add(saved);
                }
            }
            if(rows.Count<128)break;Check(page<15,"ENTITY_PAGE_BOUND");
        }
        var stock=new JObject();for(int source=0;source<2;source++)
        {var row=await Store.ReadEntityAsync(Server,D(Server,"s2-source-"+source),Token);stock[source.ToString()]=row==null?JValue.CreateNull():Entity(row);}
        var stable=await Store.LoadAsync(Server,Actor,Token);
        Check(stable!=null&&stable.Version==stored.Version&&stable.FormatVersion==stored.FormatVersion&&stable.State.SequenceEqual(stored.State),"ACTOR_STABLE_DURING_SNAPSHOT");
        Snapshot=new JObject{["purpose"]=Purpose,["mode"]=Mode,["run"]="t3-r1",["run_id"]=Run,["server_id"]=Server.ToString("D"),["actor_id"]=Actor.ToString("D"),
            ["actor_ordinal"]=Input["actor_ordinal"]!.DeepClone(),["captured_utc"]=DateTimeOffset.UtcNow,["format"]=stored.FormatVersion,["version"]=stored.Version,
            ["state_base64"]=Convert.ToBase64String(stored.State),["state_sha256"]=Hash(stored.State),["core"]=Core(State),["xp"]=Xp(State),["documents"]=docs,
            ["ledger"]=ledger,["entities"]=entityRows,["stock"]=stock,["read_only_verified"]=true};
        Save("snapshot.json",Snapshot);
    }
    internal async Task<WorldTransactionResult> Op(Guid op)
    {
        var rows=((JArray)Snapshot["ledger"]!).Where(r=>(string?)r["operation"]==op.ToString("D")).ToArray();Check(rows.Length==1,"OP_LEDGER_ONCE");
        var single=await Store.LoadOperationAsync(Server,op,Token);var world=await Store.LoadWorldOperationAsync(Server,op,Token);
        Check(single!=null&&world!=null&&single.CharacterId==Actor&&world.ActorCharacterId==Actor&&single.Version==(long)rows[0]["version"]!
            &&single.Version<=(long)Snapshot["version"]!
            &&world.Characters.Single(v=>v.Id==Actor).Version==single.Version&&single.Result.SequenceEqual(world.Result)
            &&Hash(world.Result)==(string)rows[0]["result_sha256"]!,"PRODUCTION_OPERATION_ACTOR_RESULT_VERSIONS");
        Receipts[op]=world!;return world!;
    }
    internal async Task Absent(Guid op,string label)
    {
        Check(!((JArray)Snapshot["ledger"]!).Any(r=>(string?)r["operation"]==op.ToString("D"))
            &&await Store.LoadOperationAsync(Server,op,Token)==null&&await Store.LoadWorldOperationAsync(Server,op,Token)==null,label);
    }
    internal Guid NativeOp(string label)=>Guid.Parse((string)Input["native_steps"]![label]!["operation"]!);
    internal JObject NativeStep(string label)=>(JObject)Input["native_steps"]![label]!["sample"]!;
    internal void EventInReceipt(Guid op,Guid eventId,S3ProgressEventKind kind,S1ItemTemplate type,int quantity,Guid item)
    {
        Check(Events.TryGetValue(eventId,out var e)&&e.Actor==Actor&&e.Kind==kind&&e.Successful&&e.Quantity==quantity&&e.ItemTemplate==type&&e.ItemId==item
            &&Progress.ProcessedEvents.Contains(eventId)&&Receipts[op].Entities.Count(r=>r.Id==D(eventId,"s3-event-receipt")&&r.Version==1)==1,"EVENT_RECEIPT_ATOMIC_TYPED");
    }
}
internal sealed class ReadbackFailure(string code):Exception {internal string Code=>code;}
