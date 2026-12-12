using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
namespace DevGame.Launcher;

public sealed partial class GameplayClient : IDisposable
{
    public static JsonSerializerOptions Json { get; } = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private readonly HttpClient http; private readonly ServerProfile profile;
    public GameplayClient(ServerProfile profile) { this.profile = profile; http = new(profile.CreateHandler()) { BaseAddress = new Uri(profile.BaseUrl), Timeout = Timeout.InfiniteTimeSpan }; }
    internal Task<CharacterPlayerSession> ExchangeAsync(string grant, CancellationToken token) => SendAsync<CharacterPlayerSession>("POST", "player/v1/sessions:exchange", null, Serialize(new { type = "identity_exchange_request", schema_version = 1, identity_grant = grant }), false, token);
    internal Task<CharacterPlayerState> RenewAsync(string credential, string grant, CancellationToken token) => SendAsync<CharacterPlayerState>("POST", "player/v1/sessions:renew", credential, Serialize(new { type = "identity_renew_request", schema_version = 1, identity_grant = grant }), false, token);
    internal Task<CharacterList> ListAsync(string credential, CancellationToken token) => SendAsync<CharacterList>("GET", "player/v1/characters?limit=20", credential, null, true, token);
    internal Task<CharacterProfile> ReadAsync(string credential, Guid id, CancellationToken token) => SendAsync<CharacterProfile>("GET", "player/v1/characters/" + id.ToString("D"), credential, null, true, token);
    internal Task<CharacterProfile> MutateAsync(string credential, CharacterMutation mutation, CancellationToken token) => SendAsync<CharacterProfile>(mutation.Method, mutation.Path, credential, mutation.Bytes, true, token);
    internal static byte[] Serialize<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Json);
    private async Task<T> SendAsync<T>(string method, string path, string? credential, byte[]? body, bool retry, CancellationToken token)
    {
        if (body?.Length > 16384) throw new CharacterException("PROFILE_INVALID");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            for (int n = 0; ; n++)
            {
                try
                {
                    using var request = new HttpRequestMessage(new HttpMethod(method), path); if (credential is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
                    if (body is not null) { request.Content = new ByteArrayContent(body); request.Content.Headers.ContentType = new("application/json"); }
                    using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                    if (response.Headers.CacheControl?.NoStore != true) throw new CharacterException("GAMEPLAY_RESPONSE_INVALID", method != "GET");
                    await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token); using var buffer = new MemoryStream(); var chunk = new byte[4096]; int count;
                    while ((count = await stream.ReadAsync(chunk, deadline.Token)) > 0) { if (buffer.Length + count > 65536) throw new CharacterException("GAMEPLAY_RESPONSE_TOO_LARGE"); buffer.Write(chunk, 0, count); }
                    using var doc = JsonDocument.Parse(buffer.ToArray()); RejectDuplicates(doc.RootElement);
                    if (!response.IsSuccessStatusCode)
                    {
                        var e = doc.RootElement.Deserialize<CharacterError>(Json) ?? throw new CharacterException("GAMEPLAY_RESPONSE_INVALID");
                        if (e.Type is not ("admission_error" or "character_profile_error") || e.SchemaVersion != 1 || e.CorrelationId == Guid.Empty || !Regex.IsMatch(e.Code, "^[A-Z0-9_]{1,80}$") || e.Outcome is not ("unknown" or "pending" or "rejected")) throw new CharacterException("GAMEPLAY_RESPONSE_INVALID");
                        if (retry && n == 0 && e.Retryable && e.Outcome is "unknown" or "pending") { await Task.Delay(150, deadline.Token); continue; }
                        throw new CharacterException(e.Code, e.Outcome != "rejected");
                    }
                    var value = doc.RootElement.Deserialize<T>(Json) ?? throw new CharacterException("GAMEPLAY_RESPONSE_INVALID"); Validate(value); return value;
                }
                catch (Exception e) when (e is HttpRequestException or IOException)
                { if (retry && n == 0) { await Task.Delay(100, deadline.Token); continue; } throw new CharacterException("GAMEPLAY_UNAVAILABLE", method != "GET"); }
            }
        }
        catch (CharacterException e) when (method != "GET" && !e.Unknown && (e.Code is "GAMEPLAY_RESPONSE_INVALID" or "GAMEPLAY_RESPONSE_TOO_LARGE")) { throw new CharacterException(e.Code, true); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new CharacterException("GAMEPLAY_TIMEOUT_UNKNOWN", method != "GET"); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { throw new CharacterException("GAMEPLAY_RESPONSE_INVALID", method != "GET"); }
    }
    private void Validate<T>(T value)
    {
        bool State(string env, string server, long until) => env == profile.Environment && server == profile.ServerId && until > DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        bool valid = value switch
        {
            CharacterPlayerSession s => s.Type == "player_session" && s.SchemaVersion == 1 && s.PlayerSessionId != Guid.Empty && State(s.Environment, s.ServerId, s.IdentityValidUntil) && s.GameState is ("NONE" or "PREPARING" or "ACTIVE" or "CLOSING" or "CLOSED") && Regex.IsMatch(s.PlayerCredential, "^[A-Za-z0-9_-]{43}$"),
            CharacterPlayerState s => s.Type == "player_session_state" && s.SchemaVersion == 1 && s.PlayerSessionId != Guid.Empty && State(s.Environment, s.ServerId, s.IdentityValidUntil) && s.GameState is ("NONE" or "PREPARING" or "ACTIVE" or "CLOSING" or "CLOSED"),
            CharacterList l => l.Type == "character_list" && l.SchemaVersion == 1 && l.Characters is not null && l.Characters.Length <= 20 && l.NextCursor is null && l.Characters.All(c => c is not null && c.CharacterId != Guid.Empty && c.DisplayName is not null && c.DisplayName.EnumerateRunes().Count() <= 64),
            CharacterProfile p => p.Type == "character_profile" && p.SchemaVersion == 1 && p.CharacterId != Guid.Empty && Regex.IsMatch(p.RpUid, "^RP-[0-9a-f]{32}$") && p.Revision > 0 && p.Appearance == CharacterAppearance.Male && p.CreatedAt > 0 && p.UpdatedAt >= p.CreatedAt && ValidText(p.GivenName, 32, true, false) && ValidText(p.FamilyName, 32, true, false) && ValidText(p.CallSign, 32, false, false) && ValidText(p.Biography, 1024, false, true),
            _ => false
        }; if (!valid) throw new CharacterException("GAMEPLAY_RESPONSE_INVALID");
    }
    internal static bool ValidText(string? text, int max, bool required, bool multiline)
    { return text is not null && (!required || text.Length > 0) && text.EnumerateRunes().Count() <= max && !text.Any(c => c is '<' or '>' || ((char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) && !(multiline && c == '\n'))); }
    private static void RejectDuplicates(JsonElement e)
    { if (e.ValueKind == JsonValueKind.Object) { var names = new HashSet<string>(); foreach (var p in e.EnumerateObject()) { if (!names.Add(p.Name)) throw new CharacterException("GAMEPLAY_RESPONSE_INVALID"); RejectDuplicates(p.Value); } } else if (e.ValueKind == JsonValueKind.Array) foreach (var p in e.EnumerateArray()) RejectDuplicates(p); }
    public void Dispose() => http.Dispose();
}
