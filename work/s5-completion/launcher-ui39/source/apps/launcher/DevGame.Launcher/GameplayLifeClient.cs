using System.Net.Http.Headers;
using System.Text.Json;
namespace DevGame.Launcher;

public sealed partial class GameplayClient
{
    internal async Task<PlayerLifeState> LifeStatusAsync(string credential, Guid character, CancellationToken token)
    {
        var value = await SendLifeAsync<PlayerLifeState>(credential, character, "life:status", Serialize(new LifeStatusRequest("character_life_status", 1, new(profile.Environment, profile.ServerId))), token);
        LifeWire.Validate(value, character); return value;
    }
    internal async Task<PlayerLifeResult> LifeRespawnAsync(string credential, Guid character, Guid operation, byte[] bytes, CancellationToken token)
    {
        var value = await SendLifeAsync<PlayerLifeResult>(credential, character, "life:respawn", bytes, token);
        LifeWire.Validate(value, operation); return value;
    }
    internal async Task<PlayerLifeObserved> LifeObserveAsync(string credential, Guid character, Guid operation, CancellationToken token)
    {
        var value = await SendLifeAsync<PlayerLifeObserved>(credential, character, "life/operations:observe", Serialize(new LifeObserveRequest("character_life_observe", 1, new(profile.Environment, profile.ServerId), operation)), token);
        LifeWire.Validate(value, operation); return value;
    }
    private static void ValidateLifeShape(JsonElement root)
    {
        var type = root.GetProperty("type").GetString();
        if (type == "character_life_result")
        {
            var pending = root.GetProperty("phase").GetString() == "PENDING";
            var expected = pending ? 8 : 6;
            if (root.EnumerateObject().Count() != expected || (!pending && (root.TryGetProperty("reason", out _) || root.TryGetProperty("retry_after_seconds", out _)))) LifeWire.Invalid();
        }
        else if (type == "character_life_observed" && root.TryGetProperty("result", out var result) && result.ValueKind != JsonValueKind.Null)
            ValidateLifeShape(result);
    }
    private async Task<T> SendLifeAsync<T>(string credential, Guid character, string suffix, byte[] bytes, CancellationToken token)
    {
        if (bytes.Length > 16384 || character == Guid.Empty) throw new CharacterException("LIFE_REQUEST_INVALID");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "player/v1/characters/" + character.ToString("D") + "/" + suffix);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
            request.Content = new ByteArrayContent(bytes); request.Content.Headers.ContentType = new("application/json");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (response.Headers.CacheControl?.NoStore != true || response.Content.Headers.ContentType?.MediaType != "application/json") LifeWire.Invalid();
            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
            using var buffer = new MemoryStream(); var chunk = new byte[4096]; int count;
            while ((count = await stream.ReadAsync(chunk, deadline.Token)) > 0)
            { if (buffer.Length + count > 65536) LifeWire.Invalid(); buffer.Write(chunk, 0, count); }
            using var document = JsonDocument.Parse(buffer.ToArray()); RejectDuplicates(document.RootElement);
            if (!response.IsSuccessStatusCode)
            {
                var error = document.RootElement.Deserialize<LifeError>(Json) ?? throw new CharacterException("LIFE_RESPONSE_INVALID", true);
                if (error.Type != "life_cycle_error" || error.SchemaVersion != 1 || !System.Text.RegularExpressions.Regex.IsMatch(error.Code, "^[A-Z][A-Z0-9_]{0,63}$") || error.Outcome is not ("unknown" or "rejected") || (error.Outcome == "unknown" && error.Code != "SERVICE_UNAVAILABLE")) LifeWire.Invalid();
                throw new CharacterException(error.Code, error.Outcome == "unknown");
            }
            ValidateLifeShape(document.RootElement);
            return document.RootElement.Deserialize<T>(Json) ?? throw new CharacterException("LIFE_RESPONSE_INVALID", true);
        }
        catch (CharacterException e) when (e.Code == "GAMEPLAY_RESPONSE_INVALID") { throw new CharacterException("LIFE_RESPONSE_INVALID", true); }
        catch (Exception e) when (e is HttpRequestException or IOException) { throw new CharacterException("LIFE_UNAVAILABLE", true); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new CharacterException("LIFE_TIMEOUT_UNKNOWN", true); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or NullReferenceException or ArgumentException or KeyNotFoundException) { throw new CharacterException("LIFE_RESPONSE_INVALID", true); }
    }
}
