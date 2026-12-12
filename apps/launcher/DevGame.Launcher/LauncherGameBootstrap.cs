using System.Text.Json;

namespace DevGame.Launcher;

internal enum LaunchDeliveryState { Ready, Sending, Enqueued, Admitted, Closed, Unknown }
internal interface ILaunchAdmissionSink
{
    LaunchDeliveryState DeliveryState { get; }
    Task DeliverAsync(AdmissionTuple tuple, AdmissionGrant grant, CancellationToken token);
}

internal static class LauncherGameBootstrap
{
    // Public transport context читается из exact signed inventory, а не из UI/argv.
    internal static async Task<InstalledClientReadiness> CreateAsync(VerifiedInstallHandle install, LaunchTarget target,
        long selectionRevision, string profileRelativePath, string assemblyRelativePath, string? diagnosticOutput,
        CancellationToken token, bool diagnosticAutomove = false)
    {
        await install.RevalidateAsync(token);
        string tree = install.Tree;
        string profilePath = InstallDisk.Below(tree, profileRelativePath);
        byte[] bytes = InstallDisk.ReadBounded(profilePath, GameBootstrapProtocol.MaximumInputBytes);
        if (GameBootstrapProtocol.Digest(bytes) != "sha256:" + install.Compatibility.ProfileSha256)
            throw new AdmissionException("BOOTSTRAP_PROFILE_BINDING");
        using var doc = AdmissionWire.Parse(bytes);
        var p = doc.RootElement.Deserialize<InstalledPublicProfile>(AdmissionWire.Json) ?? throw new AdmissionException("BOOTSTRAP_PROFILE_BINDING");
        if (p.Type != "bootstrap.profile" || p.SchemaVersion != 1 || p.Environment != target.Environment || p.ServerId != target.ServerId ||
            p.RuntimeReleaseId != install.ReleaseId || p.ProfileLockRevision != install.Compatibility.ProfileRevision)
            throw new AdmissionException("BOOTSTRAP_PROFILE_BINDING");
        var version = new LaunchPreparedVersion(target, p.DeploymentGeneration, p.ProfileLockRevision,
            "sha256:" + install.Compatibility.ProfileSha256, install.ReleaseId, "sha256:" + install.RuntimePayloadSha256);
        version.Validate(target);
        async Task<BootstrapFile> Measured(string path)
        {
            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
            return new(path, "sha256:" + Convert.ToHexStringLower(await System.Security.Cryptography.SHA256.HashDataAsync(file, token)));
        }
        BootstrapLeaseIdentity identity;
        using (var pin = install.PinUseLease()) identity = pin.Identity();
        var context = new BootstrapContext("unity.bootstrap.context", 1, GameBootstrapProtocol.Nonce(), selectionRevision, version,
            "sha256:" + install.Compatibility.ContentSha256, install.Target.Os + "-" + install.Target.Arch,
            await Measured(Path.Combine(Path.GetDirectoryName(tree)!, "manifest.json")), await Measured(install.Entrypoint),
            await Measured(InstallDisk.Below(tree, assemblyRelativePath)), await Measured(profilePath), p.Transport, identity);
        GameBootstrapProtocol.ValidateContext(context);
        return new InstalledClientReadiness(install, context, diagnosticOutput, diagnosticAutomove);
    }
    private sealed record InstalledPublicProfile(string Type, int SchemaVersion, string Environment, string ServerId,
        long DeploymentGeneration, string RuntimeReleaseId, string ProfileLockRevision, BootstrapTransport Transport);
}
