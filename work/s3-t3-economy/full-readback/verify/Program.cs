using System.Security.Cryptography;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// OFFLINE: только чтение уже зафиксированных JSON. Нет DB/HTTP/store/Unity вызовов.
if(!OperatingSystem.IsMacOS()&&!OperatingSystem.IsLinux()){Console.Error.WriteLine("UNIX_REQUIRED");return 1;}
return Verify.Run(args);

[SupportedOSPlatform("macos")]
[SupportedOSPlatform("linux")]
static class Verify
{
    const string Purpose="devgame-s3-qa-v1";
    const string NativeSummarySha="11c467dcf999f730debd2fa89dff7c2099b1fdb868a759ede9e0b143fbb93723";
    static readonly Dictionary<string,int> Checks=new();
    static readonly Dictionary<string,string> Inputs=new();
    static readonly List<object> Observations=new();
    static readonly List<object> Differences=new();
    static readonly Dictionary<string,int> MismatchCounts=new();
    static object? ItemContext;
    static readonly List<object> Gaps=new()
    {
        new { id="XP_EXACT_NATIVE",reason="PG general_xp/skills сохранены как typed observations; native level проверяет только production GeneralLevel, не exact XP." },
        new { id="BODY_BEFORE",reason="Typed before не предоставлен. Body IDs наблюдены после маршрута; unchanged original body для0/1/2 и остальных не утверждается." },
        new { id="GLOBAL_WORLD_UIDS",reason="Union ограничен четырьмя captured characters, всеми typed storage и live auction trees. Остальные46characters/corpses не захвачены." },
        new { id="HISTORY_REPLAY_LEDGER",reason="Полный history/replay ledger и его rehash не захвачены; native replay assertions не превращаются в exact PG receipt proof." },
        new { id="ORIGIN_NATIVE",reason="Native owner inventory DTO не проецирует Origin. PG origin наблюдается, но exact native Origin comparison отсутствует." },
        new { id="WATER_CHARGE_SECONDS",reason="Native charge для Water=WaterMl по production projection; stored ChargeSeconds у Water отдельно не проецируется. WaterMl/charge alias проверяются точно." },
        new { id="TERMINAL_AUCTION_NATIVE_DTO",reason="Issued lot отсутствует в final native lots projection. Terminal PG state связывается listing/settlement operation IDs и native assertions, без утверждения exact receipt history." }
    };
    static string Text(JToken? value,string key)=>(string?)value?[key]??"";
    static void Need([DoesNotReturnIf(false)] bool ok,string code){if(!ok)throw new Failure(code);Checks[code]=Checks.GetValueOrDefault(code)+1;}
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static string FileHash(string path)=>Hash(File.ReadAllBytes(path));
    static Guid Id(JToken? token){var s=(string?)token;Need(s!=null&&Guid.TryParseExact(s,"D",out var value)&&value.ToString("D")==s,"CANONICAL_GUID");return Guid.Parse(s!);}
    static long Integer(JToken? token){Need(token?.Type==JTokenType.Integer,"EXACT_INTEGER_TYPE");return (long)token!;}
    static float Single(JToken? token){Need(token?.Type is JTokenType.Integer or JTokenType.Float,"EXACT_SINGLE_TYPE");float n=token!.Value<float>();Need(float.IsFinite(n),"FINITE_SINGLE");return n;}
    static void SameSingle(JToken? left,JToken? right,string code)
    {
        float pg=Single(left),native=Single(right);
        if(BitConverter.SingleToInt32Bits(pg)==BitConverter.SingleToInt32Bits(native))Need(true,code);
        else {MismatchCounts[code]=MismatchCounts.GetValueOrDefault(code)+1;Differences.Add(new{code,context=ItemContext,pg,native,
            pg_single_bits=BitConverter.SingleToInt32Bits(pg),native_single_bits=BitConverter.SingleToInt32Bits(native)});}
    }
    static T Named<T>(JToken? token) where T:struct,Enum
    {string name=(string?)token??"";Need(token?.Type==JTokenType.String&&Enum.TryParse<T>(name,false,out var _) ,"PRODUCTION_ENUM_NAME");var value=Enum.Parse<T>(name);Need(Enum.IsDefined(value)&&value.ToString()==name,"PRODUCTION_ENUM_DEFINED");return value;}
    static T Number<T>(JToken? token) where T:struct,Enum
    {var value=(T)Enum.ToObject(typeof(T),checked((int)Integer(token)));Need(Enum.IsDefined(value),"PRODUCTION_ENUM_DEFINED");return value;}
    static void PrivateDirectory(string path,bool create=false)
    {
        if(create)Directory.CreateDirectory(path,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
        Need(Directory.Exists(path),"PRIVATE_DIRECTORY_EXISTS");
        for(var d=new DirectoryInfo(path);d!=null;d=d.Parent)Need(d.LinkTarget==null,"NO_DIRECTORY_SYMLINK");
        Need(File.GetUnixFileMode(path)==(UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute),"PRIVATE_DIRECTORY_MODE");
    }
    static JObject Read(string path,bool isPrivate=true)
    {
        var info=new FileInfo(path);Need(info.Exists&&info.LinkTarget==null&&info.Length is >0 and <=16777216,"INPUT_FILE_BOUND");
        if(isPrivate)Need(File.GetUnixFileMode(path)==(UnixFileMode.UserRead|UnixFileMode.UserWrite),"PRIVATE_INPUT_MODE");
        byte[] bytes=File.ReadAllBytes(path);Inputs[Path.GetFullPath(path)]=Hash(bytes);
        using var reader=new JsonTextReader(new StringReader(System.Text.Encoding.UTF8.GetString(bytes))){DateParseHandling=DateParseHandling.None};
        return JObject.Load(reader,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
    }
    static void Write(string path,object value)
    {
        using var file=new FileStream(path,new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,Share=FileShare.None,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite});
        using var writer=new StreamWriter(file);writer.Write(JsonConvert.SerializeObject(value,Formatting.Indented));writer.WriteLine();writer.Flush();file.Flush(true);
    }
    static Guid Operation(JObject native,int ordinal,string label)
    {
        var found=((JArray)native["operations"]!).OfType<JObject>().Where(r=>(int?)r["ordinal"]==ordinal&&Text(r,"label")==label).ToArray();
        Need(found.Length==1&&Text(found[0],"status")=="response_received","NATIVE_OPERATION_BINDING");return Id(found[0]["operation"]);
    }
    static JArray Rows(JToken parent,string key){Need(parent[key] is JArray,"ARRAY_SCHEMA");return (JArray)parent[key]!;}
    static T Model<T>(Dictionary<string,JObject> documents,string name) where T:class
    {var model=documents[name]["typed_state"]!.ToObject<T>();Need(model!=null,"PRODUCTION_MODEL_DESERIALIZED");return model!;}
    static void NativeAssert(JObject native,string name,int minimum=1)=>Need((int?)native["checks"]?[name]>=minimum,"NATIVE_ASSERT_"+name);

    public static int Run(string[] args)
    {
        string? output=null;string? failure=null;
        try
        {
            if(args.SequenceEqual(new[]{"--help"})){Console.WriteLine("Offline exact ECON verifier: --capture DIR --native DIR --out NEW_PRIVATE_DIR");return 0;}
            string Arg(string name){int i=Array.IndexOf(args,name);if(i<0||i+1>=args.Length)throw new Failure("ARGUMENTS");return Path.GetFullPath(args[i+1]);}
            Need(args.Length==6,"ARGUMENTS");string capture=Arg("--capture"),nativeRoot=Arg("--native");output=Arg("--out");
            PrivateDirectory(capture);PrivateDirectory(nativeRoot);Need(!Directory.Exists(output)&&!File.Exists(output),"OUTPUT_CREATE_NEW");PrivateDirectory(output,true);
            var captured=Read(Path.Combine(capture,"summary.json"));var native=Read(Path.Combine(nativeRoot,"summary.json"));
            Need(FileHash(Path.Combine(nativeRoot,"summary.json"))==NativeSummarySha&&Text(captured,"source_native_summary_sha256")==NativeSummarySha,"NATIVE_SUMMARY_SHA");
            Need((bool?)captured["readonly_startup_for_all_connections"]==true&&(bool?)captured["gameplay_writes"]==false&&(bool?)captured["reset_seed"]==false,"CAPTURE_READONLY_DECLARATION");
            string fixture=Path.Combine(AppContext.BaseDirectory,"ScenarioFixture.dll");
            Need(FileHash(fixture)==Text(captured,"fixture_binary_sha256"),"CAPTURE_DECODER_BINARY_SHA");
            Need(Text(native,"purpose")==Purpose&&Text(native,"profile")=="s3.0.0-dev"&&(int?)native["protocol"]==204
                &&native["failure"]!.Type==JTokenType.Null&&(bool?)native["supported_prefix_complete"]==true
                &&Rows(native,"cleanup_errors").Count==0&&(bool?)native["source_snapshot_unchanged"]==true,"NATIVE_ROUTE_COMPLETED");
            var actorSummaries=Rows(native,"actors").OfType<JObject>().ToArray();Need(actorSummaries.Length==4&&actorSummaries.All(a=>(bool?)a["leases_cleaned"]==true),"FOUR_NATIVE_LEASES_CLEANED");
            Guid world=Id(native["server_id"]);Need(world!=Guid.Empty&&world.ToString("D")!="75e6925e-44e7-4786-9a25-6cb21ff6f904","OWN_WORLD");
            string run=Text(native,"run_id");Need(Guid.TryParseExact(run,"N",out var runId)&&runId!=Guid.Empty&&runId.ToString("N")==run,"OWN_RUN");
            var expectedFiles=Enumerable.Range(0,4).SelectMany(i=>new[]{"actor-"+i+".json","native-final-"+i+".json"}).Append("world.json").ToHashSet();
            Need(captured["files"] is JObject hashes&&hashes.Properties().Select(p=>p.Name).ToHashSet().SetEquals(expectedFiles),"CAPTURE_FILE_SET");
            foreach(var name in expectedFiles)Need(FileHash(Path.Combine(capture,name))==Text(captured["files"],name),"CAPTURE_INPUT_SHA");
            var actors=new Guid[4];var publicIds=new string[4];var pg=new JObject[4];var responses=new JObject[4];var allUids=new HashSet<Guid>();var ownerUidCounts=new Dictionary<string,int>();int itemCount=0;
            for(int ordinal=0;ordinal<4;ordinal++)
            {
                var envelope=Read(Path.Combine(capture,$"actor-{ordinal}.json"));var result=(JObject)envelope["result"]!;pg[ordinal]=(JObject)result["snapshot"]!;
                Need(Text(envelope,"purpose")==Purpose&&Text(envelope,"action")=="inspect"&&Text(envelope,"run_id")==run&&Id(envelope["server_id"])==world
                    &&(bool?)result["readonly_inspection"]==true&&(bool?)result["foreign_namespace_character_missing"]==true,"PG_ACTOR_ENVELOPE");
                actors[ordinal]=Id(result["account_id"]);Need(actors[ordinal]!=Guid.Empty&&Id(pg[ordinal]["character_id"])==actors[ordinal],"PG_ROW_ACCOUNT_OWNERSHIP");
                var packet=Read(Path.Combine(capture,$"native-final-{ordinal}.json"));responses[ordinal]=(JObject)packet["response"]!;
                Need(Text(packet,"purpose")==Purpose&&Text(packet,"run_id")==run&&Id(packet["server_id"])==world&&(int?)packet["protocol"]==204
                    &&Text(packet,"status")=="response_received"&&(bool?)packet["complete"]==true&&(bool?)packet["ready"]==true&&Text(packet,"failure")==""
                    &&Id(responses[ordinal]["server"])==world&&Text(responses[ordinal],"error")=="","NATIVE_FINAL_PACKET_BINDING");
                var finalOps=Rows(native,"operations").OfType<JObject>().Where(r=>(int?)r["ordinal"]==ordinal&&Text(r,"label").StartsWith("final-readback-view-",StringComparison.Ordinal)).ToArray();
                Need(finalOps.Length==1&&Text(finalOps[0],"status")=="response_received"&&Id(finalOps[0]["operation"])==Id(responses[ordinal]["operation"]),"FINAL_ACTUAL_OWNER_OPERATION");
                publicIds[ordinal]=Text(pg[ordinal],"public_id");Need(publicIds[ordinal].Length>0&&publicIds[ordinal]==Text(packet,"owner_public_id")&&publicIds[ordinal]==Text(responses[ordinal]["self"],"publicId"),"EXACT_PUBLIC_ID");
                Need(Integer(pg[ordinal]["money"])==Integer(responses[ordinal]["self"]?["money"]),"EXACT_MONEY");
                int xp=checked((int)Integer(pg[ordinal]["general_xp"]));Need(xp>=0&&xp<=ExpeditionState.MaximumGeneralExperience,"PG_TYPED_GENERAL_XP");
                Need(S3ProgressRules.GeneralLevel(xp)==Integer(responses[ordinal]["self"]?["level"]),"PRODUCTION_GENERAL_LEVEL");
                var skills=(JObject)pg[ordinal]["skills"]!;var skillNames=Enum.GetValues<S3Skill>().Where(s=>s!=S3Skill.None).ToArray();
                Need(skills.Properties().Select(p=>p.Name).ToHashSet().SetEquals(skillNames.Select(s=>s.ToString())),"PG_TYPED_SKILL_SET");
                var typedSkills=skillNames.ToDictionary(s=>s,s=>checked((int)Integer(skills[s.ToString()])));
                Need(typedSkills.Values.All(v=>v>=0&&v<=ExpeditionState.MaximumSkillExperience),"PG_TYPED_SKILL_RANGE");
                var items=Rows(pg[ordinal],"items");var nativeItems=Rows(responses[ordinal]["inventory"]!,"items");Need(items.Count==nativeItems.Count&&items.Count<=64,"EXACT_INVENTORY_COUNT");
                var byId=nativeItems.OfType<JObject>().ToDictionary(i=>Id(i["id"]));Need(byId.Count==items.Count,"NATIVE_UNIQUE_UIDS");
                foreach(JObject item in items)
                {
                    Guid uid=Id(item["uid"]);Need(uid!=Guid.Empty&&allUids.Add(uid)&&byId.TryGetValue(uid,out _),"EXACT_UID_AND_CAPTURED_OWNERSHIP");var actual=byId[uid];
                    ItemContext=new{ordinal,uid,pg_account=actors[ordinal],native_public_id=publicIds[ordinal],native_operation=Id(responses[ordinal]["operation"])};
                    var template=Named<S1ItemTemplate>(item["template"]);Need(Convert.ToInt32(template)==Integer(actual["template"]),"EXACT_TEMPLATE");
                    Need(Convert.ToInt32(Named<S1ItemSlot>(item["slot"]))==Integer(actual["slot"]),"EXACT_SLOT");
                    Need(Id(item["parent_uid"])==Id(actual["parent"]),"EXACT_PARENT");Need(Integer(item["quantity"])==Integer(actual["quantity"]),"EXACT_QUANTITY");
                    SameSingle(item["h"],actual["condition"],"EXACT_H");SameSingle(item["m"],actual["maximum"],"EXACT_M");
                    Need(Integer(item["water_ml"])==Integer(actual["waterMl"]),"EXACT_WATER_ML");
                    SameSingle(template==S1ItemTemplate.Water?item["water_ml"]:item["charge_seconds"],actual["charge"],template==S1ItemTemplate.Water?"EXACT_WATER_CHARGE_ALIAS":"EXACT_CHARGE_SECONDS");
                    Need(Number<S3BoltState>(item["bolt"])==Number<S3BoltState>(actual["boltState"]),"EXACT_BOLT_STATE");
                    Need(Number<S3ChamberState>(item["chamber"])==Number<S3ChamberState>(actual["chamberState"]),"EXACT_CHAMBER_STATE");
                    Need(item["contaminated"]?.Type==JTokenType.Boolean&&actual["contaminated"]?.Type==JTokenType.Boolean&&(bool)item["contaminated"]! == (bool)actual["contaminated"]!,"EXACT_CONTAMINATED");itemCount++;
                }
                ownerUidCounts["actor"+ordinal]=items.Count;
                Observations.Add(new { ordinal, body_sha256=Hash(System.Text.Encoding.UTF8.GetBytes(Id(pg[ordinal]["body_id"]).ToString("D"))), pg_general_xp=xp,
                    pg_skills=typedSkills, native_level=Integer(responses[ordinal]["self"]?["level"]), exact_xp_proof=false,
                    persisted_version=Integer(result["version"]),native_inventory_version=Integer(responses[ordinal]["inventory"]?["version"]),items=items.Count });
            }
            Need(actors.Distinct().Count()==4&&publicIds.Distinct().Count()==4,"FOUR_DISTINCT_ACTORS");
            var we=Read(Path.Combine(capture,"world.json"));Need(Text(we,"purpose")==Purpose&&Text(we,"action")=="inspect-world"&&Text(we,"run_id")==run&&Id(we["server_id"])==world&&(bool?)we["result"]?["readonly_inspection"]==true,"WORLD_ENVELOPE");
            var documents=Rows(we["result"]!,"documents").OfType<JObject>().ToDictionary(d=>Text(d,"name"));
            var names=new[]{"economy","auction","society","storage","progress","administration","spawn"};Need(documents.Count==7&&names.All(documents.ContainsKey),"SEVEN_TYPED_DOCUMENTS");
            foreach(var name in names){var d=documents[name];Need((bool?)d["persisted"]==true&&(bool?)d["foreign_namespace_document_missing"]==true&&Text(d,"Kind")=="s3-"+name&&Integer(d["FormatVersion"])==1
                &&Id(d["EntityId"])==S1InventoryCatalog.DeterministicId(world,"s3-"+name),"WORLD_DOCUMENT_NAMESPACE");}
            var economy=Model<S3EconomyState>(documents,"economy");Need(economy.ServerId==world.ToString("D"),"ECONOMY_WORLD");economy.Validate();Need(true,"PRODUCTION_ECONOMY_VALIDATE");
            var auction=Model<S3AuctionState>(documents,"auction");Need(auction.ServerId==world.ToString("D"),"AUCTION_WORLD");auction.Validate();Need(true,"PRODUCTION_AUCTION_VALIDATE");
            var society=Model<S3SocietyState>(documents,"society");Need(society.ServerId==world,"SOCIETY_WORLD");S3SocietyRules.Validate(society);Need(true,"PRODUCTION_SOCIETY_VALIDATE");
            var storage=Model<S3StorageState>(documents,"storage");Need(storage.ServerId==world,"STORAGE_WORLD");S3StorageRules.Validate(storage);Need(true,"PRODUCTION_STORAGE_VALIDATE");
            var progress=Model<S3ProgressState>(documents,"progress");Need(progress.ServerId==world,"PROGRESS_WORLD");S3ProgressRules.ValidateForPersistence(progress);Need(true,"PRODUCTION_PROGRESS_VALIDATE");
            var admin=Model<S3AdministrationState>(documents,"administration");Need(admin.ServerId==world&&admin.Owner==actors[0]&&admin.Values!=null&&admin.Roles!=null&&admin.RecentAudit!=null,"ADMINISTRATION_OWNER_WORLD");
            var spawn=Model<S3SpawnState>(documents,"spawn");Need(spawn.ServerId==world,"SPAWN_WORLD");S3SpawnRules.Validate(spawn,S3SpawnRules.CreateDefaultSettings(world));Need(true,"PRODUCTION_SPAWN_VALIDATE");
            var g1=(JObject)responses[1]["group"]!;var group=society.Groups.Single(g=>g.Id==Id(g1["id"]));
            Need(!group.Dissolved&&group.Kind==S3SocietyKind.Squad&&group.LeaderId==actors[1]&&group.Members.Select(m=>m.CharacterId).ToHashSet().SetEquals(new[]{actors[1],actors[2]}),"GROUP_ONE_TWO_EXACT_MEMBERS_LEADER");
            foreach(int ordinal in new[]{1,2})
            {
                var ng=(JObject)responses[ordinal]["group"]!;Need(Id(ng["id"])==group.Id&&Integer(ng["treasury"])==group.TreasuryBalance,"GROUP_EXACT_NATIVE_TREASURY");
                Need((bool?)ng["membersHasMore"]==false&&Rows(ng,"members").Select(m=>Text(m,"publicId")).ToHashSet().SetEquals(new[]{publicIds[1],publicIds[2]}),"GROUP_EXACT_NATIVE_MEMBER_PUBLIC_IDS");
            }
            Need(responses[0]["group"]!.Type==JTokenType.Null&&responses[3]["group"]!.Type==JTokenType.Null,"NONMEMBER_FINAL_GROUP_NULL");
            foreach(var container in storage.Containers)
            {
                if(container.Kind==S3StorageContainerKind.Warehouse)Need(society.Groups.Any(g=>g.Id==container.OwnerId),"STORAGE_GROUP_OWNER");
                else Need(actors.Contains(container.OwnerId),"STORAGE_CAPTURED_PERSONAL_OWNER");
                foreach(var item in container.Items)Need(item.Id!=Guid.Empty&&allUids.Add(item.Id),"STORAGE_UNION_UID_UNIQUE");
            }
            int stored=storage.Containers.Sum(c=>c.Items.Count),auctionOwned=0;
            foreach(var lot in auction.Lots.Where(l=>l.Status is S3AuctionStatus.Active or S3AuctionStatus.Pending))
            {Need(actors.Contains(lot.Status==S3AuctionStatus.Active?lot.SellerId:lot.RecipientId)&&lot.Item!=null,"LIVE_AUCTION_CAPTURED_OWNER");foreach(var item in lot.Item!.Items){Need(allUids.Add(item.Id),"AUCTION_UNION_UID_UNIQUE");auctionOwned++;}}
            for(int ordinal=0;ordinal<4;ordinal++)
            {
                long held=auction.Lots.Where(l=>l.Status==S3AuctionStatus.Active&&!l.EscrowsReleased).Sum(l=>(long)l.Escrows.GetValueOrDefault(actors[ordinal]));
                Need(held==Integer(responses[ordinal]["self"]?["reserved"]),"EXACT_CURRENT_ESCROW_RESERVED");
                Need(auction.PendingCredits.GetValueOrDefault(actors[ordinal])==Integer(responses[ordinal]["self"]?["pendingAuctionCredit"]),"EXACT_PENDING_AUCTION_CREDIT");
                var pending=progress.RewardRights.Where(r=>r.CharacterId==actors[ordinal]&&r.ItemsPending).Select(r=>r.Id).ToHashSet();
                Need(pending.SetEquals(Rows(responses[ordinal],"rewards").Select(r=>Id(r["id"]))),"EXACT_PENDING_REWARD_RIGHT_IDS");
            }
            NativeAssert(native,"R2_ALL_BID_ESCROWS_REFUNDED",2);NativeAssert(native,"R2_SAME_FULL_UID_TREE_ISSUED_ONCE");NativeAssert(native,"R2_COLLECT_REPLAY_NO_DUPLICATION_OR_PAYMENT");
            Guid list=Operation(native,1,"auction-list"),settle=Operation(native,0,"auction-technical-cancel");_ = Operation(native,1,"auction-return-collect");
            var returned=auction.Lots.Single(l=>l.ListingOperationId==list);
            Need(returned.SellerId==actors[1]&&returned.RecipientId==actors[1]&&returned.TechnicalAdministratorId==actors[0]
                &&returned.SettlementOperationId==settle&&returned.Status==S3AuctionStatus.Issued&&returned.Outcome==S3AuctionOutcome.TechnicalCancellation
                &&returned.EscrowsReleased&&returned.Item==null&&returned.Escrows.Keys.ToHashSet().SetEquals(new[]{actors[2],actors[3]}),"R2_DURABLE_TERMINAL_REFUND_COLLECTION_STATE");
            Need(auction.PendingCredits.Count==0,"R2_NO_PENDING_CREDITS");
            foreach(var pair in Inputs)Need(FileHash(pair.Key)==pair.Value,"INPUT_UNCHANGED_AFTER_VERIFY");
            Write(Path.Combine(output,"observations.json"),new { actors=Observations, document_versions=documents.ToDictionary(k=>k.Key,v=>Integer(v.Value["Version"])),
                uid_scope_counts=new { characters=itemCount,storage=stored,auction_owned=auctionOwned,total=allUids.Count },
                group_treasury=group.TreasuryBalance,nonpending_reward_rights=progress.RewardRights.Count(r=>!r.ItemsPending),private_only=true });
            string status=Differences.Count==0?"OFFLINE_DURABLE_MATCH":"OFFLINE_MISMATCH";
            Write(Path.Combine(output,"differences.json"),Differences);
            Write(Path.Combine(output,"summary.json"),new { purpose=Purpose,status,checks=Checks,total_assertions=Checks.Values.Sum(),mismatches=MismatchCounts,total_mismatches=Differences.Count,actors=4,
                character_items=itemCount,stored_items=stored,auction_owned_items=auctionOwned,captured_uid_union=allUids.Count,typed_documents=7,
                native_summary_sha256=NativeSummarySha,capture_summary_sha256=FileHash(Path.Combine(capture,"summary.json")),
                fixture_binary_sha256=FileHash(fixture),gaps=Gaps,exact_native_xp_verified=false,original_body_unchanged_verified=false,
                all_compared_fields_exact=Differences.Count==0,complete_world_uid_history_verified=false,replay_ledger_exact_verified=false,db_connections=0,inputs_unchanged=true,full_t3_verified=false });
            Write(Path.Combine(output,"input-sha256.json"),Inputs);
            Console.WriteLine($"{status} actors=4 items={itemCount} docs=7 assertions={Checks.Values.Sum()} mismatches={Differences.Count}; {Path.Combine(output,"summary.json")}");return Differences.Count==0?0:1;
        }
        catch(Exception e)
        {
            failure=e is Failure f?f.Code:"OFFLINE_VERIFIER_FAILED";
            if(output!=null&&Directory.Exists(output))try{Write(Path.Combine(output,"failed-summary.json"),new{status="NOT_VERIFIED",failure,checks=Checks,db_connections=0,full_t3_verified=false});}catch{}
            Console.Error.WriteLine(failure);return 1;
        }
    }
    sealed class Failure(string code):Exception {public string Code{get;}=code;}
}
