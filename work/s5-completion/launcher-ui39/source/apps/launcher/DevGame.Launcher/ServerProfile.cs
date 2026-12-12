using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace DevGame.Launcher;

public sealed record ServerProfile(string ServerId, string Name, string Environment, int Version, string BaseUrl, string? TestCaPem, bool LocalTest)
{
    public void Validate()
    {
        if (Version != 1 || !System.Text.RegularExpressions.Regex.IsMatch(ServerId, "^[a-z0-9][a-z0-9-]{0,62}$") || Environment is not ("test" or "production") || !Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.AbsolutePath != "/" || uri.Query != "" || uri.Fragment != "" || uri.UserInfo != "" || (TestCaPem is not null && !(LocalTest && uri.Host == "127.0.0.1" && Environment == "test")))
            throw new CharacterException("SERVER_PROFILE_INVALID");
    }
    public static IReadOnlyList<ServerProfile> LoadLocalFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "public-profiles.json");
        if (!File.Exists(path)) return [];
        try { if (new FileInfo(path).Length > 65536) return []; var profiles = JsonSerializer.Deserialize<ServerProfile[]>(File.ReadAllText(path), GameplayClient.Json) ?? []; if (profiles.Length > 2) throw new CharacterException("SERVER_PROFILE_INVALID"); foreach (var p in profiles) p.Validate(); return profiles; }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or CharacterException) { return []; }
    }
    internal SocketsHttpHandler CreateHandler()
    {
        Validate(); var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(3), MaxConnectionsPerServer = 2 };
        if (TestCaPem is not null)
        {
            var root = X509Certificate2.CreateFromPem(TestCaPem);
            handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, errors) =>
            {
                if (certificate is null || (errors & (SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateNotAvailable)) != 0) return false;
                using var chain = new X509Chain(); chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust; chain.ChainPolicy.CustomTrustStore.Add(root); chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck; chain.ChainPolicy.ApplicationPolicy.Add(new System.Security.Cryptography.Oid("1.3.6.1.5.5.7.3.1"));
                using var leaf = new X509Certificate2(certificate); return chain.Build(leaf) && CryptographicOperations.FixedTimeEquals(chain.ChainElements[^1].Certificate.GetCertHash(HashAlgorithmName.SHA256), root.GetCertHash(HashAlgorithmName.SHA256));
            };
        }
        return handler;
    }
}
public sealed class CharacterException(string code, bool unknown = false) : Exception(code)
{ public string Code { get; } = code; public bool Unknown { get; } = unknown; }
