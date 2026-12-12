using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DevGame.S1;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Npgsql;

// Explicit read APIs only. PostgreSQL startup options force every connection read-only.
const string Purpose = "devgame-s3-qa-v1";
var checks = new List<string>();
string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new ReadbackFailure("ENV_MISSING");
void Check(bool valid, string name) { if (!valid) throw new ReadbackFailure(name); checks.Add(name); }
string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
void Save(string name, object value)
{
    var path = Path.Combine(Env("DEVGAME_QA_READBACK_OUTPUT"), name);
    File.WriteAllText(path, JsonConvert.SerializeObject(value, Formatting.Indented) + "\n");
    File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
}
try
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90)); var token = timeout.Token;
    var input = JObject.Parse(await File.ReadAllTextAsync(Env("DEVGAME_QA_READBACK_INPUT"), token));
    var required = (JObject)input["required"]!; var native = (JObject)input["native_summary"]!;
    var run = Env("DEVGAME_S3_QA_RUN_ID"); var server = Guid.ParseExact(Env("DEVGAME_S3_QA_SERVER_ID"), "D");
    var actor = Guid.ParseExact((string)required["actor_id"]!, "D");
    var F = Guid.ParseExact((string)required["fire_operation"]!, "D");
    var L = Guid.ParseExact((string)required["load_operation"]!, "D");
    var L2 = Guid.ParseExact((string)required["new_rejected_operation"]!, "D");
    Check(Regex.IsMatch(run, "^[0-9a-f]{32}$") && run != new string('0',32) && server != Guid.Empty
        && server.ToString("D") != "75e6925e-44e7-4786-9a25-6cb21ff6f904"
        && Env("DEVGAME_S3_QA_PURPOSE") == Purpose && Env("DEVGAME_WORLD_ID") == server.ToString("D")
        && Env("DEVGAME_SERVER_ID") == server.ToString("D") && (string?)required["purpose"] == Purpose
        && (string?)required["run_id"] == run && (string?)required["server_id"] == server.ToString("D")
        && (int?)required["actor_ordinal"] == 4 && actor != Guid.Empty && new[]{F,L,L2}.Distinct().Count() == 3, "ISOLATION");
    Check((bool?)native["native_targeted_complete"] == true && (bool?)native["lease_cleanup_confirmed"] == true
        && native["failure"]!.Type == JTokenType.Null && native["cleanup_error"]!.Type == JTokenType.Null, "NATIVE_CLEANUP_COMPLETE");
    var builder = new NpgsqlConnectionStringBuilder(Env("DEVGAME_WORLD_DATABASE"));
    Check(builder.Host == "127.0.0.1" && builder.Port == 55432 && builder.Database == "s3qa_"+run+"_world"
        && builder.Username == builder.Database, "OWNED_PG_NAMESPACE");
    builder.Options = "-c default_transaction_read_only=on -c statement_timeout=15000 -c lock_timeout=2000";
    builder.ApplicationName = "devgame-s3-qa-readback"; builder.Pooling = false;
    var store = new PostgreSqlCharacterStore(() => new NpgsqlConnection(builder.ConnectionString));
    await using var connection = new NpgsqlConnection(builder.ConnectionString); await connection.OpenAsync(token);
    await using(var cmd = new NpgsqlCommand("SELECT current_database(),current_setting('default_transaction_read_only'),current_setting('transaction_read_only')", connection))
    await using(var reader = await cmd.ExecuteReaderAsync(token))
    { await reader.ReadAsync(token); Check(reader.GetString(0) == builder.Database && reader.GetString(1) == "on" && reader.GetString(2) == "on", "PG_ENFORCED_READ_ONLY"); }
    var saved = await store.LoadAsync(server, actor, token); Check(saved != null && saved.FormatVersion == 6, "PERSISTED_FORMAT6");
    var state = ExpeditionState.Decode(saved!.State); state.Validate();
    Check(state.SourceFormat == 6 && state.CharacterId == actor, "DECODED_ACTOR4");
    var expected = (JObject)required["expected_final_native_core"]!;
    var rows = ((JArray)expected["items"]!).Cast<JObject>().ToDictionary(i => Guid.Parse((string)i["id"]!));
    Check(rows.Count == state.Items.Count && state.Items.Select(i=>i.Id).Distinct().Count() == rows.Count
        && state.Items.All(i=>rows.ContainsKey(i.Id)), "EXACT_ALL_UIDS");
    foreach(var item in state.Items)
    {
        var row = rows[item.Id]; float charge = item.Template == S1ItemTemplate.Water ? item.WaterMl : item.ChargeSeconds;
        Check(Guid.Parse((string)row["parent"]!) == item.ParentId && (int)row["template"]! == (int)item.Template
            && (int)row["slot"]! == (int)item.Slot && (int)row["quantity"]! == item.Quantity
            && (float)row["condition"]! == item.H && (float)row["maximum"]! == item.M
            && (float)row["charge"]! == charge && (int)row["waterMl"]! == item.WaterMl
            && (int)row["boltState"]! == (int)item.BoltState && (int)row["chamberState"]! == (int)item.ChamberState, "ITEM_EXACT_"+checks.Count);
    }
    Check(state.Money == (int)expected["money"]! && state.Money == (int)native["final_money"]!, "EXACT_MONEY");
    var weapon = state.Items.Single(i=>i.Template == S1ItemTemplate.M700);
    var mag = state.Items.Single(i=>i.Template == S1ItemTemplate.M700FixedMagazine && i.ParentId == weapon.Id);
    var ammo = state.Items.Where(i=>i.Template == S1ItemTemplate.Ammo308).ToArray();
    Check(weapon.BoltState == S3BoltState.Open && weapon.ChamberState == S3ChamberState.Empty
        && ammo.Where(i=>i.ParentId == Guid.Empty).Sum(i=>i.Quantity) == 4
        && ammo.Where(i=>i.ParentId == mag.Id).Sum(i=>i.Quantity) == 1
        && ammo.Where(i=>i.ParentId == weapon.Id).Sum(i=>i.Quantity) == 0
        && ammo.Sum(i=>i.Quantity) == 5 && state.HandsId == weapon.Id && !state.Vitals.Sleeping, "FINAL_M700_AMMO_HANDS_WAKE");
    var f = await store.LoadOperationAsync(server,F,token); var l = await store.LoadOperationAsync(server,L,token);
    var fw = await store.LoadWorldOperationAsync(server,F,token); var lw = await store.LoadWorldOperationAsync(server,L,token);
    Check(f != null && l != null && fw != null && lw != null && f.CharacterId == actor && l.CharacterId == actor
        && fw.ActorCharacterId == actor && lw.ActorCharacterId == actor, "F_L_RECEIPT_ACTOR4");
    var fAim = input["fire_reply"]!["response"]!["sent_aim"]!;
    var fMessage = S3WeaponReceipt.Read(f!.Result, ExpeditionAction.Fire, (float)fAim["x"]!, (float)fAim["y"]!, (float)fAim["z"]!);
    var lMessage = S3WeaponReceipt.Read(l!.Result, ExpeditionAction.LoadFixedRound, 0, 0, 0);
    Check(fMessage == S3WeaponRules.Message(ExpeditionAction.Fire) && lMessage == S3WeaponRules.Message(ExpeditionAction.LoadFixedRound)
        && f.Result.SequenceEqual(fw!.Result) && l.Result.SequenceEqual(lw!.Result), "PRODUCTION_RECEIPT_ACTION_AIM_BINDING");
    Check(fw!.Characters.Single().Id == actor && lw!.Characters.Single().Id == actor
        && fw.Characters.Single().Version == f.Version && lw.Characters.Single().Version == l.Version
        && f.Version < l.Version && l.Version <= saved.Version, "RECEIPT_CHARACTER_VERSIONS");
    Check(await store.LoadOperationAsync(server,L2,token) == null && await store.LoadWorldOperationAsync(server,L2,token) == null, "REJECTED_L2_ABSENT");
    var counts = new Dictionary<Guid,int>(); var ledger = new List<object>(); var versions = new List<long>();
    await using(var cmd = new NpgsqlCommand("SELECT operation_id,version,world_receipt IS NOT NULL FROM devgame_world.operations WHERE server_id=@server AND character_id=@actor ORDER BY version LIMIT 129", connection))
    {
        cmd.Parameters.AddWithValue("server",server);cmd.Parameters.AddWithValue("actor",actor);
        await using var reader = await cmd.ExecuteReaderAsync(token);
        while(await reader.ReadAsync(token)) { var op=reader.GetGuid(0);var version=reader.GetInt64(1);counts[op]=counts.GetValueOrDefault(op)+1;versions.Add(version);ledger.Add(new{operation=op,version,world_receipt=reader.GetBoolean(2)}); }
    }
    Check(ledger.Count < 129 && counts.GetValueOrDefault(F) == 1 && counts.GetValueOrDefault(L) == 1 && !counts.ContainsKey(L2), "LEDGER_F1_L1_L2ZERO");
    Check(versions.Distinct().Count() == versions.Count && versions.Max() == saved.Version, "LEDGER_UNIQUE_VERSIONS_FINAL_MATCH");
    var eventId = S1InventoryCatalog.DeterministicId(F,"s3-result");
    var receiptId = S1InventoryCatalog.DeterministicId(eventId,"s3-event-receipt");
    var eventRows = new List<object>(); int fireCount=0; Guid? cursor=null; WorldEntityRecord? fireRecord=null;
    for(int page=0;page<8;page++)
    {
        var records=await store.ReadEntitiesPageByKindAsync(server,new[]{"s3-event-receipt"},cursor,128,token);
        foreach(var record in records)
        {
            cursor=record.EntityId;var body=JObject.Parse(Encoding.UTF8.GetString(record.Payload));
            if((string?)body["OperationId"] != F.ToString("D"))continue;
            var evt=body["Event"]!.ToObject<S3AuthoritativeEvent>()!;
            Check(record.FormatVersion==1&&!record.Tombstone&&record.Version==1&&(string?)body["ServerId"]==server.ToString("D")
                &&(string?)body["ActorId"]==actor.ToString("D")&&evt.Actor==actor&&evt.Id==eventId&&evt.Kind==S3ProgressEventKind.WorldAction&&evt.Action=="fire"&&evt.Successful
                &&evt.ItemId==Guid.Empty&&evt.Quantity==1&&record.EntityId==receiptId,"TYPED_F_FIRE_EVENT");
            fireCount++;fireRecord=record;eventRows.Add(new{record.EntityId,record.Version,record.FormatVersion,payload=body});
        }
        if(records.Count<128)break;
        Check(page<7,"EVENT_PAGE_BOUND");
    }
    Check(fireCount==1&&fireRecord!=null&&fw.Entities.Count(e=>e.Id==receiptId&&e.Version==1)==1,"EXACT_ONE_F_EVENT_IN_WORLD_RECEIPT");
    var progressRecord=await store.ReadEntityAsync(server,S1InventoryCatalog.DeterministicId(server,"s3-progress"),token);
    Check(progressRecord!=null&&progressRecord.FormatVersion==1&&!progressRecord.Tombstone,"PROGRESS_DOCUMENT");
    var progress=JsonConvert.DeserializeObject<S3ProgressState>(Encoding.UTF8.GetString(progressRecord!.Payload),new JsonSerializerSettings{ObjectCreationHandling=ObjectCreationHandling.Replace})!;
    S3ProgressRules.ValidateForPersistence(progress);
    Check(progress.ServerId==server&&progress.ProcessedEvents.Contains(eventId)&&progress.Provenance.Count(p=>p.EventId==eventId)==0,"F_PROCESSED_NO_ITEM_PROVENANCE_FOR_WORLD_ACTION");
    var trace=(JArray)input["server_trace"]!;
    Check(trace.Count(t=>(string?)t["kind"]=="launch"&&(string?)t["source_operation"]==F.ToString("D"))==1
        &&trace.Count(t=>(string?)t["kind"]=="fault_after_real_commit")==1,"NATIVE_TRACE_ONE_FAULT_ONE_LAUNCH");
    Check((int)input["native_r5"]!["before"]!["money"]! == state.Money && (int)input["native_r5"]!["after"]!["money"]! == state.Money,"NO_WEAPON_MONEY_DELTA");
    Save("private-readback.json",new{purpose=Purpose,run_id=run,server_id=server,actor_id=actor,F,L,L2,format=saved.FormatVersion,version=saved.Version,state_sha256=Hash(saved.State),money=state.Money,items=state.Items,receipt_versions=new{F=f.Version,L=l.Version},receipt_results=new{F=Convert.ToBase64String(f.Result),L=Convert.ToBase64String(l.Result)},ledger,fire_event=eventRows,progress_version=progressRecord.Version,checks});
    Save("summary.json",new{purpose=Purpose,status="PASS",actor_ordinal=4,readonly_enforced=true,format=6,item_count=state.Items.Count,money=state.Money,uid_hash=(string?)native["final_uid_hash"],state_sha256=Hash(saved.State),character_version=saved.Version,F_count=counts[F],L_count=counts[L],L2_count=counts.GetValueOrDefault(L2),fire_event_count=fireCount,ledger_rows=ledger.Count,F_version=f.Version,L_version=l.Version,checks=checks.Count,durable_typed_readback_complete=true,t3_go=false,processes_started=new string[0],not_verified=new[]{"target damage","disconnect barriers","pending cancellation race","server crash/restart","load/recovery/soak"}});
    Console.WriteLine("S3_TYPED_READBACK_PASS checks="+checks.Count+" format6 items="+state.Items.Count+" money="+state.Money+" F1/L1/L2zero/fire1; read-only");
}
catch(Exception error)
{
    string code=error is ReadbackFailure failure?failure.Code:error.GetType().Name;
    var causes=new List<object>();for(Exception? cause=error;cause!=null;cause=cause.InnerException)
        causes.Add(new{type=cause.GetType().Name,socket=cause is System.Net.Sockets.SocketException socket?socket.SocketErrorCode.ToString():null,sqlstate=cause is PostgresException pg?pg.SqlState:null});
    Save("summary.json",new{status="FAIL",code,causes,checks=checks.Count,readonly_only=true,t3_go=false});
    Console.Error.WriteLine("S3_TYPED_READBACK_FAIL "+code); Environment.ExitCode=1;
}
sealed class ReadbackFailure(string code):Exception {public string Code {get;}=code;}
