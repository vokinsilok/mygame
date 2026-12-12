using System.Diagnostics;
using System.Security.Cryptography;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Spawn=DevGame.S1;

static class SpawnSupplyEquivalence
{
    const string Root="/Users/vokinsilok/DevGame";
    const long Now=1794069900;
    static readonly Guid World=Guid.Parse("8c602664-a183-4e3e-8b49-37dc65132e67");
    static readonly OldSpawnPreview Old=new();static readonly NewSpawnPreview New=new();
    static int Cases,Allowed,GroupAllowed,Denied;static readonly HashSet<string> Reasons=new();
    static string Sha(byte[] b)=>Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
    static void Need(bool ok,string code){if(!ok)throw new InvalidOperationException(code);}
    static string Wire(object value)=>JsonConvert.SerializeObject(value);
    static void Check(ExpeditionState original,string family,bool near,bool group,string kind,string id)
    {
        var state=original.Copy();state.Money=100000;
        if(family=="sleeping")state.Vitals.Sleeping=true;
        if(family=="dead")state=S2Rules.ProposeDamage(state,S2BodyPart.Head,500);
        if(family=="funds")state.Money=0;
        state.Validate();var actor=state.CharacterId;
        var spawn=Spawn.S3SpawnRules.CreateState(World);var society=S3SocietyRules.CreateState(World);
        var settings=Spawn.S3SpawnRules.CreateDefaultSettings(World);
        var access=new Spawn.S3SpawnAccess{ServerId=World,ActorId=actor,Level=11,SupplyOperatorNear=near};
        long now=Now;
        if(family.StartsWith("group_"))
        {
            var gid=Guid.Parse("0adc380c-d629-4562-8413-cb1072148a9e");var rank=Guid.NewGuid();
            var team=new S3SocietyGroup{Id=gid,LeaderId=actor,InitialRankId=rank,Kind=S3SocietyKind.Squad,Name="Проверка",Tag="QA",CreatedUnixSeconds=Now-60,Experience=9000,TreasuryBalance=10000};
            team.Ranks.Add(new S3SocietyRank{Id=rank,Name="Участник",Permissions=S3SocietyPermission.All});
            team.Members.Add(new S3SocietyMember{CharacterId=actor,RankId=rank,MembershipId=Guid.NewGuid(),JoinedUnixSeconds=Now-60});society.Groups.Add(team);
            access.CurrentGroupId=gid;access.CurrentGroupLevel=4;
            if(family=="group_level_changed")access.CurrentGroupLevel=3;
            if(family=="group_treasury_empty")team.TreasuryBalance=0;
            if(family=="group_rank_denied"){team.LeaderId=Guid.NewGuid();team.Ranks[0].Permissions=S3SocietyPermission.None;}
        }
        switch(family)
        {
            case "time_invalid":now=0;break;
            case "settings_invalid":settings.MaximumPersonalRights=0;break;
            case "settings_and_sleep":settings.MaximumPersonalRights=0;state.Vitals.Sleeping=true;break;
            case "world_invalid":spawn.ServerId=Guid.NewGuid();break;
            case "society_world_invalid":society.ServerId=Guid.NewGuid();break;
            case "access_world_invalid":access.ServerId=Guid.NewGuid();break;
            case "actor_mismatch":actor=Guid.NewGuid();access.ActorId=actor;break;
            case "membership_changed":access.CurrentGroupId=Guid.NewGuid();break;
            case "group_level_without_group":access.CurrentGroupLevel=2;break;
            case "access_level_invalid":access.Level=0;break;
        }
        string cfg=family=="settings_null"?"null":Wire(settings),rights=family=="access_null"?"null":Wire(access);
        string sw=Wire(spawn),so=Wire(society);byte[] before=state.Encode();
        var a=Old.Project(state,actor,sw,so,cfg,rights,kind,id,group,now);Need(before.SequenceEqual(state.Encode()),"OLD_STATE_MUTATION");
        var b=New.Project(state,actor,sw,so,cfg,rights,kind,id,group,now);Need(before.SequenceEqual(state.Encode()),"NEW_STATE_MUTATION");
        Need(JToken.DeepEquals(a,b),"OFFER_MISMATCH_"+family+"_"+kind+"_"+id+"_"+group+"_"+Cases);
        if((bool?)b["available"]==true){Allowed++;if(group)GroupAllowed++;}else Denied++;
        Reasons.Add((string)b["reason"]??(string)b["uncaught_type"]??"");Cases++;
    }
    public static int Main()
    {
        try
        {
            Need(Sha(File.ReadAllBytes(typeof(ExpeditionState).Assembly.Location))=="debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507","FIXTURE_PIN");
            Need(Sha(File.ReadAllBytes(typeof(JsonConvert).Assembly.Location))=="7292d3eb508652d14726749dd27094f2d481aeccf2db6427b62f68a71460897e","JSON_PIN");
            byte[] raw=File.ReadAllBytes(Root+"/work/s3-t3-stand/stands/t3-load-meshy-r1/private/retake-capture-f0edee4d97a6487d8f0831903b4e548b/decoder-input.json");
            Need(Sha(raw)=="13d646959036b83d0a8fa62727c3576f0b507157162a076036e56dd902f909bd","RAW50_PIN");
            var j=JObject.Parse(System.Text.Encoding.UTF8.GetString(raw));var states=((JArray)j["world_capture"]["characters"]).Select(r=>ExpeditionState.Decode(Convert.FromHexString((string)r["state_hex"]))).ToArray();Need(states.Length==50,"FIFTY_STATES");
            var definitions=new[]{("Point","road"),("Kit","reinforced"),("Point","unknown")};
            foreach(var state in states)foreach(string family in new[]{"normal","sleeping","dead","funds"})foreach(bool near in new[]{false,true})foreach(bool group in new[]{false,true})foreach(var def in definitions)Check(state,family,near,group,def.Item1,def.Item2);
            foreach(var state in states.Take(3))foreach(string family in new[]{"time_invalid","settings_invalid","settings_and_sleep","world_invalid","society_world_invalid","access_world_invalid","actor_mismatch","membership_changed","group_level_without_group","access_level_invalid","settings_null","access_null","group_ok","group_level_changed","group_treasury_empty","group_rank_denied"})foreach(bool near in new[]{false,true})foreach(bool group in new[]{false,true})foreach(var def in definitions)Check(state,family,near,group,def.Item1,def.Item2);
            using(var diagnostic=new FileStream(Root+"/work/s3-t3-load/view-copy-supply-prefix-staged/spawn-v5-coverage-diagnostic.json",FileMode.CreateNew,FileAccess.Write))using(var coverageWriter=new StreamWriter(diagnostic))coverageWriter.WriteLine(JsonConvert.SerializeObject(new{Cases,Allowed,GroupAllowed,Denied,Reasons}));
            Need(Allowed>0&&GroupAllowed>0&&Denied>0&&Reasons.Any(x=>x.Contains("SUPPLY_OPERATOR"))&&Reasons.Any(x=>x.Contains("MEMBERSHIP_CHANGED")),"POSITIVE_AND_PRECEDENCE_COVERAGE");
            var sample=states[0];var spawn=Spawn.S3SpawnRules.CreateState(World);var society=S3SocietyRules.CreateState(World);var settings=Spawn.S3SpawnRules.CreateDefaultSettings(World);var access=new Spawn.S3SpawnAccess{ServerId=World,ActorId=sample.CharacterId,Level=11,SupplyOperatorNear=false};
            string sw=Wire(spawn),so=Wire(society),cfg=Wire(settings),rights=Wire(access);
            (double ms,long bytes) Measure(Func<JObject> run){run();GC.Collect();long bytes=GC.GetAllocatedBytesForCurrentThread();var clock=Stopwatch.StartNew();for(int i=0;i<100;i++)run();clock.Stop();return(clock.Elapsed.TotalMilliseconds,GC.GetAllocatedBytesForCurrentThread()-bytes);}
            var ot=Measure(()=>Old.Project(sample,sample.CharacterId,sw,so,cfg,rights,"Point","road",false,Now));var nt=Measure(()=>New.Project(sample,sample.CharacterId,sw,so,cfg,rights,"Point","road",false,Now));
            var result=new JObject{["status"]="OFFER_DTO_AND_IMMUTABILITY_EQUIVALENT",["cases"]=Cases,["available"]=Allowed,["group_available"]=GroupAllowed,["denied"]=Denied,["reasons"]=JArray.FromObject(Reasons.OrderBy(x=>x)),["input_immutability_checks"]=2*Cases,["blocked100_old_ms"]=ot.ms,["blocked100_new_ms"]=nt.ms,["blocked100_old_alloc_bytes"]=ot.bytes,["blocked100_new_alloc_bytes"]=nt.bytes,["offline_only"]=true,["SQL_or_saved_state_writes"]=false,["Unity_CPU_or_capacity_PASS"]=false,["clock_scope"]="Identical fixed time injection only; personal time now captured before clones and shared by prefix/canonical purchase; actual intents recheck"};
            using var file=new FileStream(Root+"/work/s3-t3-load/view-copy-supply-prefix-staged/spawn-equivalence-result.json",FileMode.CreateNew,FileAccess.Write);using var writer=new StreamWriter(file);writer.WriteLine(result.ToString(Formatting.Indented));Console.WriteLine(result.ToString(Formatting.None));return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e.GetType().Name+": "+e.Message);return 1;}
    }
}
