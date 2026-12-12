using System.Text.Json;
using System.Text.RegularExpressions;

namespace DevGame.Launcher;

internal static class CatalogSchema
{
    private const long MaxInteger = 9007199254740991;
    private const string Uuid = "^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$";
    internal static CatalogException Invalid() => new("CATALOG_RESPONSE_INVALID");
    internal static bool Matches(string value, string pattern) => Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    private static JsonElement Object(JsonElement element, params string[] keys)
    {
        if (element.ValueKind != JsonValueKind.Object) throw Invalid();
        var names = element.EnumerateObject().Select(p => p.Name).ToArray();
        if (names.Length != keys.Length || names.Except(keys, StringComparer.Ordinal).Any()) throw Invalid();
        return element;
    }
    internal static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in element.EnumerateObject()) { if (!names.Add(p.Name)) throw Invalid(); RejectDuplicates(p.Value); }
        }
        else if (element.ValueKind == JsonValueKind.Array) foreach (var item in element.EnumerateArray()) RejectDuplicates(item);
        else if (element.ValueKind == JsonValueKind.Number && (!element.TryGetInt64(out var n) || Math.Abs((double)n) > MaxInteger)) throw Invalid();
    }
    private static JsonElement Get(JsonElement e, string key) => e.GetProperty(key);
    private static string Text(JsonElement e, string key, int min, int max, string? pattern = null)
    {
        var value = Get(e, key).GetString() ?? throw Invalid();
        var size = value.EnumerateRunes().Count();
        if (size < min || size > max || (pattern is not null && !Matches(value, pattern))) throw Invalid();
        return value;
    }
    private static string Enum(JsonElement e, string key, params string[] values)
    { var value = Text(e, key, 1, 100); if (!values.Contains(value, StringComparer.Ordinal)) throw Invalid(); return value; }
    private static long Number(JsonElement e, string key, long min = 0, long max = MaxInteger)
    { if (!Get(e, key).TryGetInt64(out var value) || value < min || value > max) throw Invalid(); return value; }
    private static long? NullableNumber(JsonElement e, string key) => Get(e, key).ValueKind == JsonValueKind.Null ? null : Number(e, key);
    private static bool Bool(JsonElement e, string key) => Get(e, key).GetBoolean();
    private static CatalogRelease? Release(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Null) return null;
        Object(e, "deployment_generation", "profile_lock_revision", "profile_lock_digest", "runtime_release_id", "runtime_release_digest");
        return new(Number(e, "deployment_generation", 1), Text(e, "profile_lock_revision", 1, 128, "^[A-Za-z0-9][A-Za-z0-9._-]*$"), Text(e, "profile_lock_digest", 71, 71, "^sha256:[0-9a-f]{64}$"), Text(e, "runtime_release_id", 1, 128, "^[A-Za-z0-9][A-Za-z0-9._-]*$"), Text(e, "runtime_release_digest", 71, 71, "^sha256:[0-9a-f]{64}$"));
    }
    private static CatalogMeasurement Measurement(JsonElement e, bool capacity, CatalogStatus status)
    {
        if (!Bool(e, "known"))
        { Object(e, "known", "reason"); return new(false, null, null, null, null, Enum(e, "reason", "not_reported", "stale", "clock_untrusted", "recovery_required")); }
        Object(e, "known", "value", "source", "observed_at", "expires_at");
        var result = new CatalogMeasurement(true, Number(e, "value", 0, 1000000), capacity ? Enum(e, "source", "runtime_aggregate", "approved_capacity") : Enum(e, "source", "runtime_aggregate"), Number(e, "observed_at"), Number(e, "expires_at"), null);
        if (!status.Fresh || result.ExpiresAt > status.ExpiresAt || result.ExpiresAt <= result.ObservedAt) throw Invalid();
        return result;
    }
    private static CatalogCard Card(JsonElement e)
    {
        Object(e, "server_id", "project_id", "server_revision", "metadata", "status", "online", "capacity", "queue", "approved", "observed", "compatibility", "technical_policy", "availability_hint", "player_api_base_url");
        var m = Object(Get(e, "metadata"), "title", "description", "theme", "visible", "pinned", "recommended", "priority", "display_order");
        var metadata = new CatalogMetadata(Text(m, "title", 1, 100), Text(m, "description", 0, 1000), Text(m, "theme", 1, 80), Bool(m, "visible"), Bool(m, "pinned"), Bool(m, "recommended"), (int)Number(m, "priority", -1000, 1000), (int)Number(m, "display_order", 0, 100000));
        if (!metadata.Visible) throw Invalid();
        var s = Object(Get(e, "status"), "state", "observed_state", "manual_maintenance", "fresh", "observed_at", "received_at", "age_seconds_at_generation", "expires_at", "ttl_seconds", "reason");
        if (Number(s, "ttl_seconds") != 60) throw Invalid();
        var status = new CatalogStatus(Enum(s, "state", "online", "offline", "maintenance", "unknown"), Enum(s, "observed_state", "online", "offline", "unknown"), Bool(s, "manual_maintenance"), Bool(s, "fresh"), NullableNumber(s, "observed_at"), NullableNumber(s, "received_at"), NullableNumber(s, "age_seconds_at_generation"), NullableNumber(s, "expires_at"), Enum(s, "reason", "ready", "runtime_offline", "runtime_unready", "manual_maintenance", "not_reported", "stale", "clock_untrusted", "recovery_required"));
        if (!status.Fresh && status.State != "unknown" || status.Fresh && (status.ObservedAt is null || status.ReceivedAt is null || status.AgeSecondsAtGeneration is null || status.ExpiresAt is null || status.ExpiresAt != status.ObservedAt + 30)) throw Invalid();
        var online = Measurement(Get(e, "online"), false, status); var capacity = Measurement(Get(e, "capacity"), true, status); var queue = Measurement(Get(e, "queue"), false, status);
        if (online.Known && capacity.Known && online.Value > capacity.Value) throw Invalid();
        var p = Object(Get(e, "technical_policy"), "state", "revision");
        var policy = new CatalogPolicy(Enum(p, "state", "open", "maintenance", "closed"), Number(p, "revision", 1));
        var approved = Release(Get(e, "approved")); var observed = Release(Get(e, "observed"));
        var compatibility = Enum(e, "compatibility", "matched", "mismatch", "unknown");
        var availability = Enum(e, "availability_hint", "available", "unavailable", "unknown");
        if (compatibility == "matched" && (!status.Fresh || approved is null || approved != observed) || availability == "available" && (!status.Fresh || status.State != "online" || compatibility != "matched" || policy.State != "open")) throw Invalid();
        if (status.ManualMaintenance != (policy.State == "maintenance")) throw Invalid();
        return new(Text(e, "server_id", 1, 63, "^[a-z0-9][a-z0-9-]*$"), Text(e, "project_id", 1, 128, "^[A-Za-z0-9][A-Za-z0-9._-]*$"), Number(e, "server_revision", 1), metadata, status, online, capacity, queue, approved, observed, compatibility, policy, availability, Text(e, "player_api_base_url", 1, 256, "^https://[a-z0-9][a-z0-9.-]+(?::443)?/[A-Za-z0-9/_-]*$"));
    }
    internal static CatalogPage Page(JsonElement e, string environment, int limit)
    {
        RejectDuplicates(e); Object(e, "contract_version", "environment", "snapshot_id", "catalog_revision", "generated_at", "valid_until", "items", "next_cursor");
        if (Number(e, "contract_version") != 1 || Enum(e, "environment", "dev", "test", "staging", "prod") != environment) throw Invalid();
        var id = Guid.Parse(Text(e, "snapshot_id", 36, 36, Uuid)); var generated = Number(e, "generated_at"); var until = Number(e, "valid_until");
        if (until <= generated || until - generated > 30 || Get(e, "items").ValueKind != JsonValueKind.Array) throw Invalid();
        var items = Get(e, "items").EnumerateArray().Select(Card).ToArray();
        var cursor = Get(e, "next_cursor").ValueKind == JsonValueKind.Null ? null : Text(e, "next_cursor", 1, 256, "^[A-Za-z0-9_-]+$");
        if (items.Length > limit || items.Length == 0 && cursor is not null) throw Invalid();
        return new(id, Number(e, "catalog_revision", 1), generated, until, Array.AsReadOnly(items), cursor);
    }
    internal static (string Code, bool Retryable) Error(JsonElement e, int status)
    {
        RejectDuplicates(e); Object(e, "error"); var error = Object(Get(e, "error"), "code", "correlation_id", "retryable", "outcome");
        Text(error, "correlation_id", 36, 36, Uuid); Enum(error, "outcome", "rejected", "unknown", "pending");
        var code = Enum(error, "code", "INVALID_REQUEST", "UNAUTHENTICATED", "FORBIDDEN", "SCOPE_MISMATCH", "NOT_FOUND", "REVISION_CONFLICT", "OPERATION_CONFLICT", "STALE_AGENT", "HEARTBEAT_CONFLICT", "HEARTBEAT_EXPIRED", "CURSOR_EXPIRED", "UNSUPPORTED_VERSION", "LIMIT_EXCEEDED", "CLOCK_UNTRUSTED", "RECOVERY_REQUIRED", "DEPENDENCY_UNAVAILABLE", "WORKFLOW_REQUIRED");
        var expected = code switch { "CURSOR_EXPIRED" => 409, "DEPENDENCY_UNAVAILABLE" or "CLOCK_UNTRUSTED" or "RECOVERY_REQUIRED" => 503, "LIMIT_EXCEEDED" when status == 429 => 429, "NOT_FOUND" => 404, _ => 400 };
        if (status != expected) throw Invalid();
        return (code, Bool(error, "retryable"));
    }
}
