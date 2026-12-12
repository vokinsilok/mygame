using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DevGame.S1;
using Npgsql;

// Только SELECT. Domain Validate/Decode используются без production store writer/migrations.
const string Purpose = "devgame-s2-isolated-synthetic-v1";
try
{
    Require(args.Length == 2 && args[0] == "--input", "ARGUMENTS");
    var path = Path.GetFullPath(args[1]);
    Require(Path.IsPathRooted(args[1]) && File.Exists(path) && new FileInfo(path).Length <= 16384
        && File.GetUnixFileMode(path) == (UnixFileMode.UserRead | UnixFileMode.UserWrite)
        && File.GetUnixFileMode(Path.GetDirectoryName(path)!) == (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute), "PRIVATE_INPUT");
    for (var info = new FileInfo(path) as FileSystemInfo; info != null; info = info is FileInfo f ? f.Directory : ((DirectoryInfo)info).Parent)
        Require((info.Attributes & FileAttributes.ReparsePoint) == 0, "PRIVATE_INPUT");
    using var input = JsonDocument.Parse(await File.ReadAllBytesAsync(path));
    var root = input.RootElement;
    var runText = Env("DEVGAME_S2_QA_RUN_ID");
    Require(Regex.IsMatch(runText, "\\A[0-9a-f]{32}\\z"), "ISOLATION");
    var run = Guid.ParseExact(runText, "N");
    var server = Guid.ParseExact(Env("DEVGAME_S2_QA_SERVER_ID"), "D");
    Require(server != Guid.Empty && server.ToString("D") != "75e6925e-44e7-4786-9a25-6cb21ff6f904"
        && Env("DEVGAME_S2_QA_PURPOSE") == Purpose && Env("DEVGAME_SERVER_ID") == server.ToString("D")
        && Env("DEVGAME_WORLD_ID") == server.ToString("D") && root.GetProperty("purpose").GetString() == Purpose
        && root.GetProperty("run_id").GetString() == runText && root.GetProperty("server_id").GetGuid() == server,
        "ISOLATION");
    var accounts = root.GetProperty("accounts").EnumerateArray().Select(a => new Account(
        a.GetProperty("ordinal").GetInt32(), a.GetProperty("account_id").GetGuid(), a.GetProperty("login").GetString()!)).ToArray();
    Require(accounts.Length == 10 && accounts.Select(a => a.Id).Distinct().Count() == 10
        && accounts.Select(a => a.Login).Distinct().Count() == 10
        && accounts.Select(a => a.Ordinal).SequenceEqual(Enumerable.Range(1, 10))
        && accounts.All(a => a.Id != Guid.Empty && Regex.IsMatch(a.Login, "\\As2_[0-9a-f]{20}\\z")), "TEN_ACCOUNTS");
    using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(90));
    var token = budget.Token;
    await using var common = await Open(Env("DEVGAME_PLATFORM_DB"), "common", runText, token);
    await using var world = await Open(Env("DEVGAME_WORLD_DATABASE"), "world", runText, token);
    await using var commonTx = await common.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
    await using var worldTx = await world.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
    await Marker(common, commonTx, "common", runText, run, server, token);
    await Marker(world, worldTx, "world", runText, run, server, token);
    foreach (var account in accounts)
    {
        await using var command = new NpgsqlCommand("SELECT a.login,a.generation,l.server_id,l.state,l.generation FROM platform_accounts a LEFT JOIN platform_leases l ON l.account_id=a.id WHERE a.id=$1", common, commonTx);
        command.Parameters.AddWithValue(account.Id);
        await using var reader = await command.ExecuteReaderAsync(token);
        Require(await reader.ReadAsync(token) && reader.GetString(0) == account.Login && reader.GetInt64(1) == 1
            && !reader.IsDBNull(2) && reader.GetString(2) == server.ToString("D")
            && reader.GetString(3) == "stopped" && reader.GetInt64(4) == 1 && !await reader.ReadAsync(token), "ACCOUNT_LEASE_BINDING");
    }
    var actors = new List<object>();
    var failures = new List<string>();
    var activeUids = new HashSet<Guid>();
    var totals = new Totals();
    foreach (var account in accounts)
    {
        try
        {
            long version; int format; byte[] payload;
            await using (var command = new NpgsqlCommand("SELECT version,format_version,state FROM devgame_world.characters WHERE server_id=$1 AND character_id=$2", world, worldTx))
            {
                command.Parameters.AddWithValue(server); command.Parameters.AddWithValue(account.Id);
                await using var reader = await command.ExecuteReaderAsync(token);
                Need(await reader.ReadAsync(token), "CHARACTER_MISSING");
                version = reader.GetInt64(0); format = reader.GetInt32(1); payload = (byte[])reader.GetValue(2);
                Need(!await reader.ReadAsync(token), "CHARACTER_DUPLICATE");
            }
            Need(format == 4 && ExpeditionState.Format == 4, "FORMAT_NOT_4");
            var state = ExpeditionState.Decode(payload); state.Validate();
            Need(state.CharacterId == account.Id && state.SourceFormat == 4, "CHARACTER_IDENTITY");
            foreach (var item in state.Items) Need(activeUids.Add(item.Id), "CROSS_ACTOR_ACTIVE_UID_DUPLICATE");
            var operations = new List<Operation>();
            await using (var command = new NpgsqlCommand("SELECT operation_id,version,result,world_receipt FROM devgame_world.operations WHERE server_id=$1 AND character_id=$2 ORDER BY version,operation_id LIMIT 5001", world, worldTx))
            {
                command.Parameters.AddWithValue(server); command.Parameters.AddWithValue(account.Id);
                await using var reader = await command.ExecuteReaderAsync(token);
                while (await reader.ReadAsync(token)) operations.Add(new Operation(reader.GetGuid(0), reader.GetInt64(1), (byte[])reader.GetValue(2), reader.IsDBNull(3) ? null : (byte[])reader.GetValue(3)));
            }
            Need(operations.Count <= 5000, "OPERATION_LIMIT");
            var audit = Audit(account.Id, state, version, operations, server);
            totals.Add(audit);
            actors.Add(new { ordinal = account.Ordinal, passed = true, typed_format = format, typed_validate = true,
                version, state_sha256 = Hash(payload), body_id_sha256 = Hash(state.BodyId.ToByteArray()),
                item_uid_set_sha256 = UidHash(state.Items.Select(i => i.Id)),
                active_items = state.Items.Count, health = state.Health, money = state.Money,
                life = state.Vitals.Life.ToString(), bleeding_total = state.Vitals.Bleeding.Sum(b => (int)b),
                active_craft = state.Craft != null,
                ammunition = state.Ammunition, loaded_ammo = state.LoadedAmmo,
                skills = new { general_xp = state.Skills.GeneralXp, crafting_xp = state.Skills.CraftingXp,
                    medicine_xp = state.Skills.MedicineXp, repair_xp = state.Skills.RepairXp },
                bandages = Count(state, S1ItemTemplate.Bandage), cloth = Count(state, S1ItemTemplate.Cloth), metal = Count(state, S1ItemTemplate.Metal),
                food = Count(state, S1ItemTemplate.Food), water_ml = state.Items.Sum(i => i.WaterMl), weight_grams = state.WeightGrams,
                completed_receipts = audit, deterministic_starter_roles_preserved = true,
                random_rifle_detector_baseline_uid_equality_claimed = false });
        }
        catch (AuditFailure error) { failures.Add("ACTOR_" + account.Ordinal + "_" + error.Code); actors.Add(new { ordinal = account.Ordinal, passed = false, failure = error.Code }); }
        catch (InvalidDataException) { failures.Add("ACTOR_" + account.Ordinal + "_DECODE_INVALID"); actors.Add(new { ordinal = account.Ordinal, passed = false, failure = "DECODE_INVALID" }); }
    }
    var stocks = new List<object>();
    foreach (var definition in StockAllowlist(server).Values.Where(s => s.Source is 0 or 1 || totals.StockDependencies.ContainsKey(s.Id)))
    {
        int count = definition.Capacity; double elapsed = 0; long version = 0;
        long requiredVersion = totals.StockDependencies.GetValueOrDefault(definition.Id);
        await using var command = new NpgsqlCommand("SELECT kind,version,format_version,payload,tombstone FROM devgame_world.entities WHERE server_id=$1 AND entity_id=$2", world, worldTx);
        command.Parameters.AddWithValue(server); command.Parameters.AddWithValue(definition.Id);
        await using var reader = await command.ExecuteReaderAsync(token);
        if (await reader.ReadAsync(token))
        {
            Require(reader.GetString(0) == definition.Kind && !reader.GetBoolean(4), "STOCK_KIND");
            version = reader.GetInt64(1); int format = reader.GetInt32(2);
            Require(version > 0 && format is 1 or 2, "STOCK_FORMAT");
            using var stream = new MemoryStream((byte[])reader.GetValue(3), false); using var binary = new BinaryReader(stream);
            count = binary.ReadInt32(); if (format == 2) elapsed = binary.ReadDouble();
            Require(stream.Position == stream.Length && !await reader.ReadAsync(token), "STOCK_FORMAT");
        }
        Require(count >= 0 && count <= definition.Capacity && double.IsFinite(elapsed)
            && elapsed >= 0 && elapsed < S2StockRules.PeriodWorkingSeconds, "STOCK_RANGE");
        Require(version >= requiredVersion, "STOCK_VERSION_BEHIND_RECEIPT_DEPENDENCY");
        stocks.Add(new { source = definition.Source, npc_template = definition.NpcTemplate, kind = definition.Kind,
            capacity = definition.Capacity, count, elapsed_working_seconds = elapsed, version, implicit_default = version == 0,
            required_minimum_version = requiredVersion, receipt_dependency_verified = requiredVersion > 0,
            successful_load_gathers_from_receipts = definition.Source == 0 ? totals.GatherCloth : definition.Source == 1 ? totals.GatherMetal : 0,
            gathers_inferred_from_remaining_stock = false });
    }
    await commonTx.CommitAsync(token); await worldTx.CommitAsync(token);
    Console.WriteLine(JsonSerializer.Serialize(new {
        schema = "devgame-s2-load-readback-v1", purpose = Purpose, profile = "s2.0.2-dev",
        passed = failures.Count == 0 && actors.Count == 10, failures,
        accounts = 10, server_binding_sha256 = Hash(server.ToByteArray()),
        readonly_repeatable_read_both_databases = true, actual_format4_decode_validate = failures.Count == 0,
        receipt_amounts_encoded = false, fixed_catalog_final_balance_verified = failures.Count == 0,
        historical_full_state_replay_claimed = false,
        cross_actor_active_uid_uniqueness = failures.Count == 0,
        active_uid_set_sha256 = UidHash(activeUids), actors, totals, stocks,
        limitations = new[] {
            "Receipt содержит action/UID/target/message, без начального состояния и количества порции. Объёмы и материалы выведены из фиксированного каталога S2 и нового стартового комплекта/шаблона источника, затем сверены с durable state.",
            "В текущем stock возможны прежний QA расход и пополнение; число сборов не выводится из разности лимита и остатка.",
            "Для случайных rifle/detector UID нет исходного снимка: проверены количество/граф/детерминированные BodyId role UID и общая уникальность; равенство исходным случайным UID не заявлено.",
            "Pose-save receipt пуст: полную историю состояния и непрерывность native runtime он не доказывает; последнее проверяет load-metrics." }
    }, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true, PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower }));
    Environment.ExitCode = failures.Count == 0 ? 0 : 1;
}
catch (GateFailure error) { Console.Error.WriteLine("S2_LOAD_READBACK_" + error.Code); Environment.ExitCode = 1; }
catch { Console.Error.WriteLine("S2_LOAD_READBACK_FAILED"); Environment.ExitCode = 1; }

static Totals Audit(Guid actor, ExpeditionState s, long version, List<Operation> operations, Guid server)
{
    Need(s.Vitals.Life == S2LifeState.Conscious && s.Health == 100 && s.Vitals.BloodMl == 5000
        && Enumerable.Range(0, 7).All(i => s.Vitals.Parts[i] == S2Vitals.Maximum((S2BodyPart)i) && s.Vitals.Bleeding[i] == 0)
        && s.Money == 500 && s.Ammunition == 60 && s.LoadedAmmo == 30 && s.Craft == null
        && !s.Vitals.Sleeping && s.Vitals.Fractures == 0 && s.Vitals.Diseases == S2Disease.None, "VITALS_OR_MONEY_AMMO");
    Need(operations.Count == version && operations.Select(o => o.Version).SequenceEqual(Enumerable.Range(1, operations.Count).Select(i => (long)i)), "OPERATION_VERSION_COVERAGE");
    var result = new Totals();
    var allowedStocks = StockAllowlist(server);
    Guid Id(string role) => S1InventoryCatalog.DeterministicId(s.BodyId, role);
    var cloth = new Dictionary<Guid, int>(); var metal = new Dictionary<Guid, int>(); var bandages = new HashSet<Guid>();
    Guid reserve = Guid.Empty, reservedCloth = Guid.Empty; int food = 1, water = 1000;
    var starter = new Dictionary<Guid, (S1ItemTemplate Type, int Quantity, S1ItemSlot Slot, Guid Parent)>();
    Need(s.Items.Count(i => i.Template == S1ItemTemplate.Rifle) == 1
        && s.Items.Count(i => i.Template == S1ItemTemplate.Detector) == 1, "RIFLE_DETECTOR_COUNT");
    var rifle = s.Items.Single(i => i.Template == S1ItemTemplate.Rifle);
    var detector = s.Items.Single(i => i.Template == S1ItemTemplate.Detector);
    void Base(string role, S1ItemTemplate type, int quantity, S1ItemSlot slot, Guid parent = default) => starter.Add(Id(role), (type, quantity, slot, parent));
    Base("magazine-1", S1ItemTemplate.Magazine, 1, S1ItemSlot.Attachment, rifle.Id);
    Base("magazine-2", S1ItemTemplate.Magazine, 1, S1ItemSlot.Storage);
    Base("magazine-ammo-1", S1ItemTemplate.Ammo, 30, S1ItemSlot.Attachment, Id("magazine-1"));
    Base("magazine-ammo-2", S1ItemTemplate.Ammo, 30, S1ItemSlot.Attachment, Id("magazine-2"));
    Base("torso", S1ItemTemplate.Torso, 1, S1ItemSlot.Torso); Base("pants", S1ItemTemplate.Pants, 1, S1ItemSlot.Pants);
    Base("boots", S1ItemTemplate.Boots, 1, S1ItemSlot.Boots); Base("backpack", S1ItemTemplate.Backpack, 1, S1ItemSlot.Backpack);
    Base("knife", S1ItemTemplate.Knife, 1, S1ItemSlot.Sheath); Base("bandages", S1ItemTemplate.Bandage, 2, S1ItemSlot.Storage);
    Base("medkit", S1ItemTemplate.Medkit, 1, S1ItemSlot.Storage); Base("battery", S1ItemTemplate.Battery, 1, S1ItemSlot.Attachment, detector.Id);
    foreach (var op in operations)
    {
        Need(op.Result.Length <= 8192 && (op.World?.Length ?? 0) <= 8192, "RECEIPT_SIZE");
        if (op.Result.Length == 0) { Need(op.World == null, "POSE_RECEIPT_SHAPE"); result.PoseSaves++; continue; }
        var plain = Encoding.UTF8.GetString(op.Result);
        if (plain == "STARTER_ISSUED")
        {
            Need(op.Version == 1 && op.Id == S1InventoryCatalog.DeterministicId(actor, "s2-first-create"), "STARTER_OPERATION");
            World(op, actor, null); result.Starters++; continue;
        }
        if (plain == "S2_STOCK_CLOCK_SAVED") { World(op, actor, null, true, allowedStocks, result.StockDependencies); result.StockClockSaves++; continue; }
        if (plain == "Изготовление отменено; материалы сохранены")
        {
            Need(reserve != Guid.Empty, "CANCEL_WITHOUT_RESERVE"); World(op, actor, null);
            reserve = reservedCloth = Guid.Empty; result.CraftCancelled++; continue;
        }
        using var stream = new MemoryStream(op.Result, false); using var reader = new BinaryReader(stream);
        Need(reader.ReadString() == "S2_INTENT_1", "UNKNOWN_NONEMPTY_RECEIPT");
        int action = reader.ReadInt32(); var uid = new Guid(reader.ReadBytes(16)); ulong target = reader.ReadUInt64();
        int part = reader.ReadInt32(); string message = reader.ReadString();
        Need(stream.Position == stream.Length && part >= 0 && part < 7, "INTENT_FORMAT");
        if (action == 6)
        {
            Need((target == 0 || target == 1) && message == "Материалы собраны; источник уменьшился", "GATHER_NOT_DRIVER_SOURCE");
            long stockVersion = World(op, actor, S1InventoryCatalog.DeterministicId(server, "s2-source-" + target),
                false, allowedStocks, result.StockDependencies);
            var destination = target == 0 ? cloth : metal;
            Need(destination.TryAdd(S1InventoryCatalog.DeterministicId(op.Id, "result"), 2), "GATHER_RESULT_DUPLICATE");
            if (target == 0) { result.GatherCloth++; result.MaxClothStockVersion = Math.Max(result.MaxClothStockVersion, stockVersion); }
            else { result.GatherMetal++; result.MaxMetalStockVersion = Math.Max(result.MaxMetalStockVersion, stockVersion); }
        }
        else if (action == 7)
        {
            World(op, actor, null);
            if (message == "Материалы закреплены; изготовление бинта")
            {
                Need(reserve == Guid.Empty && cloth.GetValueOrDefault(uid) >= 2, "RESERVE_CLOTH_BALANCE");
                reserve = op.Id; reservedCloth = uid; result.CraftReserved++;
            }
            else
            {
                Need(message == "Бинт изготовлен" && reserve != Guid.Empty && uid == reservedCloth
                    && op.Id == S1InventoryCatalog.DeterministicId(reserve, "complete"), "CRAFT_COMPLETION_BINDING");
                cloth[uid] -= 2; Need(cloth[uid] >= 0, "CLOTH_NEGATIVE");
                Need(bandages.Add(S1InventoryCatalog.DeterministicId(reserve, "result")), "CRAFT_RESULT_DUPLICATE");
                reserve = reservedCloth = Guid.Empty; result.CraftCompleted++;
            }
        }
        else if (action == 0)
        {
            World(op, actor, null); Need(message == "Предмет выбран в руки"
                && (uid == Id("food") && food == 1 || uid == Id("water") && water > 0), "HANDS_NOT_DRIVER_FOOD_WATER"); result.HandsCompleted++;
        }
        else if (action == 1)
        {
            World(op, actor, null);
            if (message == "Порция еды съедена") { Need(uid == Id("food") && food == 1, "FOOD_UID_OR_REPEAT"); food = 0; result.FoodUses++; }
            else { Need(message == "Вода выпита" && uid == Id("water") && water >= 250, "WATER_UID_OR_DOSE"); water -= 250; result.WaterUses++; }
        }
        else if (action == 26) { World(op, actor, null); Need(target == 0, "UNEXPECTED_ARRIVAL_CHOICE"); result.ArrivalChoices++; }
        else throw new AuditFailure("ACTION_OUTSIDE_LOAD_DRIVER");
    }
    Need(result.Starters == 1 && reserve == Guid.Empty && result.CraftReserved == result.CraftCompleted + result.CraftCancelled, "RESERVE_NOT_RESOLVED");
    Need(s.Skills.GeneralXp == result.CraftCompleted * 5 && s.Skills.CraftingXp == result.CraftCompleted * 5
        && s.Skills.MedicineXp == 0 && s.Skills.RepairXp == 0, "CRAFT_XP_BALANCE");
    var expected = new HashSet<Guid>(starter.Keys) { rifle.Id, detector.Id };
    if (food == 1) expected.Add(Id("food")); if (water > 0) expected.Add(Id("water"));
    foreach (var pair in cloth.Where(p => p.Value > 0)) expected.Add(pair.Key);
    foreach (var pair in metal) expected.Add(pair.Key);
    expected.UnionWith(bandages);
    Need(expected.SetEquals(s.Items.Select(i => i.Id)), "FINAL_ITEM_UID_SET");
    foreach (var item in s.Items)
    {
        Need(item.H == 100 && item.M == 100 && !item.Contaminated && item.Origin == "ordinary", "ITEM_CONDITION_OR_ORIGIN");
        if (starter.TryGetValue(item.Id, out var entry))
            Need(item.Template == entry.Type && item.Quantity == entry.Quantity && item.Slot == entry.Slot && item.ParentId == entry.Parent
                && item.WaterMl == 0 && item.ChargeSeconds == (item.Template == S1ItemTemplate.Battery ? 3600 : 0), "STARTER_ROLE_FIELDS");
        else if (item.Id == rifle.Id) Need(item.Quantity == 1 && item.ParentId == Guid.Empty && item.Slot is S1ItemSlot.Hands or S1ItemSlot.Weapon, "RIFLE_FIELDS");
        else if (item.Id == detector.Id) Need(item.Quantity == 1 && item.ParentId == Guid.Empty && item.Slot == S1ItemSlot.Storage, "DETECTOR_FIELDS");
        else if (item.Id == Id("food") || item.Id == Id("water"))
            Need(item.Template == (item.Id == Id("food") ? S1ItemTemplate.Food : S1ItemTemplate.Water) && item.Quantity == 1
                && item.ParentId == Guid.Empty && item.Slot is S1ItemSlot.Hands or S1ItemSlot.Storage
                && item.WaterMl == (item.Template == S1ItemTemplate.Water ? water : 0), "FOOD_WATER_FIELDS");
        else Need(item.ParentId == Guid.Empty && item.Slot == S1ItemSlot.Storage && item.WaterMl == 0 && item.ChargeSeconds == 0
            && (cloth.TryGetValue(item.Id, out var c) && item.Template == S1ItemTemplate.Cloth && item.Quantity == c
                || metal.TryGetValue(item.Id, out var m) && item.Template == S1ItemTemplate.Metal && item.Quantity == m
                || bandages.Contains(item.Id) && item.Template == S1ItemTemplate.Bandage && item.Quantity == 1), "GATHER_CRAFT_ITEM_FIELDS");
    }
    Need(Count(s,S1ItemTemplate.Bandage) == 2 + result.CraftCompleted
        && Count(s,S1ItemTemplate.Cloth) == result.GatherCloth * 2 - result.CraftCompleted * 2
        && Count(s,S1ItemTemplate.Metal) == result.GatherMetal * 2, "TOTAL_MATERIAL_BALANCE");
    result.FinalBandages = Count(s,S1ItemTemplate.Bandage); result.FinalCloth = Count(s,S1ItemTemplate.Cloth);
    result.FinalMetal = Count(s,S1ItemTemplate.Metal); result.FinalFood = food; result.FinalWaterMl = water;
    result.FinalGeneralXp = s.Skills.GeneralXp; result.FinalCraftingXp = s.Skills.CraftingXp;
    result.FinalMoney = s.Money; result.FinalAmmo = s.Ammunition; result.FinalLoadedAmmo = s.LoadedAmmo;
    result.FinalWeightGrams = s.WeightGrams;
    return result;
}

static long World(Operation op, Guid actor, Guid? expectedEntity, bool clock = false,
    IReadOnlyDictionary<Guid, StockDefinition> allowedStocks = null, Dictionary<Guid, long> dependencies = null)
{
    Need(op.World != null, "WORLD_RECEIPT_MISSING");
    using var stream = new MemoryStream(op.World!, false); using var reader = new BinaryReader(stream);
    Need(reader.ReadInt32() == 1 && reader.ReadInt32() == 1 && new Guid(reader.ReadBytes(16)) == actor
        && reader.ReadInt64() == op.Version, "WORLD_RECEIPT_ACTOR_VERSION");
    int count = reader.ReadInt32(); Need(count >= 0 && count <= 2, "WORLD_RECEIPT_ENTITY_COUNT");
    long maximum = 0;
    var distinct = new HashSet<Guid>();
    for (int i = 0; i < count; i++)
    {
        var id = new Guid(reader.ReadBytes(16)); long version = reader.ReadInt64();
        Need(id != Guid.Empty && distinct.Add(id) && version > 0 && (expectedEntity == null || id == expectedEntity), "WORLD_RECEIPT_ENTITY");
        Need(allowedStocks != null && dependencies != null && allowedStocks.ContainsKey(id), "WORLD_RECEIPT_STOCK_NOT_ALLOWLISTED");
        dependencies[id] = Math.Max(dependencies.GetValueOrDefault(id), version);
        maximum = Math.Max(maximum, version);
    }
    Need(stream.Position == stream.Length && (clock ? count > 0 : count == (expectedEntity.HasValue ? 1 : 0)), "WORLD_RECEIPT_SHAPE");
    return maximum;
}
static Dictionary<Guid, StockDefinition> StockAllowlist(Guid server)
{
    var stocks = new Dictionary<Guid, StockDefinition>();
    for (int source = 0; source < 5; source++)
    {
        var id = S1InventoryCatalog.DeterministicId(server, "s2-source-" + source);
        stocks.Add(id, new StockDefinition(id, "harvest", S2StockRules.HarvestCapacity, source, null));
    }
    foreach (var type in Enum.GetValues<S1ItemTemplate>())
    {
        try { if (S2SupplyCatalog.Price(type) <= 0) continue; }
        catch (InvalidOperationException) { continue; }
        var id = S1InventoryCatalog.DeterministicId(server, "s2-trader-" + type);
        stocks.Add(id, new StockDefinition(id, "npc-stock", S2StockRules.NpcTarget, null, type.ToString()));
    }
    return stocks;
}
static async Task<NpgsqlConnection> Open(string connectionString, string kind, string run, CancellationToken token)
{
    var options = new NpgsqlConnectionStringBuilder(connectionString); string expected = "s2qa_" + run + "_" + kind;
    Require(options.Host == "127.0.0.1" && options.Port == 55432 && options.Database == expected
        && options.Username == expected && !string.IsNullOrEmpty(options.Password), "ISOLATION");
    options.Options = "-c default_transaction_read_only=on";
    var connection = new NpgsqlConnection(options.ConnectionString); await connection.OpenAsync(token); return connection;
}
static async Task Marker(NpgsqlConnection connection, NpgsqlTransaction tx, string kind, string runText, Guid run, Guid server, CancellationToken token)
{
    await using var command = new NpgsqlCommand("SELECT purpose,run_id,server_id,database_kind,current_database(),current_user,current_setting('transaction_read_only'),current_setting('transaction_isolation') FROM devgame_s2_qa.isolation WHERE singleton=true", connection, tx);
    await using var reader = await command.ExecuteReaderAsync(token); string expected = "s2qa_" + runText + "_" + kind;
    Require(await reader.ReadAsync(token) && reader.GetString(0) == "devgame-s2-isolated-synthetic-v1"
        && reader.GetGuid(1) == run && reader.GetGuid(2) == server && reader.GetString(3) == kind
        && reader.GetString(4) == expected && reader.GetString(5) == expected
        && reader.GetString(6) == "on" && reader.GetString(7) == "repeatable read" && !await reader.ReadAsync(token), "ISOLATION_TRANSACTION");
}
static int Count(ExpeditionState state, S1ItemTemplate template) => state.Items.Where(i => i.Template == template).Sum(i => i.Quantity);
static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static string UidHash(IEnumerable<Guid> ids) => Hash(Encoding.UTF8.GetBytes(string.Join("\n", ids.Select(i => i.ToString("D")).OrderBy(i => i, StringComparer.Ordinal))));
static string Env(string key) => Environment.GetEnvironmentVariable(key) ?? throw new GateFailure("ISOLATION");
static void Require(bool value, string code) { if (!value) throw new GateFailure(code); }
static void Need(bool value, string code) { if (!value) throw new AuditFailure(code); }
record Account(int Ordinal, Guid Id, string Login);
record Operation(Guid Id, long Version, byte[] Result, byte[] World);
record StockDefinition(Guid Id, string Kind, int Capacity, int? Source, string NpcTemplate);
sealed class GateFailure(string code) : Exception { public string Code { get; } = code; }
sealed class AuditFailure(string code) : Exception { public string Code { get; } = code; }
sealed class Totals
{
    internal readonly Dictionary<Guid, long> StockDependencies = new();
    public long MaxClothStockVersion, MaxMetalStockVersion;
    public int Starters, PoseSaves, StockClockSaves, GatherCloth, GatherMetal, CraftReserved, CraftCompleted, CraftCancelled,
        HandsCompleted, FoodUses, WaterUses, ArrivalChoices, FinalBandages, FinalCloth, FinalMetal, FinalFood, FinalWaterMl,
        FinalGeneralXp, FinalCraftingXp, FinalMoney, FinalAmmo, FinalLoadedAmmo, FinalWeightGrams;
    public void Add(Totals t)
    {
        Starters+=t.Starters;PoseSaves+=t.PoseSaves;StockClockSaves+=t.StockClockSaves;GatherCloth+=t.GatherCloth;GatherMetal+=t.GatherMetal;
        CraftReserved+=t.CraftReserved;CraftCompleted+=t.CraftCompleted;CraftCancelled+=t.CraftCancelled;HandsCompleted+=t.HandsCompleted;
        FoodUses+=t.FoodUses;WaterUses+=t.WaterUses;ArrivalChoices+=t.ArrivalChoices;FinalBandages+=t.FinalBandages;
        FinalCloth+=t.FinalCloth;FinalMetal+=t.FinalMetal;FinalFood+=t.FinalFood;FinalWaterMl+=t.FinalWaterMl;
        FinalGeneralXp+=t.FinalGeneralXp;FinalCraftingXp+=t.FinalCraftingXp;FinalMoney+=t.FinalMoney;FinalAmmo+=t.FinalAmmo;
        FinalLoadedAmmo+=t.FinalLoadedAmmo;FinalWeightGrams+=t.FinalWeightGrams;
        MaxClothStockVersion=Math.Max(MaxClothStockVersion,t.MaxClothStockVersion);
        MaxMetalStockVersion=Math.Max(MaxMetalStockVersion,t.MaxMetalStockVersion);
        foreach(var dependency in t.StockDependencies)
            StockDependencies[dependency.Key]=Math.Max(StockDependencies.GetValueOrDefault(dependency.Key),dependency.Value);
    }
}
