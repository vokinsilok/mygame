using System.Globalization;
using System.Text.RegularExpressions;
namespace DevGame.Launcher;

public sealed record LifeRef(Guid LifeId, string LifeEpoch);
public sealed record LifeScope(string Environment, string ServerId);
public sealed record LifePosition(string X, string Y, string Z);
public sealed record LifeFormat(int StateSchemaVersion, int CaptureVersion, int VitalsSnapshotVersion, string MapId, string MapRevision, string MapSha256, string VitalsConfigurationId);
public sealed record LifeNlrZone(Guid DeathId, LifeFormat Format, LifePosition CenterM, string RadiusM, long ExpiresAt);
public sealed record PlayerLifeState(string Type, int SchemaVersion, Guid CharacterId, LifeRef Life, string LifeRevision, string Phase, bool InventoryActive, long Pending, Guid? DeathId, long? CooldownUntil, LifeNlrZone[] Nlr);
public sealed record PlayerLifeResult(string Type, int SchemaVersion, Guid OperationId, LifeRef Life, string LifeRevision, string Phase, string? Reason = null, int? RetryAfterSeconds = null);
public sealed record PlayerLifeObserved(string Type, int SchemaVersion, Guid OperationId, bool Historical, bool MutationPermission, PlayerLifeResult? Result);
internal sealed record LifeStatusRequest(string Type, int SchemaVersion, LifeScope Scope);
internal sealed record LifeRespawnRequest(string Type, int SchemaVersion, LifeScope Scope, Guid OperationId, LifeRef Life, string ExpectedLifeRevision, Guid DeathId);
internal sealed record LifeObserveRequest(string Type, int SchemaVersion, LifeScope Scope, Guid OperationId);
internal sealed record LifeError(string Type, int SchemaVersion, string Code, string Outcome);

internal static class LifeWire
{
    internal static bool Counter(string value, bool positive = false) => Regex.IsMatch(value, "^(0|[1-9][0-9]{0,18})$") && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && (!positive || n > 0);
    internal static bool Reference(LifeRef value) => value.LifeId != Guid.Empty && Counter(value.LifeEpoch, true);
    private static bool Decimal(string value) => value.Length <= 60 && Regex.IsMatch(value, @"^-?(0|[1-9][0-9]*)(\.[0-9]*[1-9])?$");
    private static bool Id(string value) => Regex.IsMatch(value, "^[A-Za-z0-9._:/-]{1,256}$");
    private static bool Zone(LifeNlrZone z) => z.DeathId != Guid.Empty && z.ExpiresAt >= 0 && Decimal(z.RadiusM) && !z.RadiusM.StartsWith('-') && Decimal(z.CenterM.X) && Decimal(z.CenterM.Y) && Decimal(z.CenterM.Z) && z.Format.StateSchemaVersion == 1 && z.Format.CaptureVersion == 1 && z.Format.VitalsSnapshotVersion == 2 && Id(z.Format.MapId) && Id(z.Format.MapRevision) && Id(z.Format.VitalsConfigurationId) && Regex.IsMatch(z.Format.MapSha256, "^[a-f0-9]{64}$");
    internal static void Validate(PlayerLifeState value, Guid character)
    {
        if (value.Type != "character_life_state" || value.SchemaVersion != 1 || value.CharacterId != character || !Reference(value.Life) || !Counter(value.LifeRevision, true) || value.Phase is not ("SPAWN_PENDING" or "ALIVE" or "DEAD") || value.Pending < 0 || value.DeathId == Guid.Empty || value.CooldownUntil < 0 || value.Nlr.Length > 64 || !value.Nlr.All(z => z is not null && Zone(z))) Invalid();
    }
    internal static void Validate(PlayerLifeResult value, Guid operation)
    {
        if (value.Type != "character_life_result" || value.SchemaVersion != 1 || value.OperationId != operation || !Reference(value.Life) || !Counter(value.LifeRevision, true) || value.Phase is not ("SPAWN_PENDING" or "PENDING") || (value.Phase == "PENDING" ? value.Reason is not ("CLOSE_OR_INVENTORY_PENDING" or "COOLDOWN_PENDING") || value.RetryAfterSeconds != 1 : value.Reason is not null || value.RetryAfterSeconds is not null)) Invalid();
    }
    internal static void Validate(PlayerLifeObserved value, Guid operation)
    {
        if (value.Type != "character_life_observed" || value.SchemaVersion != 1 || value.OperationId != operation || !value.Historical || value.MutationPermission) Invalid();
        if (value.Result is not null) Validate(value.Result, operation);
    }
    internal static void Invalid() => throw new CharacterException("LIFE_RESPONSE_INVALID", true);
}
