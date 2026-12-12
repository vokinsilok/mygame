using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DevGame.S1;
using DevGame.World.Server;
using Npgsql;

// Это конструктор объявленного синтетического начального состояния нового QA мира.
// Он не принимает произвольный payload, не обновляет персонажа и не создаёт account.
const string Purpose = "devgame-s2-isolated-synthetic-v1";
const string DefaultServer = "75e6925e-44e7-4786-9a25-6cb21ff6f904";
var json = new JsonSerializerOptions { WriteIndented = true };
try
{
    var action = args.FirstOrDefault();
    Require(action is "seed" or "inspect" or "inspect-stock", "ARGUMENTS");
    string Arg(string name)
    {
        int i = Array.IndexOf(args, name);
        Require(i >= 1 && i + 1 < args.Length, "ARGUMENTS");
        return args[i + 1];
    }
    var account = Guid.ParseExact(Arg("--account-id"), "D");
    Require(account != Guid.Empty, "ARGUMENTS");
    var runText = Env("DEVGAME_S2_QA_RUN_ID");
    Require(Regex.IsMatch(runText, "\\A[0-9a-f]{32}\\z"), "ISOLATION");
    var run = Guid.ParseExact(runText, "N");
    var server = Guid.ParseExact(Env("DEVGAME_S2_QA_SERVER_ID"), "D");
    Require(server != Guid.Empty && server.ToString("D") != DefaultServer
        && Env("DEVGAME_S2_QA_PURPOSE") == Purpose
        && Env("DEVGAME_SERVER_ID") == server.ToString("D")
        && Env("DEVGAME_WORLD_ID") == server.ToString("D"), "ISOLATION");
    var worldConnection = Env("DEVGAME_WORLD_DATABASE");
    var commonConnection = Env("DEVGAME_PLATFORM_DB");
    await using var common = await Open(commonConnection, "common", runText, run, server);
    await using var world = await Open(worldConnection, "world", runText, run, server);
    var store = new PostgreSqlCharacterStore(() => new NpgsqlConnection(worldConnection));
    var token = CancellationToken.None;
    if (action == "inspect-stock")
    {
        // Только readonly известного production harvest source3; нет seed/update stock.
        var source = S1InventoryCatalog.DeterministicId(server, "s2-source-3");
        var saved = await store.ReadEntityAsync(server, source, token);
        int count = 5; double elapsed = 0;
        if (saved != null)
        {
            Require(saved.Kind == "harvest" && saved.FormatVersion is 1 or 2, "STOCK_FORMAT");
            using var stream = new MemoryStream(saved.Payload, false);
            using var reader = new BinaryReader(stream);
            count = reader.ReadInt32();
            if (saved.FormatVersion == 2) elapsed = reader.ReadDouble();
            Require(stream.Position == stream.Length && count >= 0 && count <= 5
                && double.IsFinite(elapsed) && elapsed >= 0 && elapsed < 1800, "STOCK_FORMAT");
        }
        Console.WriteLine(JsonSerializer.Serialize(new {
            purpose = Purpose, action, run_id = runText, server_id = server, account_id = account,
            captured_at = DateTimeOffset.UtcNow, source = 3, count, elapsed_working_seconds = elapsed,
            version = saved?.Version ?? 0, implicit_default = saved == null,
            payload_sha256 = saved == null ? null : Hash(saved.Payload), readonly_inspection = true
        }, json));
        return;
    }
    if (action == "inspect")
    {
        await using var owner = new NpgsqlCommand("SELECT count(*) FROM platform_accounts WHERE id=$1", common);
        owner.Parameters.AddWithValue(account);
        Require((long)(await owner.ExecuteScalarAsync())! == 1, "ACCOUNT");
        var saved = await store.LoadAsync(server, account, token);
        Require(saved != null, "CHARACTER_MISSING");
        var state = ExpeditionState.Decode(saved.State);
        Require(state.CharacterId == account && state.SourceFormat == saved.FormatVersion, "CHARACTER_OWNER");
        Console.WriteLine(JsonSerializer.Serialize(new {
            purpose = Purpose, action, run_id = runText, server_id = server, account_id = account,
            captured_at = DateTimeOffset.UtcNow, synthetic_initial_state = true,
            gameplay_progress_claimed = false, version = saved.Version,
            state_sha256 = Hash(saved.State), snapshot = Snapshot(state)
        }, json));
        return;
    }

    var kind = Arg("--kind");
    Require(new[] { "fresh", "thirst-zero", "hunger-thirst-zero", "hunger-thirst-zero-craft", "craft", "aid-patient", "workshop-skilled", "workshop-unskilled",
        "boundary-materials", "boundary-overweight", "boundary-sleeper", "boundary-dirty-water" }.Contains(kind), "ARGUMENTS");
    float Coordinate(string key, float limit)
    {
        float value = float.Parse(Arg(key), CultureInfo.InvariantCulture);
        Require(float.IsFinite(value) && Math.Abs(value) <= limit, "ARGUMENTS");
        return value;
    }
    // Общий row lock не позволяет штатному /sessions/issue обогнать bootstrap fixture.
    await using var accountLock = await common.BeginTransactionAsync();
    await using (var owner = new NpgsqlCommand("SELECT generation FROM platform_accounts WHERE id=$1 FOR UPDATE", common, accountLock))
    {
        owner.Parameters.AddWithValue(account);
        var generation = await owner.ExecuteScalarAsync();
        Require(generation is long value && value == 0, "ACCOUNT_NOT_NEW");
    }
    await using (var admission = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM platform_leases WHERE account_id=$1) OR EXISTS(SELECT 1 FROM platform_snapshots WHERE account_id=$1)", common, accountLock))
    {
        admission.Parameters.AddWithValue(account);
        Require(!(bool)(await admission.ExecuteScalarAsync())!, "ACCOUNT_ALREADY_USED");
    }
    Require(await store.LoadAsync(server, account, token) == null, "CHARACTER_EXISTS");
    var initial = ExpeditionState.Create(account, Coordinate("--x", 100000), Coordinate("--y", 10000), Coordinate("--z", 100000));
    var initialBytes = initial.Encode();
    var fixture = initial;
    float simulatedSeconds = 0;
    var proposals = new List<string> { "ExpeditionState.Create(new QA accountId, explicit initial position)" };
    if (kind is "thirst-zero" or "hunger-thirst-zero" or "hunger-thirst-zero-craft")
    {
        // Каждый шаг — публичный pure proposal <=10с. Ускорение существует только при
        // конструировании нового synthetic fixture и не выдаётся за игровое ожидание.
        while ((fixture.Vitals.Thirst > 0 || kind != "thirst-zero" && fixture.Vitals.Hunger > 0) && simulatedSeconds < 6100)
        {
            fixture = S2Rules.ProposeTick(fixture, 10, new S2Environment { AmbientTemperature = 20 });
            simulatedSeconds += 10;
        }
        Require(fixture.Vitals.Thirst == 0 && (kind == "thirst-zero" || fixture.Vitals.Hunger == 0), "FIXTURE_THRESHOLD");
        // Гарантировать ненулевой естественный HP drift на стороне fixture.
        fixture = S2Rules.ProposeTick(fixture, 1, new S2Environment { AmbientTemperature = 20 });
        simulatedSeconds++;
        Require(fixture.Vitals.Life == S2LifeState.Conscious && fixture.Health < initial.Health, "FIXTURE_LIFE");
        proposals.Add("S2Rules.ProposeTick; neutral ambient20C; normal load; synthetic elapsed only");
        Require(Conserved(initial, fixture), "FIXTURE_CONSERVATION");
    }
    if (kind is "craft" or "hunger-thirst-zero-craft")
    {
        fixture = S2Rules.ProposeGather(fixture, S1ItemTemplate.Cloth, Guid.NewGuid(), 4);
        proposals.Add("S2Rules.ProposeGather(Cloth4): declared synthetic initial materials, not gameplay harvest");
        Require(fixture.Money == initial.Money && fixture.Items.Where(i => i.Template != S1ItemTemplate.Cloth).Select(ItemKey).SequenceEqual(initial.Items.Select(ItemKey)), "FIXTURE_CONSERVATION");
    }
    else if (kind == "aid-patient")
    {
        fixture = S2Rules.ProposeDamage(fixture, S2BodyPart.Chest, 20, 1);
        proposals.Add("S2Rules.ProposeDamage(Chest20, bleeding1): declared synthetic initial injury");
        Require(Conserved(initial, fixture), "FIXTURE_CONSERVATION");
    }
    else if (kind is "workshop-skilled" or "workshop-unskilled")
    {
        fixture = S2Rules.ProposeGather(fixture, S1ItemTemplate.Cloth, Guid.NewGuid(), 6);
        fixture = S2Rules.ProposeGather(fixture, S1ItemTemplate.Metal, Guid.NewGuid(), 6);
        fixture = S2Rules.ProposeGather(fixture, S1ItemTemplate.RepairKit, Guid.NewGuid(), 1);
        fixture = S2Rules.ProposeGather(fixture, S1ItemTemplate.RepairKit, Guid.NewGuid(), 1);
        // Явно разрешённое начальное состояние НОВОЙ test fixture; это не награда,
        // не игровой износ, не SQL payload и никогда не применяется к loaded state.
        fixture.AddS2(S1ItemTemplate.ArmorVest, Guid.NewGuid(), 1, "ordinary");
        fixture.Items.Single(i => i.Template == S1ItemTemplate.Rifle).H = 0;
        fixture.Items.Single(i => i.Template == S1ItemTemplate.ArmorVest).H = 10;
        fixture.Skills.RepairXp = fixture.Skills.CraftingXp = kind == "workshop-skilled" ? 80000 : 0;
        proposals.Add("DECLARED_NEW_TEST_INITIAL_STATE: Cloth6, Metal6, two distinct RepairKit UIDs, ArmorVest H10/M100, starter Rifle H0/M100, Money500");
        proposals.Add(kind == "workshop-skilled" ? "DECLARED_NEW_TEST_INITIAL_STATE: RepairXp80000/CraftingXp80000 (skill40); not earned gameplay XP" : "DECLARED_NEW_TEST_INITIAL_STATE: RepairXp0/CraftingXp0; skill denial fixture");
        Require(fixture.Money == initial.Money && fixture.Ammunition == initial.Ammunition, "FIXTURE_CONSERVATION");
    }
    if (kind == "boundary-materials")
    {
        fixture = S2Rules.ProposeGather(fixture, S1ItemTemplate.Cloth, Guid.NewGuid(), 1);
        proposals.Add("DECLARED_NEW_TEST_INITIAL_STATE: Cloth1, insufficient for ordinary CraftBandage2; no earned progress");
        Require(fixture.Money == initial.Money && fixture.Ammunition == initial.Ammunition
            && initial.Items.All(i => fixture.Items.Any(f => ItemKey(i) == ItemKey(f))), "FIXTURE_CONSERVATION");
    }
    else if (kind == "boundary-overweight")
    {
        while (fixture.WeightGrams <= S1InventoryCatalog.BaseCapacityGrams)
            fixture = S2Rules.ProposeGather(fixture, S1ItemTemplate.Metal, Guid.NewGuid(), 20);
        var backpack = fixture.Items.Single(i => i.Template == S1ItemTemplate.Backpack);
        fixture = S2Rules.ProposeEquip(fixture, backpack.Id, false);
        proposals.Add("DECLARED_NEW_TEST_INITIAL_STATE: public Gather(Metal20 stacks) below equipped capacity, then public unequip Backpack; overweight preserves all UIDs; not gameplay gathering");
        Require(fixture.Overweight && fixture.Money == initial.Money && fixture.Ammunition == initial.Ammunition
            && initial.Items.All(i => fixture.Items.Any(f => f.Id == i.Id)), "FIXTURE_CONSERVATION");
        foreach (var item in initial.Items)
        {
            var expected = item.Copy();
            if (expected.Template == S1ItemTemplate.Backpack) expected.Slot = S1ItemSlot.Storage;
            Require(fixture.Items.Any(f => ItemKey(expected) == ItemKey(f)), "FIXTURE_CONSERVATION");
        }
    }
    else if (kind == "boundary-sleeper")
    {
        for (int i = 0; i < 360; i++) fixture = S2Rules.ProposeTick(fixture, 10, new S2Environment { AmbientTemperature = 20 });
        simulatedSeconds = 3600;
        fixture = S2Rules.ProposeDamage(fixture, S2BodyPart.Chest, 20, 0);
        proposals.Add("DECLARED_NEW_TEST_INITIAL_STATE: pure elapsed3600s/Fatigue60 and Chest20/no bleeding; safe Sleep/WakeOther must not heal injury; no accelerated native time");
        Require(Conserved(initial, fixture) && fixture.Vitals.Life == S2LifeState.Conscious
            && fixture.Vitals.Parts[(int)S2BodyPart.Chest] == 80 && fixture.Vitals.Bleeding.All(b => b == 0)
            && fixture.Vitals.BloodMl == initial.Vitals.BloodMl
            && Enumerable.Range(0, 7).All(i => i == (int)S2BodyPart.Chest || fixture.Vitals.Parts[i] == initial.Vitals.Parts[i]), "FIXTURE_CONSERVATION");
    }
    else if (kind == "boundary-dirty-water")
    {
        fixture = S2Rules.ProposeGatherNutrition(fixture, S1ItemTemplate.Water, Guid.NewGuid(), 1, true);
        proposals.Add("DECLARED_NEW_TEST_INITIAL_STATE: one distinct contaminated Water1000ml UID for ordinary ProcessNutrition; not gathered in game");
        Require(fixture.Money == initial.Money && fixture.Ammunition == initial.Ammunition
            && initial.Items.All(i => fixture.Items.Any(f => ItemKey(i) == ItemKey(f))), "FIXTURE_CONSERVATION");
    }
    fixture.Validate();
    var fixtureBytes = fixture.Encode();
    var operation = Guid.NewGuid();
    var receipt = JsonSerializer.SerializeToUtf8Bytes(new { purpose = Purpose, synthetic_initial_state = true, gameplay_progress = false, run_id = run, server_id = server, account_id = account, kind, base_state_sha256 = Hash(initialBytes), seeded_state_sha256 = Hash(fixtureBytes), simulated_seconds = simulatedSeconds });
    var committed = await store.CommitAsync(new CharacterCommit(server, account, operation, 0, ExpeditionState.Format, fixtureBytes, receipt), token);
    Require(committed.Version == 1 && !committed.Replayed, "SEED_COMMIT");
    var persisted = await store.LoadAsync(server, account, token);
    Require(persisted != null && persisted.Version == 1 && Hash(persisted.State) == Hash(fixtureBytes), "SEED_READBACK");
    await accountLock.CommitAsync();
    Console.WriteLine(JsonSerializer.Serialize(new {
        purpose = Purpose, action, run_id = runText, server_id = server, account_id = account,
        captured_at = DateTimeOffset.UtcNow, kind, synthetic_initial_state = true,
        gameplay_progress_claimed = false, simulated_seconds = simulatedSeconds, proposals,
        operation_id = operation, expected_version = 0, committed_version = committed.Version,
        base_state_sha256 = Hash(initialBytes), seeded_state_sha256 = Hash(fixtureBytes),
        before = Snapshot(initial), after = Snapshot(fixture),
        conservation = new { money_delta = fixture.Money - initial.Money,
            ammunition_delta = fixture.Ammunition - initial.Ammunition,
            water_ml_delta = fixture.Items.Sum(i => i.WaterMl) - initial.Items.Sum(i => i.WaterMl),
            weight_grams_delta = fixture.WeightGrams - initial.WeightGrams,
            preserved_original_uids = initial.Items.All(i => fixture.Items.Any(f => f.Id == i.Id)),
            declared_additions = fixture.Items.Where(i => initial.Items.All(b => b.Id != i.Id)).Select(i => new { uid = i.Id, template = i.Template.ToString(), quantity = i.Quantity }).ToArray() }
    }, json));
}
catch (QaFailure error) { Console.Error.WriteLine("S2_QA_" + error.Code); Environment.ExitCode = 1; }
catch { Console.Error.WriteLine("S2_QA_FIXTURE_FAILED"); Environment.ExitCode = 1; }

static string Env(string key) => Environment.GetEnvironmentVariable(key) ?? throw new QaFailure("ISOLATION");
static void Require(bool value, string code) { if (!value) throw new QaFailure(code); }
static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static string ItemKey(S1InventoryItem i) => $"{i.Id:D}/{i.Template}/{i.Quantity}/{i.Slot}/{i.ParentId:D}/{i.WaterMl}/{i.H:R}/{i.M:R}/{i.ChargeSeconds:R}/{i.Contaminated}/{i.Origin}";
static bool Conserved(ExpeditionState a, ExpeditionState b) => a.Money == b.Money && a.Quest == b.Quest && a.StashTaken == b.StashTaken && a.Items.Select(ItemKey).SequenceEqual(b.Items.Select(ItemKey));
static object Snapshot(ExpeditionState s) => new {
    character_id = s.CharacterId, body_id = s.BodyId, public_id = s.PublicCharacterId,
    position = new { x = s.X, y = s.Y, z = s.Z }, money = s.Money,
    health = s.Health, life = s.Vitals.Life.ToString(), hunger = s.Vitals.Hunger,
    sleeping = s.Vitals.Sleeping, fatigue = s.Vitals.Fatigue, carry_limit_grams = s.CarryLimitGrams,
    thirst = s.Vitals.Thirst, blood_ml = s.Vitals.BloodMl, pain = s.Vitals.Pain,
    shock = s.Vitals.Shock, body_health = s.Vitals.Parts, bleeding = s.Vitals.Bleeding.Select(v => (int)v).ToArray(),
    fractures = s.Vitals.Fractures, stabilized_fractures = s.Vitals.StabilizedFractures,
    diseases = s.Vitals.Diseases.ToString(), ammunition = s.Ammunition, loaded_ammo = s.LoadedAmmo,
    water_ml = s.Items.Sum(i => i.WaterMl), weight_grams = s.WeightGrams, hands_uid = s.HandsId,
    quest = s.Quest, survival_quest = s.SurvivalQuest, stash_taken = s.StashTaken,
    skills = new { general = s.Skills.GeneralXp, medicine = s.Skills.MedicineXp, crafting = s.Skills.CraftingXp, repair = s.Skills.RepairXp },
    craft = s.Craft == null ? null : new { id = s.Craft.Id, ingredient_id = s.Craft.IngredientId, result_id = s.Craft.ResultId },
    items = s.Items.OrderBy(i => i.Id).Select(i => new { uid = i.Id, template = i.Template.ToString(), quantity = i.Quantity, slot = i.Slot.ToString(), parent_uid = i.ParentId, water_ml = i.WaterMl, h = i.H, m = i.M, charge_seconds = i.ChargeSeconds, contaminated = i.Contaminated, origin = i.Origin }).ToArray()
};
static async Task<NpgsqlConnection> Open(string connectionString, string kind, string runText, Guid run, Guid server)
{
    var options = new NpgsqlConnectionStringBuilder(connectionString);
    string expected = "s2qa_" + runText + "_" + kind;
    Require(options.Database == expected && options.Username == expected && options.Host == "127.0.0.1" && options.Port == 55432 && !string.IsNullOrEmpty(options.Password), "ISOLATION");
    var connection = new NpgsqlConnection(connectionString);
    try
    {
        await connection.OpenAsync();
        await using var marker = new NpgsqlCommand("SELECT purpose,run_id,server_id,database_kind,current_database(),current_user FROM devgame_s2_qa.isolation WHERE singleton=true", connection);
        await using var reader = await marker.ExecuteReaderAsync();
        Require(await reader.ReadAsync() && reader.GetString(0) == Purpose && reader.GetGuid(1) == run && reader.GetGuid(2) == server && reader.GetString(3) == kind && reader.GetString(4) == expected && reader.GetString(5) == expected, "ISOLATION");
        Require(!await reader.ReadAsync(), "ISOLATION");
        return connection;
    }
    catch { await connection.DisposeAsync(); throw; }
}
sealed class QaFailure(string code) : Exception { public string Code { get; } = code; }
