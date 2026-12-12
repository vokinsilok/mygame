#if DEVGAME_S3_CORPSE_TYPED_V2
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

static class ReaderV2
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
        Need(Environment.GetEnvironmentVariable("CORPSE_READ_ONLY")=="1","EXPLICIT_READ_ONLY_ENV");
        string raw=Console.In.ReadToEnd();
        Need(Encoding.UTF8.GetByteCount(raw)<=262144,"INPUT256K");
        var b=JObject.Parse(raw);
        foreach(var assembly in new[]{typeof(ReaderV2).Assembly,typeof(ExpeditionState).Assembly,typeof(NpgsqlConnection).Assembly,typeof(JsonConvert).Assembly})Need(Hash(File.ReadAllBytes(assembly.Location))==(string?)b["binary_sha256"]![Path.GetFileName(assembly.Location)],"ACTUAL_LOADED_PRODUCTION_BINARY_SHA");
        string mode=(string)b["mode"]!,run=(string)b["run_id"]!;
        Guid world=Id(b["server_id"]),foreign=Id(b["foreign_server_id"]);
        Need((string?)b["run"]=="t3-visual-corpse-s3b-r1"&&(string?)b["profile"]=="s3.0.0-dev"&&(int?)b["protocol"]==204&&(mode is "before" or "after")&&Regex.IsMatch(run,"\\A[0-9a-f]{32}\\z")&&Guid.ParseExact(run,"N")!=Guid.Empty&&foreign!=world&&world.ToString("D")!="75e6925e-44e7-4786-9a25-6cb21ff6f904"&&foreign.ToString("D")!="75e6925e-44e7-4786-9a25-6cb21ff6f904","FIXED_FRESH_NAMESPACE");
        var actors=((JArray)b["accounts"]!).Select(Id).ToArray();
        Need(actors.Length==2&&actors.Distinct().Count()==2,"ONLY_TWO_ORDINARY_ACCOUNTS");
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
        var ops=new List<Guid>();
        Guid fire=Guid.Empty,damage=Guid.Empty,stow=Guid.Empty;JObject? native=null;
        if(mode=="after"){native=(JObject)b["native"]!;fire=Id(native["fire_operation"]);
        Guid body=Id(b["bodies"]![1]);damage=S1InventoryCatalog.DeterministicId(fire,"damage:"+body.ToString("D"));
        var ui=((JArray)native["proof"]!).Where(x=>(string?)x["UI_action"]=="StowHands").ToArray();
        Need(ui.Length==1&&((JArray)native["proof"]!).Count==1,"ONE_STOW_NO_EXTRA_ITEM_ACTIONS");stow=Id(ui[0]["actual_owner_ACK_operation"]);ops.AddRange(new[]{fire,damage,stow});eventReceipts=new[]{fire,damage}.Select(op=>S1InventoryCatalog.DeterministicId(S1InventoryCatalog.DeterministicId(op,"s3-result"),"s3-event-receipt")).ToArray();}
        async Task<JArray> Rows(string sql){await using var cmd=new NpgsqlCommand(sql,c,tx){CommandTimeout=5};cmd.Parameters.AddWithValue("world",world);cmd.Parameters.AddWithValue("ids",actors);cmd.Parameters.AddWithValue("ops",ops.ToArray());cmd.Parameters.AddWithValue("progress",progressId);cmd.Parameters.AddWithValue("events",eventReceipts);object? value=await cmd.ExecuteScalarAsync(token);
        return value is null or DBNull?new JArray():JArray.Parse((string)value);}
        var chars=await Rows("SELECT json_agg(q) FROM(SELECT character_id::text id,version,format_version format,encode(state,'hex') state_hex FROM devgame_world.characters WHERE server_id=@world AND character_id=ANY(@ids) ORDER BY character_id LIMIT 3)q");
        var corpses=await Rows("SELECT json_agg(q) FROM(SELECT entity_id::text id,kind,version,format_version format,encode(payload,'hex') payload_hex,tombstone,extract(epoch FROM expires_at)::bigint expiry FROM devgame_world.entities WHERE server_id=@world AND kind='corpse' ORDER BY entity_id LIMIT 4)q");
        var progress=await Rows("SELECT json_agg(q) FROM(SELECT entity_id::text id,kind,version,format_version format,encode(payload,'hex') payload_hex,tombstone FROM devgame_world.entities WHERE server_id=@world AND entity_id=@progress LIMIT 2)q");
        var eventRows=await Rows("SELECT json_agg(q) FROM(SELECT entity_id::text id,kind,version,format_version format,encode(payload,'hex') payload_hex,tombstone FROM devgame_world.entities WHERE server_id=@world AND entity_id=ANY(@events) ORDER BY entity_id LIMIT 3)q");
        var receipts=await Rows("SELECT json_agg(q) FROM(SELECT operation_id::text operation,character_id::text actor,version,encode(result,'hex') result_hex,encode(fingerprint,'hex') fingerprint_hex,encode(world_receipt,'hex') world_receipt_hex,extract(epoch FROM committed_at) committed_unix FROM devgame_world.operations WHERE server_id=@world AND operation_id=ANY(@ops) ORDER BY operation_id LIMIT 4)q");
        Need(chars.Count==2&&actors.All(id=>chars.Count(r=>Id(r["id"])==id)==1)&&progress.Count==1,"BOUNDED_TWO_CHARACTERS_ONE_PROGRESS");
        var p=(JObject)progress[0]!;
        Need(Id(p["id"])==progressId&&(string?)p["kind"]=="s3-progress"&&(int)p["format"]! ==1&&!(bool)p["tombstone"]!,"TYPED_PROGRESS_FORMAT_WORLD");
        S3ProgressState ReadProgress(JToken r){var s=JsonConvert.DeserializeObject<S3ProgressState>(Encoding.UTF8.GetString(Hex(r["payload_hex"],131072)))!;
        Need(s!=null&&s.ServerId==world,"PROGRESS_WORLD");S3ProgressRules.ValidateForPersistence(s);
        return s;}
        var pg=ReadProgress(p);
        var states=actors.Select(a=>Decode(chars.Single(r=>Id(r["id"])==a),a)).ToArray();
        var capture=new JObject{["characters"]=chars,["corpses"]=corpses,["progress"]=p,["receipts"]=receipts,["events"]=eventRows};
        if(mode=="before"){
            Need(corpses.Count==0&&receipts.Count==0,"BEFORE_CORPSES_ZERO");
            foreach(var s in states){Need(s.Death==null&&s.Money==100000&&s.Ammunition==60&&s.Health==100&&s.Vitals.Life==S2LifeState.Conscious&&s.Vitals.BloodMl==5000&&s.Vitals.Shock==0&&s.Vitals.Pain==0&&!s.Vitals.Sleeping&&s.Vitals.Fractures==0&&s.Vitals.Bleeding.All(x=>x==0)&&Enum.GetValues<S2BodyPart>().All(x=>s.Vitals.Parts[(int)x]==S2Vitals.Maximum(x)),"BEFORE_SOCIETY_READY_HEALTHY");
        Need(s.Items.Count==18&&s.Skills.GeneralXp==100000&&Enum.GetValues<S3Skill>().Where(x=>x!=S3Skill.None).All(x=>s.GetSkillXp(x)==80000)&&s.Items.All(i=>i.Template is not S1ItemTemplate.ArmorVest and not S1ItemTemplate.Helmet)&&s.HeldFirearm?.Template==S1ItemTemplate.Rifle,"BEFORE_SOCIETY_READY18_OPENING_XP_RIFLE_HANDS_NO_ARMOR");
                Need(pg.Characters.TryGetValue(s.CharacterId,out var opening)&&opening.CharacterId==s.CharacterId&&opening.PlayedSeconds==86400&&opening.CompletedQuestIds.SequenceEqual(new[]{"zastava-supply","zastava-workshop"})&&opening.Access.Count==0&&opening.Reputation.Count==2
                     &&opening.Reputation.All(x=>x.GroupId==Guid.Empty&&x.TradeRemainder==0&&x.DamageMilliHpRemainder==0)&&opening.Reputation.Count(x=>x.NpcId==S3ProgressRules.RegistrarNpcId&&x.Value==200)==1&&opening.Reputation.Count(x=>x.NpcId==S3ProgressRules.TraderNpcId&&x.Value==100)==1,"EXACT_SOCIETY_READY_PROGRESS_OPENING_PREHISTORY");}
            Need(states.SelectMany(s=>s.Items).Select(i=>i.Id).Distinct().Count()==36,"BEFORE_GLOBAL36_UIDS_UNIQUE");
        }else{
            var before=(JObject)b["before"]!;
        Need((string?)before["run_id"]==run&&Id(before["server_id"])==world&&(string?)before["status"]=="SCOPED_CORPSE_BEFORE_TYPED_PASS"&&(string?)before["baseline_kind"]=="society-ready"&&(bool?)before["opening_profile_verified"]==true&&(int)before["corpse_entities_count"]! ==0,"AUTHENTIC_SAME_NAMESPACE_BEFORE");
            var old=((JArray)before["capture"]!["characters"]!).ToArray();
        var a=actors.Select(id=>Decode(old.Single(r=>Id(r["id"])==id),id)).ToArray();
        Need(a.All(s=>s.Money==100000&&s.Skills.GeneralXp==100000&&s.Ammunition==60&&s.Items.Count==18&&Enum.GetValues<S3Skill>().Where(x=>x!=S3Skill.None).All(x=>s.GetSkillXp(x)==80000)),"ACTUAL_CAPTURED_BEFORE_SOCIETY_READY_OPENING_VALUES");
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
        Need(states[0].Items.Single(i=>i.Id==rifle.Id).Slot==S1ItemSlot.Weapon&&states[0].HandsId==Guid.Empty&&states[0].Ammunition==59&&states[0].Money==a[0].Money&&states[0].Vitals.Life==S2LifeState.Conscious&&states[0].Health==100&&states[0].Vitals.BloodMl==5000&&states[0].Vitals.Shock==0&&states[0].Vitals.Pain==0&&states[0].Vitals.Fractures==0&&states[0].Vitals.Bleeding.All(x=>x==0)&&Enum.GetValues<S2BodyPart>().All(x=>states[0].Vitals.Parts[(int)x]==S2Vitals.Maximum(x)),"SHOOTER_UNHARMED_SAME_WALLET_AMMO59_STOW_WEAPON1");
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
        var output=new JObject{["purpose"]="devgame-s3-corpse-readonly-v1",["status"]=mode=="before"?"SCOPED_CORPSE_BEFORE_TYPED_PASS":"SCOPED_CORPSE_AFTER_TYPED_PASS_ART_REVIEW_PENDING",["run_id"]=run,["server_id"]=world.ToString("D"),["mode"]=mode,["baseline_kind"]="society-ready",["opening_profile_verified"]=true,["readonly_startup"]=true,["default_transaction_read_only"]="on",["transaction_read_only"]="on",["corpse_entities_count"]=corpses.Count,["checks"]=checks,["capture"]=capture,["owners"]=new JArray(states.Select((s,i)=>new JObject{["ordinal"]=i+2,["account"]=s.CharacterId.ToString("D"),["body"]=s.BodyId.ToString("D"),["public_id"]=s.PublicCharacterId,["money"]=s.Money,["ammo"]=s.Ammunition,["items"]=Items(s.Items)})),["feed_DTO_observed"]=false,["full_world_transaction_history_rehash_proved"]=false,["full_progress_history_exact_proved"]=false,["human_three_frame_review_pending"]=true};
        string json=output.ToString(Formatting.None);
        Need(Encoding.UTF8.GetByteCount(json)<=262144,"PRIVATE_OUTPUT256K");Console.WriteLine(json);
    }
}
#endif
