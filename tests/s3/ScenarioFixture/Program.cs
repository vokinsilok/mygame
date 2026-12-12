using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DevGame.S1;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Npgsql;

// Только новый объявленный synthetic world. Нельзя обновить персонажа, повторить seed
// или принять произвольный blob. Производственные исходники читаются напрямую csproj.
const string Purpose = "devgame-s3-qa-v1";
const string DefaultServer = "75e6925e-44e7-4786-9a25-6cb21ff6f904";
string[] names = { "economy", "auction", "society", "storage", "progress", "administration", "spawn" };
try
{
    var action = args.FirstOrDefault();
    Require(action is "seed-population" or "inspect" or "inspect-life" or "inspect-world" or "self-check" or "self-check-calendar", "ARGUMENTS");
    string Arg(string name)
    {
        int i = Array.IndexOf(args, name);
        Require(i >= 1 && i + 1 < args.Length, "ARGUMENTS");
        return args[i + 1];
    }
    if (action == "self-check-calendar")
    {
        // Связная проверка initial profile в памяти, до Env/Open/Store. Никаких игровых сохранений.
        var serverId = Guid.NewGuid();
        var prepared = Enumerable.Range(0, 50).Select(i => Initial(Guid.NewGuid(),
            i < 8 ? "society-ready" : "economy-basic", 0, .09f, 12)).ToArray();
        Require(prepared.All(row => row.Character.Items.Count(item => item.Template == S1ItemTemplate.Food) == 1
            && row.Character.Items.Count(item => item.Template == S1ItemTemplate.Water) == 1), "CALENDAR_ORDINARY_INITIAL");
        long calendarNow = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var docs = Defaults(serverId, prepared[0].Character.CharacterId, calendarNow);
        var calendarProgress = (S3ProgressState)docs[4];
        var states = prepared.Select(row => row.Character).ToList();
        for (int i = 0; i < prepared.Length; i++)
        {
            calendarProgress.Characters.Add(states[i].CharacterId, prepared[i].Progress);
            CalendarFixture.SetSyntheticOpeningBalance(states[i], i);
        }
        var declaration = JObject.FromObject(CalendarFixture.Prepare(serverId, calendarNow, docs, states));
        long deadline = (long)declaration["deadline_unix_seconds"]!;
        Require((long)declaration["captured_real_unix_seconds"]! == calendarNow && deadline == calendarNow + 180
            && (bool)declaration["clock_override"]! == false && (bool)declaration["synthetic_prehistory"]!
            && DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= calendarNow, "CALENDAR_REAL_TIME_DECLARATION");
        var auction = (S3AuctionState)docs[1];
        var society = (S3SocietyState)docs[2];
        var storage = (S3StorageState)docs[3];
        var bidLot = auction.Lots.Single(l => l.Id == Guid.Parse((string)declaration["active_lot"]!));
        var unsoldLot = auction.Lots.Single(l => l.Id == Guid.Parse((string)declaration["unsold_lot"]!));
        var warningLot = auction.Lots.Single(l => l.Id == Guid.Parse((string)declaration["warning_lot"]!));
        Require(auction.Lots.Count == 3 && auction.Lots.All(l => l.EndsUnixSeconds - l.CreatedUnixSeconds == 86400
                && auction.Settings.DurationsSeconds.Contains(l.EndsUnixSeconds - l.CreatedUnixSeconds)
                && l.CreatedUnixSeconds < calendarNow)
            && bidLot.EndsUnixSeconds == deadline && unsoldLot.EndsUnixSeconds == deadline + 150
            && S3Auction.MainDeadline(auction, warningLot) == deadline
            && auction.Settings.StorageSeconds == 604800 && auction.Settings.ExtraStorageSeconds == 86400,
            "CALENDAR_DEFAULT_PERIODS");
        Require(bidLot.Status == S3AuctionStatus.Active && bidLot.Escrows.Count == 2
            && bidLot.Escrows[states[2].CharacterId] == 100 && bidLot.Escrows[states[3].CharacterId] == 150
            && bidLot.WinnerId == states[3].CharacterId && states[2].Money == 99900 && states[3].Money == 99850,
            "CALENDAR_ESCROW");
        Require(storage.Bunkers.Count == 2 && storage.Bunkers.All(b => b.PaidUntilUnixSeconds == deadline
                && b.RentPeriodSeconds == 604800 && b.Debt == 0 && !b.DebtRecorded)
            && storage.Bunkers.Single(b => b.Kind == S3StorageBunkerKind.Faction).RentPrice == 2000
            && storage.Bunkers.Single(b => b.Kind == S3StorageBunkerKind.Personal).RentPrice == 500
            && society.Groups.Single().TreasuryBalance == 0 && new[] { 4, 5, 6 }.All(i => states[i].Money == 0),
            "CALENDAR_PAID_ROOMS_AND_EMPTY_WALLETS");
        Require(storage.Equipment.Count == 2 && storage.Equipment.All(e => e.Kind == S3StorageEquipmentKind.Cupboard
                && !e.Permanent && e.PaidUntilUnixSeconds == deadline && e.Slot == 0
                && storage.Containers.Single(c => c.Id == e.Id).Items.Single().Template == S1ItemTemplate.Cloth
                && storage.Containers.Single(c => c.Id == e.Id).Items.Single().Quantity == 6)
            && storage.Visits.Count == 3 && storage.Visits.All(v => v.InvalidSinceUnixSeconds == 0
                && v.Outside.Z == 6 && v.Outside.X == (v.CharacterId == states[6].CharacterId ? -6 : -10)),
            "CALENDAR_CONTENTS_AND_VISITS");
        var allUids = states.SelectMany(c => c.Items.Select(i => i.Id))
            .Concat(storage.Containers.SelectMany(c => c.Items.Select(i => i.Id)))
            .Concat(auction.Lots.SelectMany(l => l.Item.Items.Select(i => i.Id))).ToArray();
        Require(allUids.Length > 0 && allUids.All(id => id != Guid.Empty)
            && allUids.Distinct().Count() == allUids.Length, "CALENDAR_UID_OWNERSHIP");
        foreach (var state in states)
        {
            state.Validate();
            var decoded = ExpeditionState.Decode(state.Encode());
            Require(ExpeditionState.Format == 6 && decoded.SourceFormat == 6
                && decoded.Encode().SequenceEqual(state.Encode()), "CALENDAR_CHARACTER_CODEC");
        }
        var documentBytes = docs.Select(Bytes).ToArray();
        for (int i = 0; i < names.Length; i++)
            Require(Bytes(Decode(names[i], documentBytes[i], serverId)).SequenceEqual(documentBytes[i]), "CALENDAR_DOCUMENT_CODEC");

        // Один чистый переход на копии подтверждает escrow→seller/refund без ожидания часов.
        // Это вызов pure rules с аргументом времени; runtime/системные часы не меняются.
        var settledAuction = (S3AuctionState)Decode("auction", documentBytes[1], serverId);
        var settledCharacters = states.ToDictionary(c => c.CharacterId, c => c.Copy());
        var beforeMoney = states.ToDictionary(c => c.CharacterId, c => c.Money);
        S3Auction.SettleDue(settledAuction, settledCharacters, new HashSet<Guid>(), deadline, Guid.NewGuid());
        var settledLot = settledAuction.Lots.Single(l => l.Id == bidLot.Id);
        int sellerCredit = 150 - S3Money.Fee(150, bidLot.SavedSaleFeePercent);
        Require(settledLot.Status == S3AuctionStatus.Pending && settledLot.Outcome == S3AuctionOutcome.Sold
            && settledLot.EscrowsReleased && settledLot.RecipientId == states[3].CharacterId
            && settledCharacters[states[1].CharacterId].Money == beforeMoney[states[1].CharacterId] + sellerCredit
            && settledCharacters[states[2].CharacterId].Money == beforeMoney[states[2].CharacterId] + 100
            && settledCharacters[states[3].CharacterId].Money == beforeMoney[states[3].CharacterId],
            "CALENDAR_PURE_SETTLEMENT_REFUNDS");
        var settledBytes = Bytes(settledAuction);
        S3Auction.SettleDue(settledAuction, settledCharacters, new HashSet<Guid>(), deadline, Guid.NewGuid());
        Require(Bytes(settledAuction).SequenceEqual(settledBytes)
            && settledCharacters[states[1].CharacterId].Money == beforeMoney[states[1].CharacterId] + sellerCredit
            && settledCharacters[states[2].CharacterId].Money == beforeMoney[states[2].CharacterId] + 100
            && docs.Select(Bytes).Select((bytes, i) => bytes.SequenceEqual(documentBytes[i])).All(x => x)
            && states.All(c => c.Money == beforeMoney[c.CharacterId]), "CALENDAR_COPY_AND_SINGLE_SETTLEMENT");
        settledAuction.Validate();
        Decode("auction", settledBytes, serverId);
        foreach (var state in settledCharacters.Values)
            Require(ExpeditionState.Decode(state.Encode()).Encode().SequenceEqual(state.Encode()), "CALENDAR_SETTLED_CODEC");
        Console.WriteLine(JsonConvert.SerializeObject(new { action, profile = "calendar-offline-v1", passed = true,
            synthetic_initial_state = true, gameplay_progress_claimed = false, runtime_or_database_checked = false,
            system_clock_changed = false, server_clock_override = false, characters = states.Count,
            character_format = ExpeditionState.Format, typed_documents = names,
            captured_real_unix_seconds = calendarNow, deadline_unix_seconds = deadline,
            default_bid_duration_seconds = 86400, default_rent_period_seconds = 604800,
            visits = storage.Visits.Count, cupboards = storage.Equipment.Count, unique_item_uids = allUids.Length,
            escrow = new[] { 100, 150 }, pure_offline_settlement = new { seller_credit = sellerCredit, losing_refund = 100,
                winner_extra_charge = 0, repeated_settlement_unchanged = true },
            characters_and_seven_documents_roundtrip = true, prepared_profile_unchanged_by_settlement = true }));
        return;
    }
    if (action == "self-check")
    {
        var id = Guid.NewGuid();
        var initial = Initial(id, "society-ready", 1, .09f, 6);
        var state = initial.Character;
        var decoded = ExpeditionState.Decode(state.Encode());
        Require(ExpeditionState.Format == 6 && decoded.SourceFormat == 6 && decoded.CharacterId == id
            && decoded.Money == state.Money && decoded.StrengthXp == 80000 && decoded.TradingXp == 80000
            && decoded.Encode().SequenceEqual(state.Encode()), "FORMAT_SIX_ROUNDTRIP");
        Require(state.Items.Count(item => item.Template == S1ItemTemplate.Food) == 1
            && state.Items.Count(item => item.Template == S1ItemTemplate.Water) == 1 && Math.Abs(state.Y - .09f) < .0001f,
            "ORDINARY_PROFILE_CHANGED");
        var docs = Defaults(id, Guid.NewGuid(), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        ((S3ProgressState)docs[4]).Characters.Add(id, initial.Progress);
        for (int i = 0; i < names.Length; i++) Decode(names[i], Bytes(docs[i]), id);
        var supplied = Enumerable.Range(0, 50).Select(i => Initial(Guid.NewGuid(), i < 8 ? "society-ready" : "economy-basic", 0, 1.12f, 12, true)).ToArray();
        foreach (var prepared in supplied)
        {
            var decodedSupplies = ExpeditionState.Decode(prepared.Character.Encode());
            ValidateSupplies(decodedSupplies);
            Require(decodedSupplies.Encode().SequenceEqual(prepared.Character.Encode()), "SUPPLIES_ROUNDTRIP");
            var baseline = ExpeditionState.Decode(prepared.Baseline);
            Require(baseline.Items.All(item => decodedSupplies.Items.Any(after => after.Id == item.Id
                && after.Template == item.Template && after.Quantity == item.Quantity && after.ParentId == item.ParentId
                && after.Slot == item.Slot)), "SUPPLIES_STARTER_UIDS");
        }
        var allUids = supplied.SelectMany(row => row.Character.Items).Select(item => item.Id).ToArray();
        Require(allUids.Distinct().Count() == allUids.Length, "SUPPLIES_GLOBAL_UIDS");
        Console.WriteLine(JsonConvert.SerializeObject(new { action, character_format = decoded.SourceFormat,
            typed_documents = names, passed = true, runtime_or_database_checked = false,
            sustain_supplies = new { characters = supplied.Length, food_per_character = 20,
                distinct_water_bottles_per_character = 8, water_ml_per_character = 8000,
                max_weight_grams = supplied.Max(row => row.Character.WeightGrams),
                min_carry_limit_grams = supplied.Min(row => row.Character.CarryLimitGrams),
                no_overweight = supplied.All(row => row.Character.WeightGrams <= row.Character.CarryLimitGrams),
                global_uids_unique = true, starter_uids_preserved = true }, ordinary_profile_unchanged = true }));
        return;
    }
    var runText = Env("DEVGAME_S3_QA_RUN_ID");
    Require(Regex.IsMatch(runText, "\\A[0-9a-f]{32}\\z"), "ISOLATION");
    var run = Guid.ParseExact(runText, "N");
    var server = Guid.ParseExact(Env("DEVGAME_S3_QA_SERVER_ID"), "D");
    var foreign = Guid.ParseExact(Env("DEVGAME_S3_QA_FOREIGN_SERVER_ID"), "D");
    Require(server != Guid.Empty && server.ToString("D") != DefaultServer && foreign != Guid.Empty
        && foreign != server && foreign.ToString("D") != DefaultServer
        && Env("DEVGAME_S3_QA_PURPOSE") == Purpose
        && Env("DEVGAME_SERVER_ID") == server.ToString("D")
        && Env("DEVGAME_WORLD_ID") == server.ToString("D"), "ISOLATION");
    var worldConnection = Env("DEVGAME_WORLD_DATABASE");
    await using var common = await Open(Env("DEVGAME_PLATFORM_DB"), "common", runText, run, server);
    await using var world = await Open(worldConnection, "world", runText, run, server);
    var store = new PostgreSqlCharacterStore(() => new NpgsqlConnection(worldConnection));
    var token = CancellationToken.None;
    Guid Entity(string name, Guid worldId) => S1InventoryCatalog.DeterministicId(worldId, "s3-" + name);
    object Envelope(object result) => new { purpose = Purpose, action, run_id = runText, server_id = server,
        foreign_server_id = foreign, captured_at = DateTimeOffset.UtcNow,
        synthetic_initial_state = true, gameplay_progress_claimed = false, result };

    if (action is "inspect" or "inspect-life")
    {
        var account = Guid.ParseExact(Arg("--account-id"), "D");
        Require(account != Guid.Empty, "ARGUMENTS");
        await using var owner = new NpgsqlCommand("SELECT count(*) FROM platform_accounts WHERE id=$1", common);
        owner.Parameters.AddWithValue(account);
        Require((long)(await owner.ExecuteScalarAsync())! == 1, "ACCOUNT");
        var saved = await store.LoadAsync(server, account, token);
        Require(saved != null, "CHARACTER_MISSING");
        var state = ExpeditionState.Decode(saved.State);
        Require(state.CharacterId == account && state.SourceFormat == saved.FormatVersion, "CHARACTER_OWNER");
        var outside = await store.LoadAsync(foreign, account, token);
        if (action == "inspect-life")
        {
            object Record(WorldEntityRecord row,object typed)=>row==null?null!:new {
                id=row.EntityId, version=row.Version, kind=row.Kind, format=row.FormatVersion,
                tombstone=row.Tombstone, expires_at=row.ExpiresAt, payload_sha256=Hash(row.Payload), payload=typed };
            var warning=await store.ReadEntityAsync(server,S1InventoryCatalog.DeterministicId(account,"s5-nlr-warning-v1"),token);
            if(warning!=null)Require(warning.Kind=="s5-nlr-warning"&&warning.FormatVersion==S5NlrWarning.Format,"WARNING_FORMAT");
            var ban=await store.ReadEntityAsync(server,S1InventoryCatalog.DeterministicId(account,"s2-nlr-ban"),token);
            if(ban!=null)Require(ban.Kind=="world-ban"&&ban.FormatVersion==1,"BAN_FORMAT");
            var bodies=new List<object>();
            foreach(var death in state.NlrZones.Select(z=>z.DeathOperationId).Concat(state.Death==null?Array.Empty<Guid>():new[]{state.Death.OperationId}).Distinct())
            {
                var body=await store.ReadEntityAsync(server,S1InventoryCatalog.DeterministicId(death,"corpse"),token);
                if(body==null){bodies.Add(new{death_operation=death,persisted=false});continue;}
                Require(body.Kind=="corpse"&&body.FormatVersion is >=1 and <=S2Corpse.Format,"CORPSE_FORMAT");
                var corpse=S2Corpse.Decode(body.Payload);
                Require(corpse.OwnerCharacterId==account&&corpse.Id==body.EntityId&&corpse.DeathOperationId==death,"CORPSE_OWNER");
                bodies.Add(Record(body,new{corpse.Id,corpse.OwnerCharacterId,corpse.BodyId,corpse.DeathOperationId,
                    corpse.DeathUnixSeconds,corpse.ExpiresUnixSeconds,corpse.Space,corpse.WorldId,corpse.RoomId,
                    position=new{x=corpse.X,y=corpse.Y,z=corpse.Z},items=corpse.Items.OrderBy(i=>i.Id).Select(i=>new{
                        uid=i.Id,template=i.Template.ToString(),quantity=i.Quantity,slot=i.Slot.ToString(),parent_uid=i.ParentId,
                        h=i.H,m=i.M,origin=i.Origin,bolt=i.BoltState,chamber=i.ChamberState,water_ml=i.WaterMl,
                        charge_seconds=i.ChargeSeconds,contaminated=i.Contaminated}).ToArray()}));
            }
            Console.WriteLine(JsonConvert.SerializeObject(Envelope(new{account_id=account,version=saved.Version,format=saved.FormatVersion,
                state_sha256=Hash(saved.State),snapshot=Snapshot(state),death=state.Death,nlr_zones=state.NlrZones,
                warning=Record(warning,warning==null?null:S5NlrWarning.Decode(warning.Payload,server,account)),
                ban=Record(ban,ban==null?null:JObject.Parse(Encoding.UTF8.GetString(ban.Payload))),corpses=bodies,
                readonly_inspection=true}),Formatting.Indented));return;
        }
        Console.WriteLine(JsonConvert.SerializeObject(Envelope(new { account_id = account, version = saved.Version,
            format = saved.FormatVersion, state_sha256 = Hash(saved.State), snapshot = Snapshot(state),
            foreign_namespace_character_missing = outside == null, readonly_inspection = true }), Formatting.Indented));
        return;
    }
    if (action == "inspect-world")
    {
        var documents = new List<object>();
        foreach (var name in names)
        {
            var record = await store.ReadEntityAsync(server, Entity(name, server), token);
            var outside = await store.ReadEntityAsync(foreign, Entity(name, foreign), token);
            if (record == null)
            {
                documents.Add(new { name, persisted = false, foreign_namespace_document_missing = outside == null });
                continue;
            }
            Require(record.Kind == "s3-" + name && record.FormatVersion == 1 && !record.Tombstone, "DOCUMENT_FORMAT");
            var typed = Decode(name, record.Payload, server);
            documents.Add(new { name, persisted = true, record.EntityId, record.Kind, record.Version,
                record.FormatVersion, payload_sha256 = Hash(record.Payload), typed_state = typed,
                foreign_namespace_document_missing = outside == null });
        }
        Console.WriteLine(JsonConvert.SerializeObject(Envelope(new { readonly_inspection = true, documents }), Formatting.Indented));
        return;
    }

    var populationFile = Arg("--population");
    var info = new FileInfo(populationFile);
    Require(info.Exists && info.LinkTarget == null && info.Length is > 0 and < 1048576, "POPULATION_FILE");
    if (!OperatingSystem.IsWindows()) Require(File.GetUnixFileMode(populationFile) == (UnixFileMode.UserRead | UnixFileMode.UserWrite), "POPULATION_FILE");
    var population = JObject.Parse(await File.ReadAllTextAsync(populationFile));
    Require((string)population["purpose"] == Purpose && (string)population["run_id"] == runText
        && (string)population["server_id"] == server.ToString("D") && (bool?)population["seeded"] == false, "POPULATION_FILE");
    string initialProfile = args.Contains("--initial-profile") ? Arg("--initial-profile") : "baseline";
    Require(initialProfile is "baseline" or "calendar-offline-v1", "INITIAL_PROFILE");
    bool calendar = initialProfile == "calendar-offline-v1";
    Require(initialProfile == ((string)population["initial_profile"] ?? "baseline")
        && initialProfile == (Environment.GetEnvironmentVariable("DEVGAME_S3_QA_INITIAL_PROFILE") ?? "baseline"), "INITIAL_PROFILE");
    Require(!calendar || ((Env("DEVGAME_S3_QA_RUN_NAME") is "t3-calendar-r1" or "t3-calendar-r2")
        && (string)population["run"] == Env("DEVGAME_S3_QA_RUN_NAME")), "CALENDAR_NEW_RUN_ONLY");
    bool sustainSupplies = args.Contains("--sustain-supplies");
    Require(!calendar || !sustainSupplies, "CALENDAR_PROFILE_EXCLUSIVE");
    Require(sustainSupplies == ((bool?)population["sustain_supplies"] ?? false)
        && sustainSupplies == (Environment.GetEnvironmentVariable("DEVGAME_S3_QA_SUSTAIN_SUPPLIES") == "1"), "SUPPLIES_PROFILE");
    JArray? sustainPoses = null;
    if (sustainSupplies)
    {
        Require(Regex.IsMatch(Env("DEVGAME_S3_QA_RUN_NAME"), "^t3-(load|soak)-[a-z0-9][a-z0-9-]{0,35}$")
            && (string)population["run"] == Env("DEVGAME_S3_QA_RUN_NAME"), "SUPPLIES_LOAD_NEW_STAND_ONLY");
        string sitesPath = Path.GetFullPath(Arg("--load-sites"));
        Require(sitesPath == Path.Combine(info.DirectoryName!, "load-sites.json"), "SUPPLIES_LOAD_SITES_PATH");
        var sitesInfo = new FileInfo(sitesPath);
        Require(sitesInfo.Exists && sitesInfo.LinkTarget == null && sitesInfo.Length is > 0 and < 1048576, "SUPPLIES_LOAD_SITES_FILE");
        if (!OperatingSystem.IsWindows()) Require(File.GetUnixFileMode(sitesPath) == (UnixFileMode.UserRead | UnixFileMode.UserWrite), "SUPPLIES_LOAD_SITES_FILE");
        byte[] sitesBytes = await File.ReadAllBytesAsync(sitesPath);
        Require(Hash(sitesBytes) == Env("DEVGAME_S3_QA_LOAD_SITES_SHA256") && Hash(sitesBytes) == (string)population["load_sites_sha256"], "SUPPLIES_LOAD_SITES_SHA");
        var sites = JObject.Parse(Encoding.UTF8.GetString(sitesBytes));
        const string loadScene = "Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity";
        Require((string)sites["purpose"] == Purpose && (string)sites["kind"] == "editor-load-sites-v1" && (string)sites["scene"] == loadScene
            && (string)sites["status"] == "supported50" && (bool?)sites["editor_physics_checked"] == true && (bool?)sites["corridor_checked_bidirectional"] == true && (bool?)sites["runtime_verified"] == false
            && JToken.DeepEquals(sites["author_sha_before"], sites["author_sha_after"])
            && (string)sites["author_sha_before"]![loadScene] == Env("DEVGAME_S3_QA_LOAD_SCENE_SHA256")
            && (string)population["load_sites_scene_sha256"] == Env("DEVGAME_S3_QA_LOAD_SCENE_SHA256"), "SUPPLIES_LOAD_SITES_PROOF");
        sustainPoses = sites["poses"] as JArray; Require(sustainPoses?.Count == 50, "SUPPLIES_LOAD_SITES_COUNT");
    }
    var rows = population["accounts"] as JArray;
    Require(rows?.Count == 50, "POPULATION_COUNT");
    var accounts = rows!.Select(row => Guid.ParseExact((string)row["account_id"]!, "D")).ToArray();
    Require(accounts.All(id => id != Guid.Empty) && accounts.Distinct().Count() == 50
        && rows.Select((row, i) => (int?)row["ordinal"] == i).All(x => x)
        && rows.Count(row => (string)row["placement"] == "cluster-30") == 30
        && rows.Count(row => (bool?)row["world_owner"] == true) == 1
        && (bool?)rows[0]["world_owner"] == true
        && Env("DEVGAME_WORLD_OWNER_CHARACTER_ID") == accounts[0].ToString("D"), "POPULATION_IDENTITY");
    Require(!calendar || rows.Select((row, i) => (string)row["kind"] == (i < 8 ? "society-ready" : "economy-basic")).All(x => x), "CALENDAR_POPULATION_KIND");
    // Нельзя issue session одновременно с bootstrap: те же rows platform_accounts.
    await using var accountLock = await common.BeginTransactionAsync();
    if (sustainSupplies || calendar)
    {
        await using var newCommon = new NpgsqlCommand("SELECT (SELECT count(*) FROM platform_accounts)=50 AND NOT EXISTS(SELECT 1 FROM platform_leases) AND NOT EXISTS(SELECT 1 FROM platform_snapshots)", common, accountLock);
        Require((bool)(await newCommon.ExecuteScalarAsync())!, "SUPPLIES_COMMON_NOT_NEW");
        await using var newWorld = new NpgsqlCommand("SELECT NOT EXISTS(SELECT 1 FROM devgame_world.characters) AND NOT EXISTS(SELECT 1 FROM devgame_world.entities) AND NOT EXISTS(SELECT 1 FROM devgame_world.operations)", world);
        Require((bool)(await newWorld.ExecuteScalarAsync())!, "SUPPLIES_WORLD_NOT_NEW");
    }
    if (calendar)
    {
        await using var otherWorld = new NpgsqlCommand("SELECT NOT EXISTS(SELECT 1 FROM devgame_world.resource_generations) AND NOT EXISTS(SELECT 1 FROM devgame_world.identities)", world);
        Require((bool)(await otherWorld.ExecuteScalarAsync())!, "CALENDAR_WORLD_NOT_EMPTY");
    }
    foreach (var account in accounts.OrderBy(id => id.ToString("N"), StringComparer.Ordinal))
    {
        await using var command = new NpgsqlCommand("SELECT generation FROM platform_accounts WHERE id=$1 FOR UPDATE", common, accountLock);
        command.Parameters.AddWithValue(account);
        Require(await command.ExecuteScalarAsync() is long generation && generation == 0, "ACCOUNT_NOT_NEW");
        await using var admission = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM platform_leases WHERE account_id=$1) OR EXISTS(SELECT 1 FROM platform_snapshots WHERE account_id=$1)", common, accountLock);
        admission.Parameters.AddWithValue(account);
        Require(!(bool)(await admission.ExecuteScalarAsync())!, "ACCOUNT_ALREADY_USED");
        Require(await store.LoadAsync(server, account, token) == null, "CHARACTER_EXISTS");
    }
    foreach (var name in names) Require(await store.ReadEntityAsync(server, Entity(name, server), token) == null, "DOCUMENT_EXISTS");
    await using (var empty = new NpgsqlCommand("SELECT count(*) FROM devgame_world.characters WHERE server_id=$1", world))
    {
        empty.Parameters.AddWithValue(server);
        Require((long)(await empty.ExecuteScalarAsync())! == 0, "WORLD_NOT_NEW");
    }
    var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    var defaults = Defaults(server, accounts[0], now);
    var progress = (S3ProgressState)defaults[4];
    var characters = new List<ExpeditionState>();
    var baselineStates = new List<byte[]>();
    var declarations = new List<object>();
    for (int i = 0; i < rows.Count; i++)
    {
        float Coordinate(string name, float limit)
        {
            float value = (float)rows[i][name]!;
            Require(float.IsFinite(value) && Math.Abs(value) <= limit, "POPULATION_POSITION");
            return value;
        }
        string kind = (string)rows[i]["kind"]!;
        Require(kind is "society-ready" or "economy-basic", "POPULATION_KIND");
        float x = Coordinate("x", 100000), y = Coordinate("y", 10000), z = Coordinate("z", 100000);
        if (sustainSupplies)
        {
            var center = sustainPoses![i]["center"]!;
            Require(Math.Abs(x - (float)center["x"]!) < .00001f && Math.Abs(y - (float)center["y"]!) < .00001f && Math.Abs(z - (float)center["z"]!) < .00001f
                && Math.Abs(x) <= 7.50001f && Math.Abs(z) <= 3.00001f && y >= -.06001f && y <= .44001f
                && Math.Abs(x / 1.5f - MathF.Round(x / 1.5f)) < .00001f && Math.Abs(z / 1.5f - MathF.Round(z / 1.5f)) < .00001f, "SUPPLIES_VALIDATED_LOAD_POSITION");
        }
        var prepared = Initial(accounts[i], kind, x, y, z, sustainSupplies);
        var baseline = prepared.Baseline;
        var state = prepared.Character;
        var cp = prepared.Progress;
        progress.Characters.Add(accounts[i], cp);
        if (calendar) CalendarFixture.SetSyntheticOpeningBalance(state, i);
        state.Validate();
        characters.Add(state);
        baselineStates.Add(baseline);
        declarations.Add(new { ordinal = i, account_id = accounts[i], kind, world_owner = i == 0,
            placement = (string)rows[i]["placement"]!, initial_sha256 = Hash(baseline), seeded_sha256 = Hash(state.Encode()),
            synthetic_money = state.Money, synthetic_skills = kind == "society-ready",
            synthetic_completed_intro_chain = kind == "society-ready", synthetic_played_seconds = cp.PlayedSeconds,
            sustain_supplies = sustainSupplies, synthetic_supplies_not_earned = sustainSupplies,
            snapshot = Snapshot(state) });
    }
    object calendarDeclaration = null;
    if (calendar)
    {
        calendarDeclaration = CalendarFixture.Prepare(server, now, defaults, characters);
        // Декларация содержит окончательные initial bytes после synthetic prehistory.
        declarations = characters.Select((state, i) => (object)new {
            ordinal = i, account_id = accounts[i], kind = (string)rows[i]["kind"], world_owner = i == 0,
            placement = (string)rows[i]["placement"], initial_sha256 = Hash(baselineStates[i]), seeded_sha256 = Hash(state.Encode()),
            synthetic_money = state.Money, synthetic_skills = i < 8, synthetic_completed_intro_chain = i < 8,
            synthetic_played_seconds = progress.Characters[accounts[i]].PlayedSeconds,
            synthetic_calendar_prehistory = true, snapshot = Snapshot(state)
        }).ToList();
    }
    for (int i = 0; i < names.Length; i++) Decode(names[i], Bytes(defaults[i]), server);
    var operation = Guid.NewGuid();
    var receipt = Bytes(new { purpose = Purpose, synthetic_initial_state = true, gameplay_progress_claimed = false,
        initial_profile = initialProfile, calendar = calendarDeclaration,
        sustain_supplies = sustainSupplies, synthetic_world_document_baseline = true, seeded_documents = names,
        run_id = runText, server_id = server, account_ids = accounts, declarations });
    var transaction = new WorldTransaction(server, accounts[0], operation,
        characters.Select(c => new CharacterWrite(c.CharacterId, 0, ExpeditionState.Format, c.Encode())),
        names.Select((name, i) => new EntityWrite(Entity(name, server), "s3-" + name, 0, 1, Bytes(defaults[i]))), receipt);
    var committed = await store.CommitWorldAsync(transaction, token);
    Require(!committed.Replayed && committed.Characters.Count == 50 && committed.Entities.Count == 7
        && committed.Characters.All(c => c.Version == 1) && committed.Entities.All(e => e.Version == 1), "SEED_COMMIT");
    foreach (var character in characters)
    {
        var saved = await store.LoadAsync(server, character.CharacterId, token);
        Require(saved != null && saved.Version == 1 && saved.FormatVersion == ExpeditionState.Format
            && saved.State.SequenceEqual(character.Encode()), "SEED_READBACK");
    }
    foreach (var name in names)
    {
        var saved = await store.ReadEntityAsync(server, Entity(name, server), token);
        Require(saved != null && saved.Version == 1 && saved.Kind == "s3-" + name && saved.FormatVersion == 1, "DOCUMENT_READBACK");
        Decode(name, saved.Payload, server);
    }
    await accountLock.CommitAsync();
    Console.WriteLine(JsonConvert.SerializeObject(Envelope(new { operation_id = operation, accounts = 50,
        cluster = 30, ordinary_accounts = 49, explicit_owner_account = accounts[0], seeded_documents = names,
        initial_profile = initialProfile, calendar = calendarDeclaration,
        sustain_supplies = sustainSupplies, synthetic_world_document_baseline = true,
        expected_version = 0, committed_version = 1, declarations }), Formatting.Indented));
}
catch (QaFailure error) { Console.Error.WriteLine("S3_QA_" + error.Code); Environment.ExitCode = 1; }
catch (Exception error)
{
    if (args.FirstOrDefault() == "self-check-calendar") Console.Error.WriteLine(error);
    else Console.Error.WriteLine("S3_QA_FIXTURE_FAILED");
    Environment.ExitCode = 1;
}

static string Env(string key) => Environment.GetEnvironmentVariable(key) ?? throw new QaFailure("ISOLATION");
static void Require(bool value, string code) { if (!value) throw new QaFailure(code); }
static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static byte[] Bytes(object value) => Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(value));
static (ExpeditionState Character, S3CharacterProgress Progress, byte[] Baseline) Initial(Guid account, string kind, float x, float y, float z, bool sustainSupplies = false)
{
    // Только новые QA initial states: реальные заработанные ресурсы никогда не меняются.
    var state = ExpeditionState.Create(account, x, y, z);
    var baseline = state.Encode();
    state.Money = kind == "society-ready" ? 100000 : 10000;
    state.AddS2(S1ItemTemplate.Cloth, Guid.NewGuid(), 6, "qa-synthetic");
    state.AddS2(S1ItemTemplate.Metal, Guid.NewGuid(), 6, "qa-synthetic");
    var cp = new S3CharacterProgress { CharacterId = account };
    if (kind == "society-ready")
    {
        state.Skills.GeneralXp = 100000;
        foreach (var skill in Enum.GetValues<S3Skill>().Where(s => s != S3Skill.None)) state.SetSkillXp(skill, 80000);
        cp.PlayedSeconds = 86400;
        cp.CompletedQuestIds.AddRange(new[] { "zastava-supply", "zastava-workshop" });
        cp.Reputation.Add(new S3Reputation { NpcId = S3ProgressRules.RegistrarNpcId, Value = 200 });
        cp.Reputation.Add(new S3Reputation { NpcId = S3ProgressRules.TraderNpcId, Value = 100 });
    }
    if (sustainSupplies)
    {
        // Настоящий public inventory proposal выдаёт чистый предмет с переданным UID.
        // Starter Food/Water сохраняются; доводим общие запасы ровно до20/8.
        while (state.Items.Where(item => item.Template == S1ItemTemplate.Food).Sum(item => item.Quantity) < 20)
            state = S2Rules.ProposeGatherNutrition(state, S1ItemTemplate.Food, Guid.NewGuid(), 1, false);
        while (state.Items.Count(item => item.Template == S1ItemTemplate.Water) < 8)
            state = S2Rules.ProposeGatherNutrition(state, S1ItemTemplate.Water, Guid.NewGuid(), 1, false);
        foreach (var item in state.Items.Where(item => item.Template is S1ItemTemplate.Food or S1ItemTemplate.Water))
            item.Origin = "qa-synthetic";
        ValidateSupplies(state);
    }
    state.Validate();
    return (state, cp, baseline);
}
static void ValidateSupplies(ExpeditionState state)
{
    state.Validate();
    var foods = state.Items.Where(item => item.Template == S1ItemTemplate.Food).ToArray();
    var water = state.Items.Where(item => item.Template == S1ItemTemplate.Water).ToArray();
    Require(foods.Length == 20 && foods.All(item => item.Quantity == 1 && !item.Contaminated
            && item.WaterMl == 0 && item.Origin == "qa-synthetic"), "SUPPLIES_FOOD");
    Require(water.Length == 8 && water.All(item => item.Quantity == 1 && !item.Contaminated
            && item.WaterMl == 1000 && item.Origin == "qa-synthetic")
            && water.Select(item => item.Id).Distinct().Count() == 8, "SUPPLIES_WATER");
    Require(state.Items.Select(item => item.Id).Distinct().Count() == state.Items.Count
            && state.WeightGrams <= state.CarryLimitGrams, "SUPPLIES_UID_OR_WEIGHT");
}
static object[] Defaults(Guid server, Guid owner, long now)
{
    var economy = S3Economy.Create(server.ToString("D"), now);
    S3Economy.AddTrader(economy, S1InventoryCatalog.DeterministicId(server, "s3-main-trader"), "Торговец заставы", now);
    S3Economy.AddTrader(economy, S1InventoryCatalog.DeterministicId(server, "s3-backup-trader"), "Торговец запасного лагеря", now);
    return new object[] { economy, S3Auction.Create(server.ToString("D")), S3SocietyRules.CreateState(server),
        S3StorageRules.CreateState(server), new S3ProgressState { ServerId = server },
        S3Administration.Create(server, owner), S3SpawnRules.CreateState(server) };
}
static object Decode(string name, byte[] bytes, Guid server)
{
    T Read<T>() => JsonConvert.DeserializeObject<T>(Encoding.UTF8.GetString(bytes)) ?? throw new QaFailure("DOCUMENT_DECODE");
    switch (name)
    {
        case "economy": var economy = Read<S3EconomyState>(); Require(economy.ServerId == server.ToString("D"), "DOCUMENT_WORLD"); economy.Validate(); return economy;
        case "auction": var auction = Read<S3AuctionState>(); Require(auction.ServerId == server.ToString("D"), "DOCUMENT_WORLD"); auction.Validate(); return auction;
        case "society": var society = Read<S3SocietyState>(); Require(society.ServerId == server, "DOCUMENT_WORLD"); S3SocietyRules.Validate(society); return society;
        case "storage": var storage = Read<S3StorageState>(); Require(storage.ServerId == server, "DOCUMENT_WORLD"); S3StorageRules.Validate(storage); return storage;
        case "progress": var progress = Read<S3ProgressState>(); Require(progress.ServerId == server, "DOCUMENT_WORLD"); S3ProgressRules.ValidateForPersistence(progress); return progress;
        case "administration": var admin = Read<S3AdministrationState>(); Require(admin.ServerId == server && admin.Values != null && admin.Roles != null && admin.RecentAudit != null, "DOCUMENT_WORLD"); return admin;
        case "spawn": var spawn = Read<S3SpawnState>(); Require(spawn.ServerId == server, "DOCUMENT_WORLD"); S3SpawnRules.Validate(spawn, S3SpawnRules.CreateDefaultSettings(server)); return spawn;
        default: throw new QaFailure("DOCUMENT_NAME");
    }
}
static object Snapshot(ExpeditionState s) => new {
    character_id = s.CharacterId, body_id = s.BodyId, public_id = s.PublicCharacterId,
    position = new { x = s.X, y = s.Y, z = s.Z }, money = s.Money, health = s.Health,
    life = s.Vitals.Life.ToString(), hunger = s.Vitals.Hunger, thirst = s.Vitals.Thirst,
    blood_ml = s.Vitals.BloodMl, sleeping = s.Vitals.Sleeping, fatigue = s.Vitals.Fatigue,
    ammunition = s.Ammunition, water_ml = s.Items.Sum(i => i.WaterMl), weight_grams = s.WeightGrams,
    carry_limit_grams = s.CarryLimitGrams, combat_until_unix_seconds = s.CombatUntilUnixSeconds,
    general_xp = s.Skills.GeneralXp, skills = Enum.GetValues<S3Skill>().Where(k => k != S3Skill.None).ToDictionary(k => k.ToString(), s.GetSkillXp),
    items = s.Items.OrderBy(i => i.Id).Select(i => new { uid = i.Id, template = i.Template.ToString(), quantity = i.Quantity,
        slot = i.Slot.ToString(), parent_uid = i.ParentId, water_ml = i.WaterMl, h = i.H, m = i.M,
        bolt = i.BoltState, chamber = i.ChamberState,
        charge_seconds = i.ChargeSeconds, contaminated = i.Contaminated, origin = i.Origin }).ToArray()
};
static async Task<NpgsqlConnection> Open(string connectionString, string kind, string runText, Guid run, Guid server)
{
    var options = new NpgsqlConnectionStringBuilder(connectionString);
    string expected = "s3qa_" + runText + "_" + kind;
    Require(options.Database == expected && options.Username == expected && options.Host == "127.0.0.1"
        && options.Port == 55432 && !string.IsNullOrEmpty(options.Password), "ISOLATION");
    var connection = new NpgsqlConnection(connectionString);
    try
    {
        await connection.OpenAsync();
        await using var marker = new NpgsqlCommand("SELECT purpose,run_id,server_id,database_kind,current_database(),current_user FROM devgame_s3_qa.isolation WHERE singleton=true", connection);
        await using var reader = await marker.ExecuteReaderAsync();
        Require(await reader.ReadAsync() && reader.GetString(0) == "devgame-s3-qa-v1" && reader.GetGuid(1) == run
            && reader.GetGuid(2) == server && reader.GetString(3) == kind && reader.GetString(4) == expected
            && reader.GetString(5) == expected && !await reader.ReadAsync(), "ISOLATION");
        return connection;
    }
    catch { await connection.DisposeAsync(); throw; }
}
sealed class QaFailure(string code) : Exception { public string Code { get; } = code; }
