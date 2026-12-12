using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DevGame.Launcher;

internal sealed record BootstrapTransport(string Kind, string Host, int Port, string ServerName, string CaPem);
internal sealed record BootstrapFile(string Path, string Sha256);
internal sealed record BootstrapLeaseIdentity(long Device, ulong Inode);
internal sealed record BootstrapContext(string Type, int SchemaVersion, string BootstrapNonce, long SelectionRevision,
    LaunchPreparedVersion Version, string ContentSha256, string Target, BootstrapFile Manifest,
    BootstrapFile Executable, BootstrapFile Assembly, BootstrapFile Profile, BootstrapTransport Transport,
    BootstrapLeaseIdentity Lease);
internal sealed record BootstrapReady(string Type, int SchemaVersion, string BootstrapNonce, string ReadyNonce,
    string ContextSha256, int Pid, BootstrapLeaseIdentity Lease, string ExecutableSha256, string AssemblySha256,
    string ManifestSha256, string ProfileSha256);
internal sealed record BootstrapProgress(string Type, int SchemaVersion, string BootstrapNonce, string ReadyNonce,
    string ContextSha256, Guid DeliveryId, string State);
// Секретные сообщения не record: ToString не должен раскрывать grant.
internal sealed class BootstrapDelivery(string bootstrapNonce, string readyNonce, string contextSha256, Guid deliveryId, string admissionBase64)
{
    public string Type => "unity.bootstrap.delivery";
    public int SchemaVersion => 1;
    public string BootstrapNonce { get; } = bootstrapNonce;
    public string ReadyNonce { get; } = readyNonce;
    public string ContextSha256 { get; } = contextSha256;
    public Guid DeliveryId { get; } = deliveryId;
    public string AdmissionBase64 { get; } = admissionBase64;
}
internal static class GameBootstrapProtocol
{
    internal const int MaximumInputBytes = 16384;
    internal const int MaximumControlBytes = 4096;
    internal static string Nonce() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    internal static string Digest(ReadOnlySpan<byte> bytes) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool Hash(string value) => Regex.IsMatch(value, "\\Asha256:[0-9a-f]{64}\\z");
    private static bool ValidNonce(string value) => Regex.IsMatch(value, "\\A[0-9a-f]{64}\\z");
    internal static void ValidateContext(BootstrapContext c)
    {
        c.Version.Validate(c.Version.Target);
        if (c.Type != "unity.bootstrap.context" || c.SchemaVersion != 1 || !ValidNonce(c.BootstrapNonce) ||
            c.SelectionRevision < 1 || !Hash(c.ContentSha256) || c.Target is not ("macos-arm64" or "macos-x86_64" or "windows-x86_64") ||
            c.Transport.Kind != "utp-dtls-v1" || c.Transport.Port is < 1 or > 65535 ||
            c.Transport.Host.Length is < 1 or > 253 || c.Transport.ServerName.Length is < 1 or > 253 ||
            c.Transport.CaPem.Length is < 1 or > 8192 || c.Lease.Inode == 0)
            throw new AdmissionException("BOOTSTRAP_CONTEXT_INVALID");
        foreach (var file in new[] { c.Manifest, c.Executable, c.Assembly, c.Profile })
            if (!Path.IsPathFullyQualified(file.Path) || file.Path.Length > 4096 || !Hash(file.Sha256))
                throw new AdmissionException("BOOTSTRAP_CONTEXT_INVALID");
    }
    internal static byte[] ContextBytes(BootstrapContext context)
    {
        ValidateContext(context);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(context, AdmissionWire.Json);
        if (bytes.Length > MaximumInputBytes) throw new AdmissionException("BOOTSTRAP_FRAME_LIMIT");
        return bytes;
    }
    internal static BootstrapReady ReadReady(byte[] bytes, BootstrapContext context, string contextHash, int childPid)
    {
        try
        {
            if (bytes.Length is < 1 or > MaximumControlBytes) throw new JsonException();
            using var doc = AdmissionWire.Parse(bytes);
            var r = doc.RootElement.Deserialize<BootstrapReady>(AdmissionWire.Json) ?? throw new JsonException();
            if (r.Type != "unity.bootstrap.ready" || r.SchemaVersion != 1 || r.BootstrapNonce != context.BootstrapNonce ||
                !ValidNonce(r.ReadyNonce) || r.ContextSha256 != contextHash || r.Pid != childPid || r.Lease != context.Lease ||
                r.ExecutableSha256 != context.Executable.Sha256 || r.AssemblySha256 != context.Assembly.Sha256 ||
                r.ManifestSha256 != context.Manifest.Sha256 || r.ProfileSha256 != context.Profile.Sha256)
                throw new JsonException();
            return r;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        { throw new AdmissionException("BOOTSTRAP_READY_INVALID"); }
    }
    internal static BootstrapProgress ReadProgress(byte[] bytes, BootstrapContext c, BootstrapReady r, Guid delivery)
    {
        try
        {
            if (bytes.Length is < 1 or > MaximumControlBytes) throw new JsonException();
            using var doc = AdmissionWire.Parse(bytes);
            var p = doc.RootElement.Deserialize<BootstrapProgress>(AdmissionWire.Json) ?? throw new JsonException();
            if (p.Type != "unity.bootstrap.progress" || p.SchemaVersion != 1 || p.BootstrapNonce != c.BootstrapNonce ||
                p.ReadyNonce != r.ReadyNonce || p.ContextSha256 != r.ContextSha256 || p.DeliveryId != delivery ||
                p.State is not ("enqueued" or "admitted" or "closed")) throw new JsonException();
            return p;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        { throw new AdmissionException("BOOTSTRAP_PROGRESS_INVALID", true); }
    }
    internal static byte[] DeliveryBytes(BootstrapContext c, BootstrapReady r, AdmissionTuple tuple, AdmissionGrant grant, Guid id)
    {
        if (!c.Version.Matches(tuple) || grant.ExpiresAt <= AdmissionWire.Now || id == Guid.Empty)
            throw new AdmissionException("BOOTSTRAP_DELIVERY_INVALID");
        byte[] inner = JsonSerializer.SerializeToUtf8Bytes(new {
            type = "unity.admission", schema_version = 1, environment = c.Version.Target.Environment,
            server_id = tuple.ServerId, generation = tuple.DeploymentGeneration, runtime_release = tuple.RuntimeReleaseId,
            profile_lock = tuple.ProfileLockRevision, launch_id = tuple.LaunchId, admission_grant = grant.Token,
            expires_unix_ms = checked(grant.ExpiresAt * 1000)
        });
        try
        {
            var outer = new BootstrapDelivery(c.BootstrapNonce, r.ReadyNonce, r.ContextSha256, id, Convert.ToBase64String(inner));
            var bytes = JsonSerializer.SerializeToUtf8Bytes(outer, AdmissionWire.Json);
            if (bytes.Length > MaximumInputBytes) { CryptographicOperations.ZeroMemory(bytes); throw new AdmissionException("BOOTSTRAP_FRAME_LIMIT"); }
            return bytes;
        }
        finally { CryptographicOperations.ZeroMemory(inner); }
    }
    internal static async Task WriteFrameAsync(Stream stream, ReadOnlyMemory<byte> body, int limit, CancellationToken token)
    {
        if (body.Length < 1 || body.Length > limit) throw new AdmissionException("BOOTSTRAP_FRAME_LIMIT");
        byte[] header = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(header, body.Length);
        await stream.WriteAsync(header, token); await stream.WriteAsync(body, token); await stream.FlushAsync(token);
    }
    internal static async Task<byte[]> ReadFrameAsync(Stream stream, int limit, CancellationToken token)
    {
        byte[] header = new byte[4]; await stream.ReadExactlyAsync(header, token);
        int length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length < 1 || length > limit) throw new AdmissionException("BOOTSTRAP_FRAME_LIMIT");
        byte[] body = new byte[length];
        try { await stream.ReadExactlyAsync(body, token); return body; }
        catch { CryptographicOperations.ZeroMemory(body); throw; }
    }
}
