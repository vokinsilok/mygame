using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DevGame.Launcher;

internal sealed class AdmissionException(string code, bool unknown = false, bool retryable = false) : Exception(code)
{
    public string Code { get; } = code;
    public bool Unknown { get; } = unknown;
    public bool Retryable { get; } = retryable;
}

// Объекты с секретами намеренно не record: автоматически созданный ToString не должен печатать bearer/JWS.
internal sealed class AdmissionGrant(string token, long expiresAt)
{
    internal string Token { get; } = token;
    internal long ExpiresAt { get; } = expiresAt;
}
internal sealed record LaunchState(string Type, int SchemaVersion, Guid LaunchId, Guid CharacterId,
    string State, long ExpiresAt, long DeploymentGeneration, string RuntimeReleaseId, string ProfileLockRevision);
internal sealed record AdmissionTuple(string ServerId, Guid LaunchId, long DeploymentGeneration,
    string ProfileLockRevision, string RuntimeReleaseId);
internal sealed class AdmissionOperation
{
    internal Guid OperationId { get; } = Guid.NewGuid();
    internal AdmissionTuple Tuple { get; }
    private readonly byte[] bytes;
    internal ReadOnlyMemory<byte> Bytes => bytes;
    internal AdmissionOperation(AdmissionTuple tuple)
    {
        Tuple = tuple;
        bytes = JsonSerializer.SerializeToUtf8Bytes(new { operation_id = OperationId, server_id = tuple.ServerId,
            launch_id = tuple.LaunchId, deployment_generation = tuple.DeploymentGeneration,
            profile_lock_revision = tuple.ProfileLockRevision, runtime_release_id = tuple.RuntimeReleaseId });
    }
}

internal static class AdmissionWire
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 16
    };
    internal static bool Scope(string value) => Regex.IsMatch(value, "\\A[A-Za-z0-9][A-Za-z0-9._:-]{0,127}\\z");
    internal static bool Uuid(string value) => Regex.IsMatch(value, "\\A[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}\\z");
    internal static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    internal static JsonDocument Parse(byte[] bytes)
    {
        // Стандартный JSON parser не заменяет проверку недопустимых UTF-8 последовательностей.
        _ = new UTF8Encoding(false, true).GetString(bytes);
        var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        try { Check(doc.RootElement); return doc; } catch { doc.Dispose(); throw; }
    }
    private static void Check(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in element.EnumerateObject())
            {
                if (!names.Add(p.Name)) throw new JsonException();
                Check(p.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array) foreach (var item in element.EnumerateArray()) Check(item);
    }
    internal static void ValidateLaunch(LaunchState state, Guid character, Guid? launch)
    {
        if (state.Type != "launch_state" || state.SchemaVersion != 1 || !Uuid(state.LaunchId.ToString("D")) ||
            state.CharacterId != character || (launch is not null && state.LaunchId != launch) ||
            state.State is not ("queued" or "ready" or "consumed" or "expired" or "closed") ||
            state.DeploymentGeneration is < 1 or > 9007199254740991 || !Scope(state.RuntimeReleaseId) ||
            !Scope(state.ProfileLockRevision) || state.ExpiresAt is < 1 or > 253402300799)
            throw new AdmissionException("LAUNCH_RESPONSE_INVALID", true);
    }
    internal static void ValidateUuidFields(JsonElement root, params string[] names)
    {
        foreach (var name in names) if (!Uuid(root.GetProperty(name).GetString()!)) throw new JsonException();
    }
}

internal sealed class AdmissionClient : IDisposable
{
    private readonly HttpClient http;
    internal AdmissionClient(ServerProfile endpoint)
    {
        endpoint.Validate();
        var handler = endpoint.CreateHandler();
        handler.MaxResponseHeadersLength = 16;
        http = new(handler) { BaseAddress = new Uri(endpoint.BaseUrl), Timeout = Timeout.InfiniteTimeSpan };
    }
    internal async Task<LaunchState> CreateLaunchAsync(string credential, Guid character, CancellationToken token)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { type = "launch_request", schema_version = 1, character_id = character });
        using var doc = await SendAsync(HttpMethod.Post, "player/v1/launches", credential, bytes, false, token);
        return ReadLaunch(doc, character, null);
    }
    internal async Task<LaunchState> ReadLaunchAsync(string credential, Guid character, Guid launch, CancellationToken token)
    {
        using var doc = await SendAsync(HttpMethod.Get, "player/v1/launches/" + launch.ToString("D"), credential, null, false, token);
        return ReadLaunch(doc, character, launch);
    }
    private static LaunchState ReadLaunch(JsonDocument doc, Guid character, Guid? launch)
    {
        try
        {
            AdmissionWire.ValidateUuidFields(doc.RootElement, "launch_id", "character_id");
            var state = doc.RootElement.Deserialize<LaunchState>(AdmissionWire.Json) ?? throw new JsonException();
            AdmissionWire.ValidateLaunch(state, character, launch);
            return state;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException)
        { throw new AdmissionException("LAUNCH_RESPONSE_INVALID", true); }
    }
    internal async Task<AdmissionGrant> IssueAsync(string access, AdmissionOperation operation, string environment,
        Guid account, Guid session, long launchDeadline, CancellationToken token)
    {
        using var doc = await SendAsync(HttpMethod.Post, "registry/v1/admission-grants", access, operation.Bytes, true, token);
        try
        {
            var receipt = doc.RootElement.Deserialize<GrantReceipt>(AdmissionWire.Json) ?? throw new JsonException();
            AdmissionToken.Validate(receipt.Token, receipt.ExpiresAt, operation.Tuple, environment, account, session, launchDeadline);
            return new AdmissionGrant(receipt.Token, Math.Min(receipt.ExpiresAt, launchDeadline));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or DecoderFallbackException)
        { throw new AdmissionException("ADMISSION_RESPONSE_INVALID", true); }
    }
    private async Task<JsonDocument> SendAsync(HttpMethod method, string path, string credential, ReadOnlyMemory<byte>? body,
        bool platform, CancellationToken cancellation)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(22));
        bool sent = false;
        try
        {
            cancellation.ThrowIfCancellationRequested();
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
            if (body is not null) { request.Content = new ReadOnlyMemoryContent(body.Value); request.Content.Headers.ContentType = new("application/json"); }
            sent = true;
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (response.Headers.CacheControl?.NoStore != true || response.Content.Headers.ContentType?.MediaType != "application/json" ||
                response.Content.Headers.ContentType.CharSet is not (null or "utf-8" or "UTF-8")) throw new JsonException();
            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
            using var data = new MemoryStream();
            var buffer = new byte[4096];
            int read;
            while ((read = await stream.ReadAsync(buffer, deadline.Token)) != 0)
            {
                if (data.Length + read > 16384) throw new JsonException();
                data.Write(buffer, 0, read);
            }
            var doc = AdmissionWire.Parse(data.ToArray());
            if ((int)response.StatusCode == 200) return doc;
            using (doc)
            {
                if ((int)response.StatusCode is not (400 or 401 or 403 or 404 or 409 or 410 or 429 or 503)) throw new JsonException();
                ErrorDetail error;
                if (platform) error = doc.RootElement.Deserialize<PlatformError>(AdmissionWire.Json)?.Error ?? throw new JsonException();
                else
                {
                    var gameplay = doc.RootElement.Deserialize<PlayerError>(AdmissionWire.Json) ?? throw new JsonException();
                    if (gameplay.Type != "admission_error" || gameplay.SchemaVersion != 1) throw new JsonException();
                    error = new(gameplay.Code, gameplay.CorrelationId, gameplay.Retryable, gameplay.Outcome);
                }
                if (!Regex.IsMatch(error.Code, "\\A[A-Z0-9_]{1,80}\\z") || !AdmissionWire.Uuid(error.CorrelationId) ||
                    error.Outcome is not ("rejected" or "unknown" or "pending")) throw new JsonException();
                throw new AdmissionException(error.Code, error.Outcome != "rejected", error.Retryable);
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        { throw new AdmissionException("ADMISSION_TIMEOUT", sent && method != HttpMethod.Get, true); }
        catch (Exception e) when (e is HttpRequestException or IOException)
        { throw new AdmissionException("ADMISSION_UNAVAILABLE", sent && method != HttpMethod.Get, true); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or DecoderFallbackException)
        { throw new AdmissionException("ADMISSION_RESPONSE_INVALID", sent && method != HttpMethod.Get); }
    }
    private sealed record GrantReceipt(string Token, long ExpiresAt);
    private sealed record ErrorDetail(string Code, string CorrelationId, bool Retryable, string Outcome);
    private sealed record PlatformError(ErrorDetail Error);
    private sealed record PlayerError(string Type, int SchemaVersion, string Code, string CorrelationId, bool Retryable, string Outcome);
    public void Dispose() => http.Dispose();
}
