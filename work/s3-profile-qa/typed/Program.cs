using DevGame.S1;
using DevGame.World.Server;
using Newtonsoft.Json;
using Npgsql;
using System.Text.RegularExpressions;

// Только объявленный synthetic actor1, readonly production decoder/store. Нет write API.
try
{
    string Env(string key) => Environment.GetEnvironmentVariable(key) ?? throw new InvalidOperationException();
    void Need(bool value) { if (!value) throw new InvalidOperationException(); }
    string run = Env("DEVGAME_S3_QA_RUN_ID");
    Need(Env("DEVGAME_S3_QA_PURPOSE") == "devgame-s3-qa-v1" && Env("DEVGAME_S3_QA_RUN_NAME") == "t3-r1"
        && Env("DEVGAME_S3_QA_PROFILE_READ_ONLY") == "1" && Regex.IsMatch(run, "^[a-f0-9]{32}$"));
    Guid world = Guid.ParseExact(Env("DEVGAME_S3_QA_SERVER_ID"), "D");
    Guid actor = Guid.ParseExact(Env("DEVGAME_S3_QA_PROFILE_ACTOR"), "D");
    Guid owner = Guid.ParseExact(Env("DEVGAME_WORLD_OWNER_CHARACTER_ID"), "D");
    Need(world != Guid.Empty && world.ToString("D") != "75e6925e-44e7-4786-9a25-6cb21ff6f904"
        && actor != Guid.Empty && actor != owner && Env("DEVGAME_WORLD_ID") == world.ToString("D")
        && Env("DEVGAME_SERVER_ID") == world.ToString("D"));
    var options = new NpgsqlConnectionStringBuilder(Env("DEVGAME_WORLD_DATABASE"));
    Need(options.Host == "127.0.0.1" && options.Port == 55432 && options.Database == "s3qa_" + run + "_world"
        && options.Username == options.Database && !string.IsNullOrEmpty(options.Password));
    options.Pooling = false;
    options.Options = "-c default_transaction_read_only=on -c statement_timeout=15000 -c lock_timeout=2000";
    await using var connection = new NpgsqlConnection(options.ConnectionString);
    await connection.OpenAsync();
    await using (var command = new NpgsqlCommand("SELECT current_setting('default_transaction_read_only'),current_setting('transaction_read_only'),purpose,run_id::text,server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true", connection))
    await using (var reader = await command.ExecuteReaderAsync())
    {
        Need(await reader.ReadAsync() && reader.GetString(0) == "on" && reader.GetString(1) == "on"
            && reader.GetString(2) == "devgame-s3-qa-v1" && Guid.Parse(reader.GetString(3)).ToString("N") == run
            && reader.GetString(4) == world.ToString("D") && reader.GetString(5) == "world");
        Need(!await reader.ReadAsync());
    }
    var store = new PostgreSqlCharacterStore(() => new NpgsqlConnection(options.ConnectionString));
    var saved = await store.LoadAsync(world, actor, CancellationToken.None);
    Need(saved != null);
    var state = ExpeditionState.Decode(saved!.State);
    Need(state.CharacterId == actor && state.SourceFormat == saved.FormatVersion);
    Console.WriteLine(JsonConvert.SerializeObject(new {
        purpose = "devgame-s3-qa-v1", run, world, actor, readonly_verified = true,
        version = saved.Version, format = saved.FormatVersion,
        profile = state.Identity, body = state.BodyId, publicId = state.PublicCharacterId,
        money = state.Money, xp = state.Skills.GeneralXp,
        items = state.Items.OrderBy(i => i.Id).Select(i => new { i.Id, i.Template, i.Quantity, i.ParentId, i.Slot, i.H, i.M,
            i.ChargeSeconds, i.WaterMl, i.BoltState, i.ChamberState, i.Contaminated, i.Origin }).ToArray()
    }));
    return 0;
}
catch { Console.Error.WriteLine("S3_PROFILE_READ_ONLY_REJECTED"); return 1; }
