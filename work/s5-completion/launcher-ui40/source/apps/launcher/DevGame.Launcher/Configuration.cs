using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;

namespace DevGame.Launcher;

public sealed record LauncherConfiguration(Uri Platform, string Issuer, string AuthorizationEndpoint,
    string ClientId, string ProviderId, string Environment, string InstallationId, bool LocalTest)
{
    public static LauncherConfiguration Local(string installationId) => new(new("http://127.0.0.1:18882/"),
        "http://127.0.0.1:18881/realms/devgame-v01-local",
        "http://127.0.0.1:18881/realms/devgame-v01-local/protocol/openid-connect/auth",
        "devgame-launcher-v01-local", "keycloak-v01-local", "local-test", installationId, true);

    public void Validate()
    {
        foreach (var value in new[] { Platform, new Uri(Issuer), new Uri(AuthorizationEndpoint) })
            if (!string.IsNullOrEmpty(value.UserInfo) || !string.IsNullOrEmpty(value.Fragment) ||
                (value.Scheme != "https" && !(LocalTest && value.Scheme == "http" && value.Host == "127.0.0.1")))
                throw new LoginException("CONFIG_ORIGIN_INVALID");
        if (new Uri(Issuer).GetLeftPart(UriPartial.Authority) != new Uri(AuthorizationEndpoint).GetLeftPart(UriPartial.Authority)
            || !Guid.TryParseExact(InstallationId, "D", out _) || Environment.Length > 64)
            throw new LoginException("CONFIG_ORIGIN_INVALID");
    }

    public void ValidateAuthorization(string url, int port, string state, string challenge)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.GetLeftPart(UriPartial.Path) != AuthorizationEndpoint
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment))
            throw new LoginException("LOGIN_AUTHORIZATION_INVALID");
        var q = QueryHelpers.ParseQuery(uri.Query);
        foreach (var pair in q) if (pair.Value.Count != 1) throw new LoginException("LOGIN_AUTHORIZATION_INVALID");
        var required = new Dictionary<string, string>
        {
            ["client_id"] = ClientId, ["redirect_uri"] = $"http://127.0.0.1:{port}/oidc/callback",
            ["response_type"] = "code", ["scope"] = "openid", ["state"] = state,
            ["code_challenge"] = challenge, ["code_challenge_method"] = "S256"
        };
        foreach (var pair in required)
            if (!q.TryGetValue(pair.Key, out var actual) || actual.ToString() != pair.Value)
                throw new LoginException("LOGIN_AUTHORIZATION_INVALID");
        if (!q.TryGetValue("nonce", out var nonce) || nonce.ToString().Length != 43)
            throw new LoginException("LOGIN_AUTHORIZATION_INVALID");
        if (q.TryGetValue("response_mode", out var mode) && mode.ToString() != "query")
            throw new LoginException("LOGIN_AUTHORIZATION_INVALID");
    }
}

public sealed class LoginException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
public interface ISystemBrowser { void Open(Uri url); }
public sealed class SystemBrowser : ISystemBrowser
{
    public void Open(Uri url)
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsWindows()) throw new LoginException("BROWSER_UNSUPPORTED");
        try { Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        { throw new LoginException("BROWSER_OPEN_FAILED"); }
    }
}
public static class Pkce
{
    public static string CreateVerifier() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    public static string Challenge(string verifier) => WebEncoders.Base64UrlEncode(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(verifier)));
}
