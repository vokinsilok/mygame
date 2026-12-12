#if DEVGAME_S3_CORPSE_TWO_MISS_TYPED_V1
using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DevGame.S1;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Npgsql;

static class ReaderTwoMiss
{
    static int checks;
    static void Need(bool ok,string code){if(!ok)throw new InvalidOperationException(code);checks++;}
    static string Hash(byte[] b)=>Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
    static Guid Id(JToken? t){string s=(string?)t??"";
        Need(Guid.TryParseExact(s,"D",out var g)&&g!=Guid.Empty&&g.ToString("D")==s,"CANONICAL_UUID");
        return g;}
    static byte[] Hex(JToken? t,int max){byte[] b=Convert.FromHexString((string?)t??"");
        Need(b.Length>0&&b.Length<=max,"BOUNDED_PERSISTED_BYTES");
        return b;}
    static JObject Json(object x)=>JObject.Parse(JsonConvert.SerializeObject(x));
    static string Bits(float f){Need(float.IsFinite(f),"FINITE_SINGLE");
        return BitConverter.SingleToInt32Bits(f).ToString("x8");}
    static JArray Items(IEnumerable<S1InventoryItem> rows)=>new(rows.OrderBy(x=>x.Id).Select(i=>new JObject{
        ["id"]=i.Id.ToString("D"),["template"]=(int)i.Template,["slot"]=(int)i.Slot,["parent"]=i.ParentId.ToString("D"),["qty"]=i.Quantity,
        ["H"]=Bits(i.H),["M"]=Bits(i.M),["water"]=i.WaterMl,["charge"]=Bits(i.ChargeSeconds),["bolt"]=(int)i.BoltState,["chamber"]=(int)i.ChamberState,["contaminated"]=i.Contaminated,["origin"]=i.Origin}));
    static void EqualItems(IEnumerable<S1InventoryItem> a,IEnumerable<S1InventoryItem> b,string code)=>Need(JToken.DeepEquals(Items(a),Items(b)),code);
    static ExpeditionState Decode(JToken row,Guid owner){Need((int)row["format"]! ==6,"CHARACTER_FORMAT6");
        var s=ExpeditionState.Decode(Hex(row["state_hex"],16384));s.Validate();
        Need(s.SourceFormat==6&&s.CharacterId==owner&&Id(row["id"])==owner,"ROW_CHARACTER_OWNER");
        return s;}
    static JArray InspectItems(JToken rows)=>new(rows.OrderBy(r=>(string?)r["uid"]).Select(r=>new JObject{
        ["id"]=(string?)r["uid"],["template"]=(int)Enum.Parse<S1ItemTemplate>((string)r["template"]!),["slot"]=(int)Enum.Parse<S1ItemSlot>((string)r["slot"]!),["parent"]=(string?)r["parent_uid"],["qty"]=(int)r["quantity"]!,
        ["H"]=Bits((float)r["h"]!),["M"]=Bits((float)r["m"]!),["water"]=(int)r["water_ml"]!,["charge"]=Bits((float)r["charge_seconds"]!),["bolt"]=(int)r["bolt"]!,["chamber"]=(int)r["chamber"]!,["contaminated"]=(bool)r["contaminated"]!,["origin"]=(string?)r["origin"]}));
    static Dictionary<Guid,long> Versions(IEnumerable<CommittedWorldVersion> rows){var d=new Dictionary<Guid,long>();
        foreach(var r in rows)Need(r.Id!=Guid.Empty&&r.Version>0&&d.TryAdd(r.Id,r.Version),"UNIQUE_POSITIVE_COMMITTED_VERSIONS");
        return d;}
    static async Task<int> Main()
    {
        try{await Execute();
        return 0;}catch(Exception e){string code=e is InvalidOperationException&&Regex.IsMatch(e.Message,"\\A[A-Z0-9_]{1,96}\\z")?e.Message:e is PostgresException p?"PG_"+p.SqlState:e.GetType().Name;Console.WriteLine(JsonConvert.SerializeObject(new{status="REJECTED",code,checks}));
        return 2;}
    }
    static async Task Execute()
    {
        Need(Environment.GetEnvironmentVariable("CORPSE_TWO_MISS_READ_ONLY")=="1","EXPLICIT_READ_ONLY_ENV");
        string raw=Console.In.ReadToEnd();
        Need(Encoding.UTF8.GetByteCount(raw)<=262144,"INPUT256K");
        var b=JObject.Parse(raw);
        foreach(var assembly in new[]{typeof(ReaderTwoMiss).Assembly,typeof(ExpeditionState).Assembly,typeof(NpgsqlConnection).Assembly,typeof(JsonConvert).Assembly})Need(Hash(File.ReadAllBytes(assembly.Location))==(string?)b["binary_sha256"]![Path.GetFileName(assembly.Location)],"ACTUAL_LOADED_PRODUCTION_BINARY_SHA");
        string mode=(string)b["mode"]!,run=(string)b["run_id"]!;
        Guid world=Id(b["server_id"]),foreign=Id(b["foreign_server_id"]);
        Need((string?)b["run"]=="t3-visual-corpse-s3b-r1"&&(string?)b["profile"]=="s3.0.0-dev"&&(int?)b["protocol"]==204&&(mode is "before" or "after")&&Regex.IsMatch(run,"\\A[0-9a-f]{32}\\z")&&Guid.ParseExact(run,"N")!=Guid.Empty&&foreign!=world&&world.ToString("D")!="75e6925e-44e7-4786-9a25-6cb21ff6f904"&&foreign.ToString("D")!="75e6925e-44e7-4786-9a25-6cb21ff6f904","FIXED_FRESH_NAMESPACE");
        var actors=((JArray)b["accounts"]!).Select(Id).ToArray();
        Need(actors.Length==2&&actors.Distinct().Count()==2,"ONLY_TWO_ORDINARY_ACCOUNTS");
        Need(run=="4ecfdf74f82b4ea8aef81413cc001ef4"&&world==Guid.Parse("627b1fae-7420-4177-9128-3ad5e7bab657")&&actors.SequenceEqual(new[]{Guid.Parse("949dd73b-82e1-4536-8f5b-67bdc719d6fd"),Guid.Parse("7665a210-3c36-4140-ad6e-be016e198541")}),"FIXED_EXISTING_TWO_MISS_NAMESPACE_ACCOUNTS");
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token=limit.Token;
        string Connect(string kind){var c=new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("CORPSE_"+kind.ToUpperInvariant()+"_DATABASE"));
        string expected="s3qa_"+run+"_"+kind;
        Need(c.Host=="127.0.0.1"&&c.Port==55432&&c.Database==expected&&c.Username==expected&&!string.IsNullOrEmpty(c.Password),"OWN_LOOPBACK_ROLE_DATABASE");c.Options="-c default_transaction_read_only=on -c statement_timeout=5000";c.CommandTimeout=5;c.Timeout=5;c.Pooling=false;
        return c.ConnectionString;}
        string wc=Connect("world"),cc=Connect("common");
        async Task<(NpgsqlConnection,NpgsqlTransaction)> Open(string cs,string kind){var c=new NpgsqlConnection(cs);
        await c.OpenAsync(token);
        var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,token);
            await using var cmd=new NpgsqlCommand("SELECT current_setting('default_transaction_read_only'),current_setting('transaction_read_only'),current_setting('transaction_isolation'),current_database(),current_user,purpose,run_id,server_id,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true LIMIT 2",c,tx){CommandTimeout=5};
        await using var r=await cmd.ExecuteReaderAsync(token);
            Need(await r.ReadAsync(token)&&r.GetString(0)=="on"&&r.GetString(1)=="on"&&r.GetString(2)=="repeatable read"&&r.GetString(3)=="s3qa_"+run+"_"+kind&&r.GetString(4)==r.GetString(3)&&r.GetString(5)=="devgame-s3-qa-v1"&&r.GetGuid(6)==Guid.ParseExact(run,"N")&&r.GetGuid(7)==world&&r.GetString(8)==kind&&!await r.ReadAsync(token),"ACTUAL_BOTH_READONLY_FLAGS_ROLE_MARKER");return(c,tx);}
        var (common,ct)=await Open(cc,"common");
        await using(common){await using(ct){await using var cmd=new NpgsqlCommand("SELECT id FROM platform_accounts WHERE id=ANY(@ids) ORDER BY id LIMIT 3",common,ct){CommandTimeout=5};cmd.Parameters.AddWithValue("ids",actors);
        var found=new HashSet<Guid>();
        await using(var r=await cmd.ExecuteReaderAsync(token)){while(await r.ReadAsync(token))found.Add(r.GetGuid(0));}Need(found.SetEquals(actors),"COMMON_ACCOUNT_OWNERSHIP");
        await ct.RollbackAsync(token);}}
        var (connection,transaction)=await Open(wc,"world");
        await using var c=connection;
        await using var tx=transaction;
        Guid progressId=S1InventoryCatalog.DeterministicId(world,"s3-progress");var eventReceipts=Array.Empty<Guid>();
        Guid[] misses={Guid.Parse("4fbf5271-2c8b-5d30-a2cd-c8373c7fb321"),Guid.Parse("4d19bd7c-42a6-4d12-a769-80fb73709a84")};var opening=(JObject)b["opening"]!;
        Need((string?)opening["status"]=="SCOPED_CORPSE_BEFORE_TYPED_PASS"&&(string?)opening["run_id"]==run&&Id(opening["server_id"])==world&&(int?)opening["corpse_entities_count"]==0,"ORIGINAL_OPENING71A_LINK");
        var seed=actors.Select(id=>Decode(((JArray)opening["capture"]!["characters"]!).Single(r=>Id(r["id"])==id),id)).ToArray();
        var missDamages=misses.Select(op=>S1InventoryCatalog.DeterministicId(op,"damage:"+seed[1].BodyId.ToString("D"))).ToArray();var missEventsIds=misses.Select(op=>S1InventoryCatalog.DeterministicId(op,"s3-result")).ToArray();var missEventReceipts=missEventsIds.Select(op=>S1InventoryCatalog.DeterministicId(op,"s3-event-receipt")).ToArray();
        var ops=new List<Guid>();
        Guid fire=Guid.Empty,damage=Guid.Empty,stow=Guid.Empty;JObject? native=null;
        if(mode=="after"){native=(JObject)b["native"]!;fire=Id(native["fire_operation"]);
        Guid body=Id(b["bodies"]![1]);damage=S1InventoryCatalog.DeterministicId(fire,"damage:"+body.ToString("D"));
        var ui=((JArray)native["proof"]!).Where(x=>(string?)x["UI_action"]=="StowHands").ToArray();
        Need(ui.Length==1&&((JArray)native["proof"]!).Count==1,"ONE_STOW_NO_EXTRA_ITEM_ACTIONS");stow=Id(ui[0]["actual_owner_ACK_operation"]);ops.AddRange(new[]{fire,damage,stow});eventReceipts=new[]{fire,damage}.Select(op=>S1InventoryCatalog.DeterministicId(S1InventoryCatalog.DeterministicId(op,"s3-result"),"s3-event-receipt")).ToArray();}
        async Task<JArray> Rows(string sql){await using var cmd=new NpgsqlCommand(sql,c,tx){CommandTimeout=5};cmd.Parameters.AddWithValue("world",world);cmd.Parameters.AddWithValue("ids",actors);cmd.Parameters.AddWithValue("ops",ops.ToArray());cmd.Parameters.AddWithValue("progress",progressId);cmd.Parameters.AddWithValue("events",eventReceipts);cmd.Parameters.AddWithValue("missops",misses.Concat(missDamages).ToArray());cmd.Parameters.AddWithValue("missevents",missEventReceipts);object? value=await cmd.ExecuteScalarAsync(token);
        return value is null or DBNull?new JArray():JArray.Parse((string)value);}
        var chars=await Rows("SELECT json_agg(q) FROM(SELECT character_id::text id,version,format_version format,encode(state,'hex') state_hex FROM devgame_world.characters WHERE server_id=@world AND character_id=ANY(@ids) ORDER BY character_id LIMIT 3)q");
        var corpses=await Rows("SELECT json_agg(q) FROM(SELECT entity_id::text id,kind,version,format_version format,encode(payload,'hex') payload_hex,tombstone,extract(epoch FROM expires_at)::bigint expiry FROM devgame_world.entities WHERE server_id=@world AND kind='corpse' ORDER BY entity_id LIMIT 4)q");
        var progress=await Rows("SELECT json_agg(q) FROM(SELECT entity_id::text id,kind,version,format_version format,encode(payload,'hex') payload_hex,tombstone FROM devgame_world.entities WHERE server_id=@world AND entity_id=@progress LIMIT 2)q");
        var eventRows=await Rows("SELECT json_agg(q) FROM(SELECT entity_id::text id,kind,version,format_version format,encode(payload,'hex') payload_hex,tombstone FROM devgame_world.entities WHERE server_id=@world AND entity_id=ANY(@events) ORDER BY entity_id LIMIT 3)q");
        var receipts=await Rows("SELECT json_agg(q) FROM(SELECT operation_id::text operation,character_id::text actor,version,encode(result,'hex') result_hex,encode(fingerprint,'hex') fingerprint_hex,encode(world_receipt,'hex') world_receipt_hex,extract(epoch FROM committed_at) committed_unix FROM devgame_world.operations WHERE server_id=@world AND operation_id=ANY(@ops) ORDER BY operation_id LIMIT 4)q");
        var missRows=await Rows("SELECT json_agg(q) FROM(SELECT operation_id::text operation,character_id::text actor,version,encode(result,'hex') result_hex,encode(fingerprint,'hex') fingerprint_hex,encode(world_receipt,'hex') world_receipt_hex,extract(epoch FROM committed_at) committed_unix FROM devgame_world.operations WHERE server_id=@world AND operation_id=ANY(@missops) ORDER BY operation_id LIMIT 5)q");
        var missEvents=await Rows("SELECT json_agg(q) FROM(SELECT entity_id::text id,kind,version,format_version format,encode(payload,'hex') payload_hex,tombstone FROM devgame_world.entities WHERE server_id=@world AND entity_id=ANY(@missevents) ORDER BY entity_id LIMIT 3)q");
        Need(chars.Count==2&&actors.All(id=>chars.Count(r=>Id(r["id"])==id)==1)&&progress.Count==1,"BOUNDED_TWO_CHARACTERS_ONE_PROGRESS");
        var p=(JObject)progress[0]!;
        Need(Id(p["id"])==progressId&&(string?)p["kind"]=="s3-progress"&&(int)p["format"]! ==1&&!(bool)p["tombstone"]!,"TYPED_PROGRESS_FORMAT_WORLD");
        S3ProgressState ReadProgress(JToken r){var s=JsonConvert.DeserializeObject<S3ProgressState>(Encoding.UTF8.GetString(Hex(r["payload_hex"],131072)))!;
        Need(s!=null&&s.ServerId==world,"PROGRESS_WORLD");S3ProgressRules.ValidateForPersistence(s);
        return s;}
        var pg=ReadProgress(p);
        var states=actors.Select(a=>Decode(chars.Single(r=>Id(r["id"])==a),a)).ToArray();
        var capture=new JObject{["characters"]=chars,["corpses"]=corpses,["progress"]=p,["receipts"]=receipts,["events"]=eventRows};
        Need(missRows.Count==2&&missEvents.Count==2,"TWO_OLD_ACCEPTED_FIRES_BOTH_DAMAGE_ABSENT");
        var storeMiss=new PostgreSqlCharacterStore(()=>new NpgsqlConnection(wc));
        for(int k=0;k<2;k++){
            Guid miss=misses[k],missDamage=missDamages[k],missEvent=missEventsIds[k],missEventReceipt=missEventReceipts[k];
            var mr=missRows.Single(row=>Id(row["operation"])==miss);Need(Id(mr["actor"])==actors[0],"MISS_FIRE_SAME_SHOOTER");byte[] missResult=Hex(mr["result_hex"],8192);
            var loadedMiss=await storeMiss.LoadWorldOperationAsync(world,miss,token);Need(loadedMiss!=null&&loadedMiss.ActorCharacterId==actors[0]&&loadedMiss.Result.SequenceEqual(missResult)&&await storeMiss.LoadWorldOperationAsync(world,missDamage,token)==null,"PRODUCTION_MISS_RECEIPT_AND_NO_OLD_DAMAGE");
            var mv=Versions(loadedMiss!.Characters);var me=Versions(loadedMiss.Entities);
            Need(mv.Keys.ToHashSet().SetEquals(new[]{actors[0]})&&mv[actors[0]]==(long)mr["version"]!&&mv[actors[0]]<=(long)chars.Single(x=>Id(x["id"])==actors[0])["version"]!&&me.Keys.ToHashSet().SetEquals(new[]{progressId,missEventReceipt})&&me[progressId]<=(long)p["version"]!&&me[missEventReceipt]==1&&Hex(mr["fingerprint_hex"],32).Length==32&&Hex(mr["world_receipt_hex"],8192).Length>0,"MISS_PERSISTED_ACTOR_ENTITY_VERSIONS_FINGERPRINT");
            var missNative=(JObject)b["miss_natives"]![k]!;var missAim=missNative["aim_proposal"]!["normalized_aim"]!;
            Need(Id(missNative["fire_operation"])==miss&&(bool?)missNative["shot_commit_observed"]==true&&(bool?)missNative["fire_outcome_uncertain"]==false&&(bool?)missNative["victim_dead_observed"]==false&&S3WeaponReceipt.Read(missResult,ExpeditionAction.Fire,(float)missAim["x"]!,(float)missAim["y"]!,(float)missAim["z"]!)=="Выстрел","MISS_ACTUAL_FIRE_PAYLOAD_NOT_HIT_ACK");
            var mer=missEvents.Single(row=>Id(row["id"])==missEventReceipt);Need((string?)mer["kind"]=="s3-event-receipt"&&(int?)mer["format"]==1&&(long?)mer["version"]==1&&!(bool)mer["tombstone"]!,"MISS_EVENT_IMMUTABLE_ENTITY");
            var mh=JObject.Parse(Encoding.UTF8.GetString(Hex(mer["payload_hex"],8192)));Need(mh.Properties().Select(x=>x.Name).ToHashSet().SetEquals(new[]{"ServerId","OperationId","EventId","ActorId","Unix","Event"})&&Id(mh["ServerId"])==world&&Id(mh["OperationId"])==miss&&Id(mh["EventId"])==missEvent&&Id(mh["ActorId"])==actors[0],"MISS_EVENT_HEADER_OWNER_WORLD");
            var evt=mh["Event"]!.ToObject<S3AuthoritativeEvent>()!;Need(evt.Id==missEvent&&evt.Actor==actors[0]&&evt.Unix==(long)mh["Unix"]!&&evt.Unix>0&&evt.Successful&&!evt.AwardSimpleActionXp&&evt.Kind==S3ProgressEventKind.WorldAction&&evt.Skill==S3Skill.None&&evt.Quantity==1&&evt.Action=="fire"&&evt.LocationId=="world"&&evt.ItemId==Guid.Empty&&evt.TargetCharacter==Guid.Empty&&!evt.Killed&&!evt.Hostile&&evt.DamageMilliHp==0&&evt.AttackPenalty==0&&evt.TradeTurnover==0&&evt.PresenceSeconds==0&&evt.DistanceMeters==0&&evt.ReputationGroupIds.Count==0,"MISS_WORLD_ACTION_NONE_NO_COMBAT_OR_XP_EVENT");
            Need(pg.ProcessedEvents.Contains(missEvent)&&pg.ProcessedOperations.Contains(S1InventoryCatalog.DeterministicId(miss,"event:"+missEvent)),"MISS_PROGRESS_PERSISTED_EVENT_OPERATION");
        }
        var oneBefore=(JObject)b["previous_one_miss_before"]!;Need((string?)oneBefore["status"]=="SCOPED_CORPSE_POSTMISS_BEFORE_TYPED_PASS"&&(string?)oneBefore["run_id"]==run&&Id(oneBefore["server_id"])==world&&(bool?)oneBefore["old_accepted_miss_preserved"]==true,"AUTHENTIC531_ONE_MISS_BEFORE_LINK");
        Need(JToken.DeepEquals(oneBefore["capture"]!["miss_receipts"],new JArray(missRows.Where(row=>Id(row["operation"])==misses[0])))&&JToken.DeepEquals(oneBefore["capture"]!["miss_events"],new JArray(missEvents.Where(row=>Id(row["id"])==missEventReceipts[0]))),"FIRST_MISS_ROWS_EXACT_SINCE531_CAPTURE");
        capture["miss_receipts"]=missRows;capture["miss_events"]=missEvents;
        if(mode=="before"){
            Need(corpses.Count==0&&receipts.Count==0,"POSTMISS_BEFORE_CORPSES_ZERO_NO_NEW_CASE_OPERATIONS");
            var oldProgress=ReadProgress(opening["capture"]!["progress"]!);
            for(int i=0;i<2;i++){var current=states[i];var original=seed[i];var cp=b["current_checkpoints"]![i]!["result"]!["snapshot"]!;
                var rawRow=chars.Single(row=>Id(row["id"])==current.CharacterId);var inspected=b["current_checkpoints"]![i]!["result"]!;
                Need((long)inspected["version"]! ==(long)rawRow["version"]!&&(string?)inspected["state_sha256"]==Hash(Hex(rawRow["state_hex"],16384)),"FRESH_STOPPED_CP_EXACT_VERSION_AND_RAW_STATE_NO_STALE_NUTRITION");
                Need(current.BodyId==original.BodyId&&current.PublicCharacterId==original.PublicCharacterId&&JToken.DeepEquals(Json(current.Identity),Json(original.Identity))&&current.Money==original.Money&&current.Money==100000,"POSTMISS_SAME_BODY_PUBLIC_ID_IDENTITY_WALLET");
                var expected=original;if(i==0)for(int shot=0;shot<2;shot++){Guid rifle=expected.HeldFirearmId;expected=S2Rules.ProposeWeaponWear(ExpeditionRules.Propose(expected,ExpeditionAction.Fire,out _),rifle);}
                EqualItems(expected.Items,current.Items,"TWO_MISS_ONLY_TWO_AMMO_PRODUCTION_FLOAT_BITS_WEAR_ALL36_UID_ORIGIN");
                Need(original.Ammunition==60&&current.Ammunition==(i==0?58:60)&&current.Items.Count==18&&current.HeldFirearm?.Template==S1ItemTemplate.Rifle&&current.Skills.GeneralXp==100000&&Enum.GetValues<S3Skill>().Where(x=>x!=S3Skill.None).All(x=>current.GetSkillXp(x)==80000),"POSTMISS_NO_XP_AWARD18_RIFLE_HANDS_AMMO58_60");
                Need(current.Death==null&&current.Health==100&&current.Vitals.Life==S2LifeState.Conscious&&current.Vitals.BloodMl==5000&&current.Vitals.Shock==0&&current.Vitals.Pain==0&&!current.Vitals.Sleeping&&current.Vitals.Fractures==0&&current.Vitals.StabilizedFractures==0&&current.Vitals.OpenWounds==0&&current.Vitals.Diseases==S2Disease.None&&current.Vitals.Bleeding.All(x=>x==0)&&current.Vitals.WoundExposureSeconds.All(x=>x==0)&&current.Vitals.WoundExposureCount.All(x=>x==0)&&Enum.GetValues<S2BodyPart>().All(x=>current.Vitals.Parts[(int)x]==S2Vitals.Maximum(x)),"POSTMISS_FULL_HEALTH_NO_WOUND_HEAL_OR_DISEASE");
                Need(Id(cp["character_id"])==current.CharacterId&&Id(cp["body_id"])==current.BodyId&&(string?)cp["public_id"]==current.PublicCharacterId&&(long?)cp["money"]==current.Money&&(int?)cp["ammunition"]==current.Ammunition&&JToken.DeepEquals(InspectItems(cp["items"]!),Items(current.Items)),"ROOT_FRESH_POST_GUI_CP_FULL_ITEMS_BODY_WALLET_AMMO");
                pg.Characters.TryGetValue(current.CharacterId,out var now);oldProgress.Characters.TryGetValue(current.CharacterId,out var was);Need(now!=null&&was!=null&&now.PlayedSeconds>=was.PlayedSeconds&&was.PlayedSeconds==86400,"POSTMISS_PLAYED_CURRENT_NOT_OPENING_EQUALITY");
                var n=Json(now!);var o=Json(was!);n.Remove("PlayedSeconds");o.Remove("PlayedSeconds");Need(JToken.DeepEquals(n,o),"POSTMISS_ACTOR_PROGRESS_ALL_EXCEPT_SOURCE_CLOCK_EXACT_OPENING");
            }
            Need(states.SelectMany(x=>x.Items).Select(x=>x.Id).Distinct().Count()==36,"POSTMISS_GLOBAL36_UIDS_ONCE");
        }else{
            var before=(JObject)b["before"]!;
        Need((string?)before["run_id"]==run&&Id(before["server_id"])==world&&(string?)before["status"]=="SCOPED_CORPSE_TWO_MISS_BEFORE_TYPED_PASS"&&(string?)before["baseline_kind"]=="society-ready-two-misses"&&(bool?)before["opening_profile_verified"]==true&&(int)before["corpse_entities_count"]! ==0,"AUTHENTIC_SAME_NAMESPACE_BEFORE");
            var old=((JArray)before["capture"]!["characters"]!).ToArray();
        var a=actors.Select(id=>Decode(old.Single(r=>Id(r["id"])==id),id)).ToArray();
        Need(a.Select((s,i)=>s.Money==100000&&s.Skills.GeneralXp==100000&&s.Ammunition==(i==0?58:60)&&s.Items.Count==18&&Enum.GetValues<S3Skill>().Where(x=>x!=S3Skill.None).All(x=>s.GetSkillXp(x)==80000)).All(x=>x),"ACTUAL_CAPTURED_BEFORE_SOCIETY_READY_OPENING_VALUES");
            Need(states.Select(s=>s.BodyId).SequenceEqual(a.Select(s=>s.BodyId))&&states.Select(s=>s.BodyId).SequenceEqual(((JArray)b["bodies"]!).Select(Id)),"SAME_PERSISTENT_BODIES");
            for(int i=0;i<2;i++)Need(states[i].PublicCharacterId==a[i].PublicCharacterId&&JToken.DeepEquals(Json(a[i].Identity),Json(states[i].Identity)),"EXACT_PUBLIC_ID_FULL_IDENTITY");
            Need(corpses.Count==1&&eventRows.Count==2&&receipts.Count==3&&ops.All(id=>receipts.Count(r=>Id(r["operation"])==id)==1),"UNIQUE_ONE_CORPSE_THREE_ACTUAL_OPERATIONS");
            var cr=corpses[0]!;
        Need((string?)cr["kind"]=="corpse"&&(int)cr["format"]! ==3&&!(bool)cr["tombstone"]!&&(long)cr["version"]! ==1,"CORPSE_FORMAT3_NOT_LOOTED_OR_TOMBSTONED");
            var body=S2Corpse.Decode(Hex(cr["payload_hex"],16384));body.Validate();
        Guid corpse=S1InventoryCatalog.DeterministicId(damage,"corpse");
        var victim=states[1];
        var death=victim.Death;
            Need(body.Id==corpse&&Id(cr["id"])==corpse&&body.OwnerCharacterId==actors[1]&&body.BodyId==a[1].BodyId&&body.DeathOperationId==damage&&death!=null&&death.CorpseId==corpse&&death.OperationId==damage&&death.BodyId==body.BodyId&&death.DeathUnixSeconds==body.DeathUnixSeconds&&death.RespawnAvailableUnixSeconds==body.DeathUnixSeconds+180,"PRODUCTION_DAMAGE_CORPSE_DEATH_LINK");
            Need((long)cr["expiry"]! ==body.ExpiresUnixSeconds&&body.ExpiresUnixSeconds==body.DeathUnixSeconds+3600&&body.X==death!.X&&body.Y==death.Y&&body.Z==death.Z&&body.Appearance==a[1].Identity.Appearance&&body.SkinTone==a[1].Identity.SkinTone&&body.Hair==a[1].Identity.Hair,"CORPSE_EXPIRY_POSITION_APPEARANCE");
            Need(victim.Vitals.Life==S2LifeState.Dead&&victim.Vitals.Parts[(int)S2BodyPart.Head]==0&&victim.Items.Count==0&&victim.Money==a[1].Money-a[1].Money/20,"DEAD_HEAD0_EMPTY_CHARACTER_FIVE_PERCENT_FEE");
        EqualItems(a[1].Items,body.Items,"ALL18_VICTIM_UID_TREE_FIELDS_ORIGIN_EXACT_ON_CORPSE");Need(victim.Vitals.Parts.Skip(1).SequenceEqual(a[1].Vitals.Parts.Skip(1)),"ONLY_ACTUAL_HEAD_HEALTH_LOST");
            var rifle=a[0].HeldFirearm!;
        var fired=ExpeditionRules.Propose(a[0],ExpeditionAction.Fire,out _);fired=S2Rules.ProposeWeaponWear(fired,rifle.Id);
        var expected=S2Rules.ProposeHands(fired,Guid.Empty);
            EqualItems(expected.Items,states[0].Items,"PRODUCTION_ONE_AMMO_SINGLE_BITS_WEAR_AND_STOW_EXACT");
        Need(states[0].Items.Single(i=>i.Id==rifle.Id).Slot==S1ItemSlot.Weapon&&states[0].HandsId==Guid.Empty&&states[0].Ammunition==57&&states[0].Money==a[0].Money&&states[0].Vitals.Life==S2LifeState.Conscious&&states[0].Health==100&&states[0].Vitals.BloodMl==5000&&states[0].Vitals.Shock==0&&states[0].Vitals.Pain==0&&states[0].Vitals.Fractures==0&&states[0].Vitals.Bleeding.All(x=>x==0)&&Enum.GetValues<S2BodyPart>().All(x=>states[0].Vitals.Parts[(int)x]==S2Vitals.Maximum(x)),"SHOOTER_UNHARMED_SAME_WALLET_AMMO57_STOW_WEAPON1");
            Need(body.Items.Concat(states.SelectMany(s=>s.Items)).Select(i=>i.Id).Distinct().Count()==36&&states.Sum(s=>s.Items.Count)+body.Items.Count==36,"SCOPED36_UID_CUSTODY_EXACTLY_ONCE");
            for(int i=0;i<2;i++){Need(states[i].Skills.GeneralXp==a[i].Skills.GeneralXp+(i==0?5:0),"SOURCE_COMBAT_GENERAL_XP_ONLY5");
        foreach(var skill in Enum.GetValues<S3Skill>().Where(x=>x!=S3Skill.None))Need(states[i].GetSkillXp(skill)==a[i].GetSkillXp(skill)+(i==0&&skill==S3Skill.Weapons?5:0),"SOURCE_WEAPONS5_ALL_OTHER_SKILLS_EXACT");}
            var store=new PostgreSqlCharacterStore(()=>new NpgsqlConnection(wc));
        var verified=new JObject();
            foreach(var op in ops){var row=receipts.Single(r=>Id(r["operation"])==op);byte[] result=Hex(row["result_hex"],8192);
        Need(Hex(row["fingerprint_hex"],32).Length==32&&Hex(row["world_receipt_hex"],8192).Length>0,"ACTUAL_PK_FINGERPRINT_WORLD_RECEIPT_BYTES");
        var loaded=await store.LoadWorldOperationAsync(world,op,token);
        Need(loaded!=null&&loaded.Result.SequenceEqual(result)&&loaded.ActorCharacterId==Id(row["actor"]),"PRODUCTION_WORLD_RECEIPT_DECODER_RESULT_ACTOR");
                var cv=Versions(loaded!.Characters);
        var ev=Versions(loaded.Entities);
        Need((long)row["version"]! ==cv[loaded.ActorCharacterId],"OPERATION_ROW_ACTOR_COMMITTED_VERSION");
        var wanted=op==damage?actors:new[]{actors[0]};
        Need(cv.Keys.ToHashSet().SetEquals(wanted)&&cv.All(v=>v.Value<=(long)chars.Single(x=>Id(x["id"])==v.Key)["version"]!),"RECEIPT_CHARACTER_VERSIONS_OWNERS");
                Need(ev.Keys.ToHashSet().SetEquals(op==damage?new[]{progressId,corpse,eventReceipts[1]}:op==fire?new[]{progressId,eventReceipts[0]}:Array.Empty<Guid>())&&(!ev.ContainsKey(progressId)||ev[progressId]<=(long)p["version"]!)&&(op!=damage||ev.TryGetValue(corpse,out var ver)&&ver==1),"RECEIPT_ENTITY_VERSION_COVERAGE");
                if(op==fire){Need(Id(row["actor"])==actors[0],"FIRE_PERSISTED_ACTOR");
        var aim=native!["aim_proposal"]!["normalized_aim"]!;
        Need(S3WeaponReceipt.Read(result,ExpeditionAction.Fire,(float)aim["x"]!,(float)aim["y"]!,(float)aim["z"]!)=="Выстрел","ACTUAL_FIRE_PAYLOAD_RECEIPT");}
                else if(op==damage){using var stream=new MemoryStream(result);using var r=new BinaryReader(stream);
        Need(r.ReadString()=="S2_COMBAT_V1"&&new Guid(r.ReadBytes(16))==fire&&new Guid(r.ReadBytes(16))==actors[0]&&new Guid(r.ReadBytes(16))==actors[1]&&new Guid(r.ReadBytes(16))==a[1].BodyId&&new Guid(r.ReadBytes(16))==a[0].BodyId&&new Guid(r.ReadBytes(16))==Guid.Empty&&r.ReadByte()==(byte)S2BodyPart.Head,"ACTUAL_HEAD_COMBAT_RESULT_BINDING");
        float d=r.ReadSingle(),pen=r.ReadSingle(),cos=r.ReadSingle();
        Need(float.IsFinite(d)&&d>0&&d<=500&&float.IsFinite(pen)&&pen>0&&float.IsFinite(cos)&&cos>=0&&cos<=1&&!r.ReadBoolean()&&stream.Position==stream.Length&&Id(row["actor"])==actors[1],"COMBAT_PAYLOAD_FINITE_NOT_MUTANT_VICTIM_ROW");
        Need(body.DeathUnixSeconds<=(decimal)row["committed_unix"]!&&(decimal)row["committed_unix"]!<body.DeathUnixSeconds+15,"DEATH_COMMIT_TIMESTAMP_LINK");}
                else{using var stream=new MemoryStream(result);using var r=new BinaryReader(stream);
        Need(r.ReadString()=="S2_INTENT_1"&&r.ReadInt32()==0&&new Guid(r.ReadBytes(16))==Guid.Empty&&r.ReadUInt64()==ulong.MaxValue&&r.ReadInt32()==(int)S2BodyPart.Chest&&r.ReadString()=="Предмет выбран в руки"&&stream.Position==stream.Length&&Id(row["actor"])==actors[0],"NORMAL_HANDS_EMPTY_STOW_DURABLE_RECEIPT");}
                verified[op.ToString("D")]=new JObject{["result_sha256"]=Hash(result),["fingerprint_sha256"]=(string?)row["fingerprint_hex"],["world_receipt_sha256"]=Hash(Hex(row["world_receipt_hex"],8192)),["characters"]=Json(cv),["entities"]=Json(ev)};
            }
            Need(misses.All(op=>fire!=op)&&missDamages.All(op=>damage!=op)&&JToken.DeepEquals(missRows,before["capture"]!["miss_receipts"])&&JToken.DeepEquals(missEvents,before["capture"]!["miss_events"]),"BOTH_ACCEPTED_MISS_ROWS_EVENTS_EXACT_PRESERVED_NEW_OPERATION");
            var oldpg=ReadProgress(before["capture"]!["progress"]!);
        Guid fireEvent=S1InventoryCatalog.DeterministicId(fire,"s3-result"),hitEvent=S1InventoryCatalog.DeterministicId(damage,"s3-result");
        Need(!oldpg.ProcessedEvents.Contains(fireEvent)&&!oldpg.ProcessedEvents.Contains(hitEvent)&&pg.ProcessedEvents.Contains(fireEvent)&&pg.ProcessedEvents.Contains(hitEvent)&&pg.ProcessedOperations.Contains(S1InventoryCatalog.DeterministicId(fire,"event:"+fireEvent))&&pg.ProcessedOperations.Contains(S1InventoryCatalog.DeterministicId(damage,"event:"+hitEvent)),"ACTUAL_SOURCE_FIRE_COMBAT_PROGRESS_EVENT_IDS");
            for(int i=0;i<2;i++){
                Guid operation=i==0?fire:damage,eventId=S1InventoryCatalog.DeterministicId(operation,"s3-result");var row=eventRows.Single(r=>Id(r["id"])==eventReceipts[i]);
                Need((string?)row["kind"]=="s3-event-receipt"&&(int)row["format"]! ==1&&(long)row["version"]! ==1&&!(bool)row["tombstone"]!,"IMMUTABLE_TYPED_AUTHORITATIVE_EVENT_ENTITY");
                var er=JObject.Parse(Encoding.UTF8.GetString(Hex(row["payload_hex"],8192)));Need(er.Properties().Select(x=>x.Name).ToHashSet().SetEquals(new[]{"ServerId","OperationId","EventId","ActorId","Unix","Event"})&&Id(er["ServerId"])==world&&Id(er["OperationId"])==operation&&Id(er["EventId"])==eventId&&Id(er["ActorId"])==actors[0],"EXACT_EVENT_RECEIPT_OPERATION_OWNER_WORLD_HEADER");
                var e=er["Event"]!.ToObject<S3AuthoritativeEvent>()!;Need(e.Id==eventId&&e.Actor==actors[0]&&e.Unix==(long)er["Unix"]!&&e.Unix>0&&e.Successful&&!e.AwardSimpleActionXp&&e.LocationId=="world"&&e.ItemId==Guid.Empty&&e.TradeTurnover==0&&e.AttackPenalty==0&&e.PresenceSeconds==0&&e.DistanceMeters==0,"SOURCE_EVENT_NO_BLANKET_XP_OR_EXTRA_ACTION");
                Need(i==0?e.Kind==S3ProgressEventKind.WorldAction&&e.Skill==S3Skill.None&&e.Quantity==1&&e.Action=="fire"&&e.TargetCharacter==Guid.Empty&&!e.Killed&&!e.Hostile&&e.DamageMilliHp==0:e.Kind==S3ProgressEventKind.Combat&&e.Skill==S3Skill.Weapons&&e.Quantity==40&&e.Action=="player-damage"&&e.TargetCharacter==actors[1]&&e.Killed&&e.Hostile&&e.DamageMilliHp==40000,"ACTUAL_FIRE_COMBAT_SOURCE_EVENT_CONTENT");
            }
            capture["verified_receipts"]=verified;capture["corpse_typed"]=Json(body);capture["all18_corpse_item_fields"]=Items(body.Items);
        }
        await tx.RollbackAsync(token);
        var output=new JObject{["purpose"]="devgame-s3-corpse-two-miss-readonly-v1",["status"]=mode=="before"?"SCOPED_CORPSE_TWO_MISS_BEFORE_TYPED_PASS":"SCOPED_CORPSE_TWO_MISS_AFTER_TYPED_PASS_ART_REVIEW_PENDING",["run_id"]=run,["server_id"]=world.ToString("D"),["mode"]=mode,["baseline_kind"]="society-ready-two-misses",["opening_profile_verified"]=true,["current_two_miss_verified"]=true,["opening_before_sha256"]="71a16a6c0d7300f95ce5f6e182f1f03ba4bcf1de1701030f5111a65d246f3402",["miss_fire_operations"]=new JArray(misses.Select(op=>op.ToString("D"))),["both_miss_damage_operations_absent"]=true,["accepted_misses_preserved"]=2,["new_fire_authorized"]=false,["new_intent_authorized"]=false,["old_accepted_misses_preserved"]=true,["readonly_startup"]=true,["default_transaction_read_only"]="on",["transaction_read_only"]="on",["corpse_entities_count"]=corpses.Count,["checks"]=checks,["capture"]=capture,["owners"]=new JArray(states.Select((s,i)=>new JObject{["ordinal"]=i+2,["account"]=s.CharacterId.ToString("D"),["body"]=s.BodyId.ToString("D"),["public_id"]=s.PublicCharacterId,["money"]=s.Money,["ammo"]=s.Ammunition,["health"]=s.Health,["life"]=(int)s.Vitals.Life,["blood"]=s.Vitals.BloodMl,["general_xp"]=s.Skills.GeneralXp,["skill_xp"]=Json(Enum.GetValues<S3Skill>().Where(k=>k!=S3Skill.None).ToDictionary(k=>k.ToString(),s.GetSkillXp)),["identity"]=Json(s.Identity),["vitals"]=Json(s.Vitals),["skills"]=Json(s.Skills),["items"]=Items(s.Items)})),["feed_DTO_observed"]=false,["full_world_transaction_history_rehash_proved"]=false,["full_progress_history_exact_proved"]=false,["human_three_frame_review_pending"]=true};
        string json=output.ToString(Formatting.None);
        Need(Encoding.UTF8.GetByteCount(json)<=262144,"PRIVATE_OUTPUT256K");Console.WriteLine(json);
    }
}
#endif
