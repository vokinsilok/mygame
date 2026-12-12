using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using DevGame.Compatibility;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "http://127.0.0.1:5080");
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 16_384);
builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(o => o.ThrowOnBadRequest=true);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower);
var database = Environment.GetEnvironmentVariable("DEVGAME_PLATFORM_DB") ?? throw new InvalidOperationException("DEVGAME_PLATFORM_DB required");
var worldId = Environment.GetEnvironmentVariable("DEVGAME_WORLD_ID") ?? "75e6925e-44e7-4786-9a25-6cb21ff6f904";
var serverKey = Environment.GetEnvironmentVariable("DEVGAME_WORLD_KEY") ?? throw new InvalidOperationException("DEVGAME_WORLD_KEY required");
var gameplayProfile = GameplayProfileCompatibility.Find(Environment.GetEnvironmentVariable("DEVGAME_PROFILE_REVISION") ?? "s3.0.0-dev")
    ?? throw new InvalidOperationException("DEVGAME_PROFILE_REVISION unsupported");
if(!Guid.TryParseExact(worldId,"D",out _))throw new InvalidOperationException("DEVGAME_WORLD_ID must be a UUID");
if (Encoding.UTF8.GetByteCount(serverKey) < 32) throw new InvalidOperationException("DEVGAME_WORLD_KEY requires >=32 bytes");
var rateLimits = new CommonRequestRateLimits(Guid.Parse(worldId));
var validatedAccountKey = new object();
await using var source = NpgsqlDataSource.Create(database);
await using (var migration = source.CreateCommand(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "schema.sql")))) await migration.ExecuteNonQueryAsync();
var app = builder.Build();
app.Use(async (context, next) => {
    context.Response.Headers.CacheControl = "no-store";
    try { await next(); }
    catch (BadHttpRequestException e) { context.Response.StatusCode = e.StatusCode; await context.Response.WriteAsJsonAsync(new { error = "INVALID_REQUEST" }); }
    catch (JsonException) { context.Response.StatusCode = 400; await context.Response.WriteAsJsonAsync(new { error = "INVALID_REQUEST" }); }
    catch (ApiError e) { context.Response.StatusCode = e.Status; await context.Response.WriteAsJsonAsync(new { error = e.Code }); }
    catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation) { context.Response.StatusCode = 409; await context.Response.WriteAsJsonAsync(new { error = "ACCOUNT_EXISTS" }); }
    catch (NpgsqlException) { context.Response.StatusCode = 503; await context.Response.WriteAsJsonAsync(new { error = "PLATFORM_UNAVAILABLE" }); }
});
app.UseRouting();
app.Use(async (context, next) => {
    if (context.GetEndpoint()?.Metadata.Contains(CommonRequestRateLimits.ApiScope) is not true) { await next(); return; }
    bool worldRoute = context.Request.Path.StartsWithSegments("/s1/v1/server");
    if (worldRoute && Equal(context.Request.Headers["X-Server-Key"].ToString(),serverKey)) {
        if (!rateLimits.TryTrustedWorld()) throw new ApiError(429,"RATE_LIMITED");
    } else {
        var ip = context.Connection.RemoteIpAddress;
        if (!rateLimits.TryCoarse(ip)) throw new ApiError(429,"RATE_LIMITED");
        if (worldRoute) { if (!rateLimits.TryUntrustedWorld(ip)) throw new ApiError(429,"RATE_LIMITED"); }
        else if (context.GetEndpoint()?.Metadata.Contains(CommonRequestRateLimits.CredentialsScope) is true) {
            if (!rateLimits.TryCredentials(ip)) throw new ApiError(429,"RATE_LIMITED");
        }
    }
    await next();
});
var api = app.MapGroup("/s1/v1").WithMetadata(CommonRequestRateLimits.ApiScope);
api.MapPost("/accounts", async (Credentials r) => {
    var login = Normalize(r.Login);
    if (!System.Text.RegularExpressions.Regex.IsMatch(login, "^[a-z0-9_]{3,32}$") || r.Password is null || r.Password.Length is < 12 or > 128 || r.Email is null || r.Email.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(r.Email, out var address) || address.Address != r.Email) throw new ApiError(400,"INVALID_ACCOUNT");
    var id = Guid.NewGuid();
    await using var c = source.CreateCommand("INSERT INTO platform_accounts(id,login,email,password_hash) VALUES($1,$2,$3,$4)");
    Add(c,id,login,r.Email.Trim().ToLowerInvariant(), Passwords.Hash(r.Password)); await c.ExecuteNonQueryAsync();
    return Results.Created("", new { account_id = id });
}).WithMetadata(CommonRequestRateLimits.CredentialsScope);
api.MapPost("/login", async (Credentials r) => {
    if (r.Password is null || r.Password.Length > 128) throw new ApiError(401,"UNAUTHORIZED");
    await using var c = source.CreateCommand("SELECT id,password_hash FROM platform_accounts WHERE login=$1"); Add(c,Normalize(r.Login));
    await using var reader = await c.ExecuteReaderAsync();
    var found = await reader.ReadAsync();
    var hash = found ? reader.GetString(1) : Passwords.Dummy;
    if (!Passwords.Verify(r.Password, hash) || !found) throw new ApiError(401,"UNAUTHORIZED");
    var accountId = reader.GetGuid(0); await reader.CloseAsync();
    var access = Secret();
    await using var insert = source.CreateCommand("INSERT INTO platform_access VALUES($1,$2,clock_timestamp()+interval '12 hours') RETURNING expires_at"); Add(insert,Digest(access),accountId);
    var expiry = (DateTime)(await insert.ExecuteScalarAsync())!;
    return Results.Ok(new { account_id = accountId, access_token = access, expires_at = expiry });
}).WithMetadata(CommonRequestRateLimits.CredentialsScope);
api.MapPost("/logout", async (HttpContext h) => {
    await Account(h);
    await using var c = source.CreateCommand("DELETE FROM platform_access WHERE token_hash=$1"); Add(c,Digest(Bearer(h))); await c.ExecuteNonQueryAsync(); return Results.NoContent();
});
api.MapPost("/server/heartbeat",async (HttpContext h,WorldHeartbeat request) => {
    if(request.ServerId!=worldId || !Equal(h.Request.Headers["X-Server-Key"].ToString(),serverKey))throw new ApiError(401,"UNAUTHORIZED");
    if(request.Capacity<1 || request.Capacity>gameplayProfile.MaximumReportedCapacity || request.Online<0 || request.Online>request.Capacity)throw new ApiError(400,"HEARTBEAT_INVALID");
    if(request.ProfileVersion!=gameplayProfile.Revision || request.ProtocolVersion!=GameplayProfileCompatibility.Protocol)throw new ApiError(409,"PROFILE_INCOMPATIBLE");
    await using var c=source.CreateCommand("WITH stamp AS (SELECT clock_timestamp() AS at) INSERT INTO platform_world_heartbeats(server_id,online,capacity,profile_version,protocol_version,received_at,expires_at) SELECT $1,$2,$3,$4,$5,at,at+interval '15 seconds' FROM stamp ON CONFLICT(server_id) DO UPDATE SET online=excluded.online,capacity=excluded.capacity,profile_version=excluded.profile_version,protocol_version=excluded.protocol_version,received_at=excluded.received_at,expires_at=excluded.expires_at RETURNING received_at,expires_at");
    Add(c,worldId,request.Online,request.Capacity,request.ProfileVersion,request.ProtocolVersion);
    await using var reader=await c.ExecuteReaderAsync();await reader.ReadAsync();
    return Results.Ok(new {server_id=worldId,received_at=reader.GetDateTime(0),expires_at=reader.GetDateTime(1)});
});
api.MapGet("/catalog", async (HttpContext h) => {
    await Account(h);
    var available=false;var availability="unknown";int? online=null;var capacity=gameplayProfile.MaximumReportedCapacity;
    await using var c=source.CreateCommand("SELECT online,capacity,profile_version,protocol_version,expires_at>clock_timestamp() FROM platform_world_heartbeats WHERE server_id=$1");Add(c,worldId);
    await using var reader=await c.ExecuteReaderAsync();
    if(await reader.ReadAsync()) {
        available=reader.GetBoolean(4) && reader.GetString(2)==gameplayProfile.Revision && reader.GetString(3)==GameplayProfileCompatibility.Protocol;
        availability=available?"online":"offline";
        if(available && reader.GetInt32(1)>=1 && reader.GetInt32(1)<=gameplayProfile.MaximumReportedCapacity && reader.GetInt32(0)>=0 && reader.GetInt32(0)<=reader.GetInt32(1)) {online=reader.GetInt32(0);capacity=reader.GetInt32(1);}
    }
    return Results.Ok(new { servers = new[] { new { server_id=worldId, name=gameplayProfile.DisplayName, theme="stalker", host=Environment.GetEnvironmentVariable("DEVGAME_WORLD_HOST") ?? "127.0.0.1", port=int.Parse(Environment.GetEnvironmentVariable("DEVGAME_WORLD_PORT") ?? "7777"), protocol_version=GameplayProfileCompatibility.Protocol, profile_version=gameplayProfile.Revision, available, availability_status=availability, online, capacity } } });
});
api.MapGet("/sessions/current", async (HttpContext h) => {
    var id = await Account(h); await using var c = source.CreateCommand(Lease.Select + " WHERE account_id=$1"); Add(c,id); var lease = await ReadLease(c); return lease is null ? Results.NoContent() : Results.Ok(lease);
});
api.MapPost("/sessions/issue", async (HttpContext h, Issue r) => {
    var id = await Account(h);
    if (r.ServerId != worldId) throw new ApiError(404,"SERVER_UNKNOWN");
    await using var conn = await source.OpenConnectionAsync(); await using var tx = await conn.BeginTransactionAsync();
    await Lock(conn,id);
    await using var previous = new NpgsqlCommand("SELECT 1 FROM platform_leases WHERE account_id=$1 AND state<>'stopped' AND expires_at>clock_timestamp()",conn); Add(previous,id);
    if (await previous.ExecuteScalarAsync() is not null) throw new ApiError(409,"SESSION_ACTIVE");
    await using var generation = new NpgsqlCommand("UPDATE platform_accounts SET generation=generation+1 WHERE id=$1 RETURNING generation",conn); Add(generation,id);
    var number = (long)(await generation.ExecuteScalarAsync())!; var ticket=Secret(); var session=Guid.NewGuid();
    await using var issue = new NpgsqlCommand("INSERT INTO platform_leases VALUES($1,$2,$3,$4,$5,clock_timestamp()+interval '30 seconds','active') ON CONFLICT(account_id) DO UPDATE SET server_id=excluded.server_id,session_id=excluded.session_id,generation=excluded.generation,token_hash=excluded.token_hash,expires_at=excluded.expires_at,state='active' RETURNING account_id,server_id,session_id,generation,expires_at,state",conn);
    Add(issue,id,r.ServerId,session,number,Digest(ticket)); var lease = (await ReadLease(issue))!; await tx.CommitAsync();
    return Results.Ok(new { lease.AccountId, lease.ServerId, lease.SessionId, lease.Generation, lease.ExpiresAt, lease.State, ticket });
});
api.MapPost("/sessions/revoke", async (HttpContext h, Revoke r) => {
    var id=await Account(h); await using var conn=await source.OpenConnectionAsync(); await using var tx=await conn.BeginTransactionAsync(); await Lock(conn,id);
    await using var c=new NpgsqlCommand("UPDATE platform_leases SET state=CASE WHEN state='active' THEN 'revoking' ELSE state END WHERE account_id=$1 AND session_id=$2 AND generation=$3 RETURNING account_id,server_id,session_id,generation,expires_at,state",conn); Add(c,id,r.SessionId,r.Generation);
    var lease=await ReadLease(c) ?? throw new ApiError(409,"SESSION_MISMATCH"); await tx.CommitAsync(); return Results.Ok(lease);
});
foreach (var action in new[] { "validate", "renew", "stopped" }) {
    api.MapPost("/server/"+action, async (HttpContext h, ServerRequest r) => {
        if (r.ServerId != worldId || !Equal(h.Request.Headers["X-Server-Key"].ToString(),serverKey) || string.IsNullOrEmpty(r.Ticket)) throw new ApiError(401,"UNAUTHORIZED");
        await using var conn=await source.OpenConnectionAsync(); await using var tx=await conn.BeginTransactionAsync(); await Lock(conn,r.AccountId);
        var sql = action switch {
            "validate" => Lease.Select + " WHERE account_id=$1 AND server_id=$2 AND session_id=$3 AND generation=$4 AND token_hash=$5 AND state='active' AND expires_at>clock_timestamp()",
            "renew" => "UPDATE platform_leases SET expires_at=clock_timestamp()+interval '30 seconds' WHERE account_id=$1 AND server_id=$2 AND session_id=$3 AND generation=$4 AND token_hash=$5 AND state='active' AND expires_at>clock_timestamp() RETURNING account_id,server_id,session_id,generation,expires_at,state",
            _ => "UPDATE platform_leases SET state='stopped',expires_at=LEAST(expires_at,clock_timestamp()) WHERE account_id=$1 AND server_id=$2 AND session_id=$3 AND generation=$4 AND token_hash=$5 RETURNING account_id,server_id,session_id,generation,expires_at,state"
        };
        await using var c=new NpgsqlCommand(sql,conn); Add(c,r.AccountId,r.ServerId,r.SessionId,r.Generation,Digest(r.Ticket));
        var lease=await ReadLease(c) ?? throw new ApiError(401,"UNAUTHORIZED"); await tx.CommitAsync(); return Results.Ok(lease);
    });
}
api.MapPost("/server/snapshots", async (HttpContext h, CharacterSnapshot request) => {
    if(request.ServerId!=worldId || !Equal(h.Request.Headers["X-Server-Key"].ToString(),serverKey)) throw new ApiError(401,"UNAUTHORIZED");
    var view=request.View;
    if(request.AccountId==Guid.Empty || request.CharacterId==Guid.Empty || request.Revision<=0 || request.CapturedAt==default || request.CapturedAt> DateTimeOffset.UtcNow.AddMinutes(5) || view is null || !double.IsFinite(view.Health) || view.Health<0 || view.Health>100 || view.Money<0 || view.Ammunition<0 || view.Quest is null || view.Quest.Length>128 || view.RifleId==Guid.Empty || view.DetectorId==Guid.Empty || view.ArtifactId==Guid.Empty || !SnapshotJson.ValidS2(view)) throw new ApiError(400,"SNAPSHOT_INVALID");
    var snapshot=request with {CapturedAt=request.CapturedAt.ToUniversalTime()};
    var json=JsonSerializer.Serialize(snapshot,SnapshotJson.Options);
    await using var conn=await source.OpenConnectionAsync(); await using var tx=await conn.BeginTransactionAsync(); await Lock(conn,snapshot.AccountId);
    await using(var prior=new NpgsqlCommand("SELECT revision,payload=$3::jsonb FROM platform_snapshots WHERE server_id=$1 AND account_id=$2",conn)) {
        Add(prior,snapshot.ServerId,snapshot.AccountId,json);
        await using var reader=await prior.ExecuteReaderAsync();
        if(await reader.ReadAsync()) {
            var revision=reader.GetInt64(0);
            if(snapshot.Revision<revision)throw new ApiError(409,"SNAPSHOT_STALE");
            if(snapshot.Revision==revision) {
                if(!reader.GetBoolean(1))throw new ApiError(409,"SNAPSHOT_CONFLICT");
                await reader.CloseAsync();await tx.CommitAsync();return Results.Ok(snapshot);
            }
        }
    }
    await using var write=new NpgsqlCommand("INSERT INTO platform_snapshots(server_id,account_id,character_id,revision,captured_at,payload) VALUES($1,$2,$3,$4,$5,$6::jsonb) ON CONFLICT(server_id,account_id) DO UPDATE SET character_id=excluded.character_id,revision=excluded.revision,captured_at=excluded.captured_at,payload=excluded.payload",conn);
    Add(write,snapshot.ServerId,snapshot.AccountId,snapshot.CharacterId,snapshot.Revision,snapshot.CapturedAt.UtcDateTime,json);await write.ExecuteNonQueryAsync();await tx.CommitAsync();return Results.Ok(snapshot);
});
api.MapGet("/snapshots", async (HttpContext h) => {
    var id=await Account(h);
    await using var c=source.CreateCommand("SELECT payload::text FROM platform_snapshots WHERE account_id=$1 ORDER BY server_id");Add(c,id);
    var snapshots=new List<JsonElement>();await using var reader=await c.ExecuteReaderAsync();
    while(await reader.ReadAsync()) {using var document=JsonDocument.Parse(reader.GetString(0));snapshots.Add(document.RootElement.Clone());}
    return Results.Ok(new {snapshots});
});
S1ReleaseEndpoints.Map(app);
await app.RunAsync();

async Task<Guid> Account(HttpContext h) {
    if (h.Items.TryGetValue(validatedAccountKey,out var cached) && cached is Guid existing) return existing;
    await using var c=source.CreateCommand("SELECT account_id FROM platform_access WHERE token_hash=$1 AND expires_at>clock_timestamp()"); Add(c,Digest(Bearer(h)));
    if (await c.ExecuteScalarAsync() is not Guid id) throw new ApiError(401,"UNAUTHORIZED");
    if (!rateLimits.TryAccount(id)) throw new ApiError(429,"RATE_LIMITED");
    h.Items[validatedAccountKey]=id;
    return id;
}
static string Bearer(HttpContext h) { var value=h.Request.Headers.Authorization.ToString(); return value.StartsWith("Bearer ",StringComparison.Ordinal) && value.Length is > 7 and < 256 ? value[7..] : throw new ApiError(401,"UNAUTHORIZED"); }
static string Normalize(string? value) => value?.Trim().ToLowerInvariant() ?? "";
static string Secret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
static bool Equal(string a,string b) => CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(a)),SHA256.HashData(Encoding.UTF8.GetBytes(b)));
static void Add(NpgsqlCommand c,params object[] values) { foreach(var value in values) c.Parameters.Add(new NpgsqlParameter { Value=value }); }
static async Task Lock(NpgsqlConnection conn,Guid id) { await using var c=new NpgsqlCommand("SELECT id FROM platform_accounts WHERE id=$1 FOR UPDATE",conn); Add(c,id); if(await c.ExecuteScalarAsync() is null) throw new ApiError(401,"UNAUTHORIZED"); }
static async Task<Lease?> ReadLease(NpgsqlCommand c) { await using var r=await c.ExecuteReaderAsync(); return await r.ReadAsync() ? new(r.GetGuid(0),r.GetString(1),r.GetGuid(2),r.GetInt64(3),r.GetDateTime(4),r.GetString(5)) : null; }
record Credentials(string? Login,string? Password,string? Email);
record Issue(string ServerId);
record Revoke(Guid SessionId,long Generation);
record ServerRequest(string ServerId,Guid AccountId,Guid SessionId,long Generation,string Ticket);
record Lease(Guid AccountId,string ServerId,Guid SessionId,long Generation,DateTime ExpiresAt,string State) { public const string Select="SELECT account_id,server_id,session_id,generation,expires_at,state FROM platform_leases"; }
sealed class ApiError(int status,string code) : Exception { public int Status { get; }=status; public string Code { get; }=code; }
static class Passwords {
    const int Iterations=600_000;
    public static readonly string Dummy=Hash("invalid-password-dummy");
    public static string Hash(string password) { var salt=RandomNumberGenerator.GetBytes(16); return $"pbkdf2-sha256${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(password,salt,Iterations,HashAlgorithmName.SHA256,32))}"; }
    public static bool Verify(string password,string encoded) { var p=encoded.Split('$'); return p.Length==4 && p[0]=="pbkdf2-sha256" && int.TryParse(p[1],out var rounds) && rounds==Iterations && CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(p[3]),Rfc2898DeriveBytes.Pbkdf2(password,Convert.FromBase64String(p[2]),rounds,HashAlgorithmName.SHA256,32)); }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
record CharacterSnapshot([property:JsonRequired] string ServerId,[property:JsonRequired] Guid AccountId,[property:JsonRequired] Guid CharacterId,[property:JsonRequired] long Revision,[property:JsonRequired] DateTimeOffset CapturedAt,[property:JsonRequired] CharacterSnapshotView? View);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
record CharacterSnapshotView([property:JsonRequired] double Health,[property:JsonRequired] long Money,[property:JsonRequired] int Ammunition,[property:JsonRequired] string? Quest,[property:JsonRequired] Guid? RifleId,[property:JsonRequired] Guid? DetectorId,[property:JsonRequired] Guid? ArtifactId,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] int? ViewVersion=null,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? LifeState=null,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] double? Hunger=null,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] double? Thirst=null,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] double? Stamina=null,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] double? BloodMl=null,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? EquippedHandsTemplate=null,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] double? CarriedWeightKg=null,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] int? Level=null,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] bool? StashTaken=null);
static class SnapshotJson {
    public static readonly JsonSerializerOptions Options=new() {PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower};
    static bool Percent(double? value)=>value is double v && double.IsFinite(v) && v>=0 && v<=100;
    static bool Stamina(double? value)=>value is double v && double.IsFinite(v) && v>=0 && v<=125;
    public static bool ValidS2(CharacterSnapshotView v) {
        if(v.ViewVersion is null) return v.LifeState is null && v.Hunger is null && v.Thirst is null && v.Stamina is null && v.BloodMl is null && v.EquippedHandsTemplate is null && v.CarriedWeightKg is null && v.Level is null && v.StashTaken is null;
        return v.ViewVersion==2 && v.LifeState is "conscious" or "unconscious" or "dead" && Percent(v.Hunger) && Percent(v.Thirst) && Stamina(v.Stamina) && v.BloodMl is double blood && double.IsFinite(blood) && blood>=0 && blood<=5000 && v.EquippedHandsTemplate is not null && System.Text.RegularExpressions.Regex.IsMatch(v.EquippedHandsTemplate,"\\A[A-Za-z][A-Za-z0-9_.-]{0,63}\\z") && v.CarriedWeightKg is double weight && double.IsFinite(weight) && weight>=0 && weight<=10000 && v.Level is >=1 and <=50 && v.StashTaken is not null;
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
record WorldHeartbeat([property:JsonRequired] string ServerId,[property:JsonRequired] int Online,[property:JsonRequired] int Capacity,[property:JsonRequired] string ProfileVersion,[property:JsonRequired] string ProtocolVersion);
