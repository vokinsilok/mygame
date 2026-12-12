using DevGame.S1;
using DevGame.World.Server;
using Newtonsoft.Json.Linq;
using Npgsql;

if(args.Length>0&&args[0]=="self-check")
{
    int count=0;void Check(bool value){if(!value)throw new Exception("CODEC_SELF_CHECK");count++;}
    void Reject(Action action){try{action();}catch(InvalidOperationException){count++;return;}catch(EndOfStreamException){count++;return;}throw new Exception("CODEC_ACCEPTED_INVALID");}
    Guid actor=Guid.NewGuid(),item=Guid.NewGuid();byte[] bytes=SurvivalCodec.Encode(7,item,ulong.MaxValue,1,"Бинт изготовлен");
    Check(Reader.CanonicalScope("t3-r1",actor,item));
    Check(!Reader.CanonicalScope("t3-calendar-r1",actor,item));
    Check(!Reader.CanonicalScope("t3-r1",actor,actor));
    WorldTransactionResult Receipt(byte[] data,Guid owner)=>new(owner,new[]{new CommittedWorldVersion(owner,1)},Array.Empty<CommittedWorldVersion>(),data,true);
    Check(SurvivalCodec.Read(Receipt(bytes,actor),actor,7,item,ulong.MaxValue,1)=="Бинт изготовлен");
    Reject(()=>SurvivalCodec.Read(Receipt(bytes,Guid.NewGuid()),actor,7,item,ulong.MaxValue,1));
    Reject(()=>SurvivalCodec.Read(Receipt(bytes,actor),actor,6,item,ulong.MaxValue,1));
    Reject(()=>SurvivalCodec.Read(Receipt(bytes,actor),actor,7,Guid.NewGuid(),ulong.MaxValue,1));
    Reject(()=>SurvivalCodec.Read(Receipt(bytes.Concat(new byte[]{0}).ToArray(),actor),actor,7,item,ulong.MaxValue,1));
    Reject(()=>SurvivalCodec.Read(Receipt(bytes.Take(5).ToArray(),actor),actor,7,item,ulong.MaxValue,1));
    var state=ExpeditionState.Create(actor,0,1,6);Check(ExpeditionState.Decode(state.Encode()).SourceFormat==6);
    if(args.Length==2){var legacy=ExpeditionState.Decode(File.ReadAllBytes(args[1]));Check(legacy.SourceFormat==5);}
    Console.WriteLine("PROVENANCE_LOCAL_CODEC_PASS checks="+count+"; database/network/server calls=0");return;
}
Reader? reader=null;
try
{
    if(args.Length!=1||args[0] is not("before" or "after"))throw new ReadbackFailure("EXPLICIT_MODE_REQUIRED");
    if(Reader.Env("DEVGAME_QA_ALLOW_OWNED_READ_ONLY")!="1")throw new ReadbackFailure("EXPLICIT_OWNED_READ_ONLY_ENABLE_REQUIRED");
    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(120));
    var input=JObject.Parse(await File.ReadAllTextAsync(Reader.Env("DEVGAME_QA_READBACK_INPUT"),timeout.Token));
    reader=new Reader(input,args[0],Reader.Env("DEVGAME_QA_READBACK_OUTPUT"),timeout.Token);
    await reader.Capture();
    if(args[0]=="before")reader.Before();else await reader.After();
    var summary=new{status="PASS",phase=args[0],checks=reader.Checks.Count,actor_ordinal=(int)input["actor_ordinal"]!,
        stored_format=(int)reader.Snapshot["format"]!,version=(long)reader.Snapshot["version"]!,money=reader.State.Money,
        item_count=reader.State.Items.Count,state_sha256=(string)reader.Snapshot["state_sha256"]!,
        snapshot_sha256=Reader.Hash(File.ReadAllBytes(Path.Combine(reader.Output,"snapshot.json"))),
        read_only_verified=true,typed_phase_complete=true,t3_go=false,own_processes_remaining=0,
        coverage_limits=new[]{"Historical full WorldTransaction fingerprint cannot be reconstructed from latest-state APIs; real 32-byte hashes/prefix/action/actor checked",
            "Harvest raw count exact before/after replay delta not isolated from ordinary checkpoint/regeneration; one accepted harvest write per G is checked through receipts/events",
            "Fully consumed acquisition rows may be pruned; immutable source event + run time + exact submit receipt + remainder/archive proof checked",
            "No target damage, forced lifetime barriers, pending race, recovery/load/soak/Windows proof"}};
    reader.Save("summary.json",summary);reader.Save("checks.json",reader.Checks);
    Console.WriteLine("PROVENANCE_READBACK_"+args[0].ToUpperInvariant()+"_PASS checks="+reader.Checks.Count+"; read-only; no T3 GO");
}
catch(Exception error)
{
    string code=error is ReadbackFailure failed?failed.Code:error.GetType().Name;
    var causes=new List<object>();for(Exception? next=error;next!=null;next=next.InnerException)causes.Add(new{type=next.GetType().Name,
        socket=next is System.Net.Sockets.SocketException socket?socket.SocketErrorCode.ToString():null,sqlstate=next is PostgresException pg?pg.SqlState:null});
    var output=Reader.Env("DEVGAME_QA_READBACK_OUTPUT");string path=Path.Combine(output,"summary.json");
    File.WriteAllText(path,Newtonsoft.Json.JsonConvert.SerializeObject(new{status="FAIL",phase=args.FirstOrDefault(),code,causes,checks=reader?.Checks.Count??0,t3_go=false})+"\n");
    File.SetUnixFileMode(path,UnixFileMode.UserRead|UnixFileMode.UserWrite);
    Console.Error.WriteLine("PROVENANCE_READBACK_FAIL "+code);Environment.ExitCode=1;
}
