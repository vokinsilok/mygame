using System.Text.Json;
using System.Text.RegularExpressions;

namespace DevGame.Launcher;

internal static class AdmissionToken
{
    // Это проверка binding ответа аутентифицированного HTTPS issuer. Криптографическую
    // проверку доверенного ключа и consume/replay выполняет gameplay, не launcher.
    internal static void Validate(string token, long expiry, AdmissionTuple tuple, string environment,
        Guid account, Guid session, long launchDeadline)
    {
        if (token.Length is < 10 or > 8192) throw new JsonException();
        var parts = token.Split('.');
        if (parts.Length != 3) throw new JsonException();
        using var header = AdmissionWire.Parse(Decode(parts[0]));
        using var payload = AdmissionWire.Parse(Decode(parts[1]));
        if (Decode(parts[2]).Length != 64) throw new JsonException();
        var h = header.RootElement.Deserialize<Header>(AdmissionWire.Json) ?? throw new JsonException();
        var p = payload.RootElement.Deserialize<Payload>(AdmissionWire.Json) ?? throw new JsonException();
        AdmissionWire.ValidateUuidFields(payload.RootElement, "sub", "sid", "jti", "launch_id");
        var now = AdmissionWire.Now;
        if (h.Alg != "Ed25519" || h.Typ != "devgame-admission-grant+jwt" || !Regex.IsMatch(h.Kid, "\\A[A-Za-z0-9_-]{1,64}\\z") ||
            p.ContractVersion != 1 || p.Purpose != "game_connect" || p.Environment != environment ||
            p.Iss != "urn:devgame:platform:registry:v1:" + environment ||
            p.Aud != "urn:devgame:gameplay:admission:v1:" + environment + ":" + tuple.ServerId ||
            p.Sub != account || p.Sid != session || p.ServerId != tuple.ServerId || p.LaunchId != tuple.LaunchId ||
            p.DeploymentGeneration != tuple.DeploymentGeneration || p.ProfileLockRevision != tuple.ProfileLockRevision ||
            p.RuntimeReleaseId != tuple.RuntimeReleaseId || p.TrustRevision is < 1 or > 9007199254740991 ||
            p.Iat <= 0 || p.Nbf != p.Iat || p.Iat > now || p.Exp != expiry || p.Exp <= now ||
            launchDeadline <= now || p.Exp > now + 60 || p.Exp - p.Iat is < 1 or > 60)
            throw new JsonException();
    }
    private static byte[] Decode(string value)
    {
        if (!Regex.IsMatch(value, "\\A[A-Za-z0-9_-]+\\z")) throw new JsonException();
        var bytes = Convert.FromBase64String(value.Replace('-', '+').Replace('_', '/') + new string('=', (4 - value.Length % 4) % 4));
        if (Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_') != value) throw new JsonException();
        return bytes;
    }
    private sealed record Header(string Alg, string Kid, string Typ);
    private sealed record Payload(int ContractVersion, string Environment, string Purpose, string Iss, string Aud,
        string ServerId, Guid Sub, Guid Sid, Guid Jti, long Iat, long Nbf, long Exp, long TrustRevision,
        Guid LaunchId, long DeploymentGeneration, string ProfileLockRevision, string RuntimeReleaseId);
}
