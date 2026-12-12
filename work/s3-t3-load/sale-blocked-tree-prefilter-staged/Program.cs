using System.Diagnostics;
using System.Security.Cryptography;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

static class SaleEquivalence
{
    const string Root="/Users/vokinsilok/DevGame";
    const string Input="work/s3-t3-stand/stands/t3-load-meshy-r1/private/retake-capture-c95f8e9d995646d082a23f05b96dde37/decoder-input.json";
    static string Sha(byte[] value)=>Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
    static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    public static int Main()
    {
        try
        {
            Need(Sha(File.ReadAllBytes(typeof(ExpeditionState).Assembly.Location))=="debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507","FIXTURE_PIN");
            Need(Sha(File.ReadAllBytes(typeof(JsonConvert).Assembly.Location))=="7292d3eb508652d14726749dd27094f2d481aeccf2db6427b62f68a71460897e","JSON_PIN");
            var raw=File.ReadAllBytes(Root+"/"+Input);Need(Sha(raw)=="98b2aca0f89686aac592c901276ebb26e30560d510dbeb7b1b3509ac149ececf","CAPTURE_PIN");
            var input=JObject.Parse(System.Text.Encoding.UTF8.GetString(raw));
            var states=((JArray)input["world_capture"]["characters"]).Select(row=>ExpeditionState.Decode(Convert.FromHexString((string)row["state_hex"]))).ToArray();
            Need(states.Length==50,"FIFTY_STATES");
            const long now=1794068070;
            Guid trader=Guid.Parse("188b8d72-6e8c-4c14-a5d1-1a564a8f1caf");
            var economy=S3Economy.Create((string)input["server_id"],now);S3Economy.AddTrader(economy,trader,"Проверка",now);
            var old=new OldPreview();var next=new NewPreview();int cases=0,rows=0,immutable=0,canQuote=0,reservedRows=0;
            var clock=Stopwatch.StartNew();
            foreach(var state in states)
            {
                state.Validate();
                var locks=new[]{new HashSet<Guid>(),new HashSet<Guid>(state.Items.Where(i=>i.ParentId==Guid.Empty).Take(2).Select(i=>i.Id)),new HashSet<Guid>(state.Items.Where(i=>i.ParentId!=Guid.Empty).Select(i=>i.Id))};
                foreach(string gate in new[]{"","Персонаж занят другим действием"})
                foreach(bool allowed in new[]{false,true})
                foreach(var locked in locks)
                {
                    var rights=new S3TradeAccess{Allowed=allowed,AccessRevision="equivalence",TreasuryFundingAllowed=false};
                    byte[] before=state.Encode();string economyBefore=JsonConvert.SerializeObject(economy);
                    var a=old.Project(state,economy,trader,now,gate,locked,rights);
                    Need(before.SequenceEqual(state.Encode())&&economyBefore==JsonConvert.SerializeObject(economy),"OLD_MUTATION");
                    var b=next.Project(state,economy,trader,now,gate,locked,rights);
                    Need(before.SequenceEqual(state.Encode())&&economyBefore==JsonConvert.SerializeObject(economy),"NEW_MUTATION");
                    Need(JToken.DeepEquals(a,b),"FULL_DTO_MISMATCH_"+cases);
                    foreach(var row in b){if((bool)row["canQuote"])canQuote++;if((string)row["reason"]=="Предмет или его часть закреплены за текущим действием")reservedRows++;}
                    cases++;rows+=a.Count;immutable+=2;
                }
            }
            Need(cases==600&&canQuote>0&&reservedRows>0,"COVERAGE");
            var sample=states[0];var noLocks=new HashSet<Guid>();var far=new S3TradeAccess{Allowed=false,AccessRevision="equivalence"};
            (double ms,long bytes) Measure(Func<JArray> run){run();GC.Collect();long bytes=GC.GetAllocatedBytesForCurrentThread();var sw=Stopwatch.StartNew();for(int n=0;n<100;n++)run();sw.Stop();return(sw.Elapsed.TotalMilliseconds,GC.GetAllocatedBytesForCurrentThread()-bytes);}
            var oldTime=Measure(()=>old.Project(sample,economy,trader,now,"",noLocks,far));
            var newTime=Measure(()=>next.Project(sample,economy,trader,now,"",noLocks,far));
            var result=new JObject{["status"]="FULL_SALE_ROWS_EQUIVALENT_600",["cases"]=cases,["row_pairs"]=rows,["immutable_checks"]=immutable,["can_quote_rows"]=canQuote,["reserved_rows"]=reservedRows,["elapsed_ms"]=clock.Elapsed.TotalMilliseconds,["blocked100_old_ms"]=oldTime.ms,["blocked100_new_ms"]=newTime.ms,["blocked100_old_alloc_bytes"]=oldTime.bytes,["blocked100_new_alloc_bytes"]=newTime.bytes,["offline_only"]=true,["SQL_or_saved_state_writes"]=false,["capacity_or_T3_PASS"]=false,["limitation"]="Actual old/new sale member; identical boundary inputs for access/reservation/blocking; those unchanged producers and runtime50 are not exercised"};
            using var file=new FileStream(Root+"/work/s3-t3-load/sale-blocked-tree-prefilter-staged/equivalence-result.json",FileMode.CreateNew,FileAccess.Write);using var writer=new StreamWriter(file);writer.WriteLine(result.ToString(Formatting.Indented));
            Console.WriteLine(result.ToString(Formatting.None));return 0;
        }
        catch(Exception error){Console.Error.WriteLine(error.GetType().Name+": "+error.Message);return 1;}
    }
}
