using Newtonsoft.Json.Linq;

if(args.SequenceEqual(new[]{"--help"})){Console.WriteLine("linked-native-continuation; root explicit readonly enable required; no standalone before/replay mode");return 0;}
Reader? reader=null;
try
{
    if(args.Length!=1||args[0]!="linked-native-continuation"||Reader.Env("DEVGAME_QA_ALLOW_OWNED_READ_ONLY")!="1")throw new ReadbackFailure("EXPLICIT_COMPOSITE_READONLY_ENABLE_REQUIRED");
    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(120));
    var input=JObject.Parse(await File.ReadAllTextAsync(Reader.Env("DEVGAME_QA_READBACK_INPUT"),timeout.Token));
    if((int?)input["actor_ordinal"]!=8||(string?)input["composite"]?["mode"]!="linked-native-continuation")throw new ReadbackFailure("FIXED_ACTOR8_COMPOSITE_MODE_REQUIRED");
    reader=new Reader(input,args[0],Reader.Env("DEVGAME_QA_READBACK_OUTPUT"),timeout.Token);
    await reader.Capture();await reader.After();
    reader.Save("checks.json",reader.Checks);
    reader.Save("summary.json",new{status="SCOPED_COMPOSITE_TYPED_PASS",phase=args[0],checks=reader.Checks.Count,actor_ordinal=8,
        read_only_verified=true,snapshot_sha256=Reader.Hash(File.ReadAllBytes(Path.Combine(reader.Output,"snapshot.json"))),
        stored_format=reader.State.SourceFormat,item_count=reader.State.Items.Count,money=reader.State.Money,
        one_uninterrupted_native_run_verified=false,original_failed_summary_rewritten=false,full_historical_wtx_rehash=false,
        body_final_equals_original_before=true,intermediate_cold_thin_body_id_verified=false,direct_server_instance_verified=false,t3_go=false});
    Console.WriteLine("COMPOSITE_TYPED_PASS checks="+reader.Checks.Count+"; read-only; not one uninterrupted native run");return 0;
}
catch(Exception error)
{
    string code=error is ReadbackFailure f?f.Code:"COMPOSITE_TYPED_FAILED";
    if(reader!=null)reader.Save("summary.json",new{status="FAIL",phase="linked-native-continuation",code,checks=reader.Checks.Count,t3_go=false});
    Console.Error.WriteLine(code);return 1;
}
