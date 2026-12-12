using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevGame.Launcher;

public sealed record LoginAttempt(Guid AttemptId, string Proof, string State, string AuthorizationUrl, DateTimeOffset ExpiresAt);
public sealed record PlatformSession(Guid AccountId, Guid SessionId, DateTimeOffset ExpiresAt, string Access, DateTimeOffset AccessExpiresAt, string Refresh);
public sealed record PlatformIdentityGrant(string Token,long ExpiresAt);
public sealed record LogoutReceipt(Guid SessionId, string CutoffAt);
public sealed class PlatformClient : IDisposable
{
    private readonly HttpClient http;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
        Converters = { new UnixSecondsConverter() }
    };
    public PlatformClient(LauncherConfiguration configuration)
    {
        configuration.Validate();
        http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(3), MaxConnectionsPerServer = 2,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2) }) { BaseAddress = configuration.Platform,
            Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 65536 };
    }
    public Task<LoginAttempt> BeginAsync(Guid operation, int port, string challenge, string provider, CancellationToken token) =>
        PostAsync<LoginAttempt>("v1/auth/login-attempts", new { operation_id = operation, provider_id = provider, callback_port = port, code_challenge = challenge }, null, null, token);
    public Task<PlatformSession> CompleteAsync(Guid operation, LoginAttempt attempt, CallbackResult callback, string verifier, CancellationToken token) =>
        PostAsync<PlatformSession>($"v1/auth/login-attempts/{attempt.AttemptId:D}/complete", new { operation_id = operation, code = callback.Code, state = callback.State, code_verifier = verifier, iss = callback.Issuer }, attempt.Proof, null, token);
    public async Task CancelAsync(LoginAttempt attempt, CancellationToken token) =>
        await PostAsync<CancelReceipt>($"v1/auth/login-attempts/{attempt.AttemptId:D}/cancel", new { operation_id = Guid.NewGuid() }, attempt.Proof, null, token);
    public Task<PlatformSession> RefreshAsync(string refresh, CancellationToken token) =>
        PostAsync<PlatformSession>("v1/auth/refresh", new { operation_id = Guid.NewGuid(), refresh }, null, null, token);
    public Task<LogoutReceipt> LogoutAsync(Guid operation, string refresh, CancellationToken token) =>
        PostAsync<LogoutReceipt>("v1/auth/logout", new { operation_id = operation }, null, refresh, token);

    internal Task<PlatformIdentityGrant> IdentityGrantAsync(string access,string serverId,CancellationToken token)=>
        PostAsync<PlatformIdentityGrant>("v1/auth/identity-grants",new{operation_id=Guid.NewGuid(),server_id=serverId},null,access,token);
    private async Task<T> PostAsync<T>(string path, object payload, string? proof, string? access, CancellationToken token)
    {
        // Повтор использует те же bytes и UUID в пределах короткого backend receipt.
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Json);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(18));
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new ByteArrayContent(bytes) };
                    request.Content.Headers.ContentType = new("application/json");
                    if (proof is not null) request.Headers.Add("X-Login-Proof", proof);
                    if (access is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
                    using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                    if (response.Headers.CacheControl?.NoStore != true) throw new LoginException("PLATFORM_RESPONSE_INVALID");
                    await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
                    using var data = new MemoryStream();
                    var buffer = new byte[4096];
                    int count;
                    while ((count = await stream.ReadAsync(buffer, deadline.Token)) != 0)
                    {
                        if (data.Length + count > 65536) throw new LoginException("PLATFORM_RESPONSE_TOO_LARGE");
                        data.Write(buffer, 0, count);
                    }
                    using var doc = JsonDocument.Parse(data.ToArray());
                    RejectDuplicates(doc.RootElement);
                    if (!response.IsSuccessStatusCode)
                    {
                        var error = doc.RootElement.Deserialize<ErrorResponse>(Json)?.Error ?? throw new LoginException("PLATFORM_RESPONSE_INVALID");
                        if (error.Code is null || error.Code.Length is < 1 or > 80 || !error.Code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_') || error.CorrelationId == Guid.Empty || error.Outcome is not ("unknown" or "pending" or "rejected"))
                            throw new LoginException("PLATFORM_RESPONSE_INVALID");
                        if (attempt == 0 && error.Retryable && error.Outcome is "unknown" or "pending")
                        { await Task.Delay(300, deadline.Token); continue; }
                        throw new LoginException(error.Code);
                    }
                    var receipt = doc.RootElement.Deserialize<T>(Json) ?? throw new LoginException("PLATFORM_RESPONSE_INVALID");
                    ValidateReceipt(receipt);
                    return receipt;
                }
                catch (Exception e) when (attempt == 0 && e is HttpRequestException or IOException) { await Task.Delay(250, deadline.Token); }
                catch (Exception e) when (e is HttpRequestException or IOException) { throw new LoginException("PLATFORM_UNAVAILABLE"); }
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new LoginException("PLATFORM_TIMEOUT_UNKNOWN"); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException) { throw new LoginException("PLATFORM_RESPONSE_INVALID"); }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes); }
    }
    private sealed record CancelReceipt(bool Cancelled);
    private sealed record ErrorResponse(ErrorDetail Error);
    private sealed record ErrorDetail(string Code, Guid CorrelationId, bool Retryable, string Outcome);
    public static void ValidateReceipt<T>(T receipt)
    {
        bool Token(string? value, string prefix) => value is not null && System.Text.RegularExpressions.Regex.IsMatch(value, "^" + prefix + "\\.[A-Za-z0-9_-]{43}$");
        var valid = receipt switch
        {
            LoginAttempt a => a.AttemptId != Guid.Empty && a.Proof is not null && a.State is not null && a.AuthorizationUrl is not null && a.Proof.Length == 43 && a.State.Length == 43 && Uri.TryCreate(a.AuthorizationUrl, UriKind.Absolute, out _) && a.ExpiresAt > DateTimeOffset.UtcNow,
            PlatformSession p => p.AccountId != Guid.Empty && p.SessionId != Guid.Empty && Token(p.Access, "pa1") && Token(p.Refresh, "pr1") && p.ExpiresAt > DateTimeOffset.UtcNow && p.AccessExpiresAt > DateTimeOffset.UtcNow && p.AccessExpiresAt <= p.ExpiresAt,
            LogoutReceipt l => l.SessionId != Guid.Empty && l.CutoffAt is not null && DateTimeOffset.TryParse(l.CutoffAt, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _) && System.Text.RegularExpressions.Regex.IsMatch(l.CutoffAt, "(Z|[+-][0-9]{2}:[0-9]{2})$"),
            PlatformIdentityGrant g => g.Token is not null && g.Token.Length is > 10 and <= 16384 && g.Token.Count(c=>c=='.')==2 && g.ExpiresAt>DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            CancelReceipt c => c.Cancelled,
            _ => false
        };
        if (!valid) throw new LoginException("PLATFORM_RESPONSE_INVALID");
    }
    private static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in element.EnumerateObject())
            { if (!names.Add(p.Name)) throw new LoginException("PLATFORM_RESPONSE_INVALID"); RejectDuplicates(p.Value); }
        }
        else if (element.ValueKind == JsonValueKind.Array) foreach (var p in element.EnumerateArray()) RejectDuplicates(p);
    }
    public void Dispose() => http.Dispose();
}

public sealed class UnixSecondsConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt64(out var value)) throw new JsonException();
        try { return DateTimeOffset.FromUnixTimeSeconds(value); } catch (ArgumentOutOfRangeException) { throw new JsonException(); }
    }
    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) => writer.WriteNumberValue(value.ToUnixTimeSeconds());
}
