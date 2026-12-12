using System.Security.Cryptography;

namespace DevGame.Launcher;

// Factory получает captured trusted profile context. UI/catalog не создаёт capability.
internal sealed class InstalledClientReadiness : ILaunchReadiness
{
    private readonly VerifiedInstallHandle install;
    private readonly BootstrapContext context;
    private int claimed;
    private readonly string? diagnosticOutput;
    private readonly bool diagnosticAutomove;
    internal InstalledClientReadiness(VerifiedInstallHandle install, BootstrapContext context, string? diagnosticOutput = null, bool diagnosticAutomove = false)
    { this.install = install; this.context = context; this.diagnosticOutput = diagnosticOutput; this.diagnosticAutomove = diagnosticAutomove; }
    public async Task<ILaunchPreparedClient> PrepareAsync(LaunchTarget target, CancellationToken token)
    {
        if (Interlocked.Exchange(ref claimed, 1) != 0) throw new AdmissionException("BOOTSTRAP_ALREADY_STARTED");
        GameProcess? process = null;
        try
        {
            context.Version.Validate(target);
            await install.RevalidateAsync(token);
            if (install.Environment != target.Environment || install.ServerId != target.ServerId || install.Target.Role != "client" ||
                context.Version.RuntimeReleaseId != install.ReleaseId ||
                context.Version.RuntimeReleaseDigest != "sha256:" + install.RuntimePayloadSha256 ||
                context.Version.ProfileLockRevision != install.Compatibility.ProfileRevision ||
                context.Version.ProfileLockDigest != "sha256:" + install.Compatibility.ProfileSha256 ||
                context.ContentSha256 != "sha256:" + install.Compatibility.ContentSha256 ||
                context.Profile.Sha256 != "sha256:" + install.Compatibility.ProfileSha256 ||
                context.Target != install.Target.Os + "-" + install.Target.Arch ||
                context.Executable.Path != install.Entrypoint ||
                context.Manifest.Path != Path.Combine(Path.GetDirectoryName(install.Tree)!, "manifest.json"))
                throw new AdmissionException("BOOTSTRAP_INSTALL_BINDING");
            foreach (var file in new[] { context.Executable, context.Assembly, context.Profile })
            {
                string relative = Path.GetRelativePath(install.Tree, file.Path).Replace(Path.DirectorySeparatorChar, '/');
                if (InstallDisk.Below(install.Tree, relative) != file.Path) throw new AdmissionException("BOOTSTRAP_INSTALL_BINDING");
            }
            foreach (var file in new[] { context.Manifest, context.Executable, context.Assembly, context.Profile })
            {
                await using var stream = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
                string actual = "sha256:" + Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token));
                if (actual != file.Sha256) throw new AdmissionException("BOOTSTRAP_INSTALL_BINDING");
            }
            token.ThrowIfCancellationRequested();
            var pin = install.PinUseLease();
            try { if (pin.Identity() != context.Lease) throw new AdmissionException("BOOTSTRAP_LEASE_INVALID"); }
            catch { pin.Dispose(); throw; }
            byte[] bytes;
            try { bytes = GameBootstrapProtocol.ContextBytes(context); }
            catch { pin.Dispose(); throw; }
            string hash = GameBootstrapProtocol.Digest(bytes);
            try
            {
                token.ThrowIfCancellationRequested();
                var arguments = new List<string> { "--gameplay", "1", "--bootstrap-version", "1", "--bootstrap-lease-fd", "3", "--bootstrap-control-fd", "4", "-logFile", "-" };
                if (diagnosticAutomove) arguments.AddRange(new[] { "--automove", "1", "--capture", "1", "-screen-width", "900", "-screen-height", "600", "-screen-fullscreen", "0" });
                if (diagnosticOutput is not null) { arguments.Add("--output"); arguments.Add(Path.GetFullPath(diagnosticOutput)); }
                process = GameProcess.Start(install.Entrypoint, arguments, pin);
            }
            catch { pin.Dispose(); throw; }
            await GameBootstrapProtocol.WriteFrameAsync(process.Input, bytes, GameBootstrapProtocol.MaximumInputBytes, token).WaitAsync(token);
            var readyBytes = await GameBootstrapProtocol.ReadFrameAsync(process.Control, GameBootstrapProtocol.MaximumControlBytes, token).WaitAsync(token);
            var ready = GameBootstrapProtocol.ReadReady(readyBytes, context, hash, process.Pid);
            if (process.Exit.IsCompleted) throw new AdmissionException("BOOTSTRAP_CHILD_EXITED");
            return new InstalledPreparedClient(install, process, context, ready);
        }
        catch
        {
            install.Dispose();
            if (process is not null) await process.CloseAsync();
            throw;
        }
    }
}
internal sealed class InstalledPreparedClient : ILaunchPreparedClient, ILaunchAdmissionSink
{
    private readonly VerifiedInstallHandle install;
    private readonly GameProcess process;
    private readonly BootstrapContext context;
    private readonly BootstrapReady ready;
    private int disposed;
    private int sent;
    private LaunchDeliveryState state = LaunchDeliveryState.Ready;
    private readonly object sync = new();
    private readonly Task monitor;
    private readonly TaskCompletionSource enqueued = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Guid deliveryId;
    private Task? shutdown;
    public LaunchPreparedVersion Version => context.Version;
    internal int ChildPid => process.Pid;
    internal string[] DiagnosticCodes => process.DiagnosticCodes;
    internal Task<int> ChildExit => process.Exit;
    public LaunchDeliveryState DeliveryState { get { lock (sync) return state; } }
    internal InstalledPreparedClient(VerifiedInstallHandle install, GameProcess process, BootstrapContext context, BootstrapReady ready)
    { this.install = install; this.process = process; this.context = context; this.ready = ready; monitor = MonitorAsync(); }
    public async Task RevalidateAsync(CancellationToken token)
    {
        if (Volatile.Read(ref disposed) != 0 || process.Exit.IsCompleted || DeliveryState != LaunchDeliveryState.Ready) throw new AdmissionException("BOOTSTRAP_CHILD_EXITED");
        try { await install.RevalidateAsync(token); }
        catch (InstallException e) { throw new AdmissionException(e.Code); }
        catch (IOException) { throw new AdmissionException("BOOTSTRAP_INSTALL_IO"); }
        if (Volatile.Read(ref disposed) != 0 || process.Exit.IsCompleted || DeliveryState != LaunchDeliveryState.Ready) throw new AdmissionException("BOOTSTRAP_CHILD_EXITED");
    }
    public async Task DeliverAsync(AdmissionTuple tuple, AdmissionGrant grant, CancellationToken token)
    {
        if (Volatile.Read(ref disposed) != 0 || Interlocked.Exchange(ref sent, 1) != 0)
            throw new AdmissionException("HANDOFF_ALREADY_STARTED", true);
        var id = Guid.NewGuid(); byte[]? bytes = null;
        lock (sync)
        {
            if (state != LaunchDeliveryState.Ready) throw new AdmissionException("BOOTSTRAP_CONTROL_CLOSED", true);
            deliveryId = id; state = LaunchDeliveryState.Sending;
        }
        try
        {
            bytes = GameBootstrapProtocol.DeliveryBytes(context, ready, tuple, grant, id);
            await GameBootstrapProtocol.WriteFrameAsync(process.Input, bytes, GameBootstrapProtocol.MaximumInputBytes, token).WaitAsync(token);
            await enqueued.Task.WaitAsync(token);
        }
        catch { lock (sync) state = LaunchDeliveryState.Unknown; throw; }
        finally { if (bytes is not null) CryptographicOperations.ZeroMemory(bytes); }
    }
    private async Task MonitorAsync()
    {
        try
        {
            // Один reader наблюдает EOF и unsolicited/duplicate control также до grant.
            for (;;)
            {
                var bytes = await GameBootstrapProtocol.ReadFrameAsync(process.Control,
                    GameBootstrapProtocol.MaximumControlBytes, CancellationToken.None);
                lock (sync)
                {
                    if (state is LaunchDeliveryState.Ready or LaunchDeliveryState.Closed or LaunchDeliveryState.Unknown)
                        throw new AdmissionException("BOOTSTRAP_PROGRESS_ORDER", true);
                    var ack = GameBootstrapProtocol.ReadProgress(bytes, context, ready, deliveryId);
                    state = (state, ack.State) switch
                    {
                        (LaunchDeliveryState.Sending, "enqueued") => LaunchDeliveryState.Enqueued,
                        (LaunchDeliveryState.Enqueued, "admitted") => LaunchDeliveryState.Admitted,
                        (LaunchDeliveryState.Admitted, "closed") => LaunchDeliveryState.Closed,
                        _ => throw new AdmissionException("BOOTSTRAP_PROGRESS_ORDER", true)
                    };
                    if (state == LaunchDeliveryState.Enqueued) enqueued.TrySetResult();
                }
            }
        }
        catch (Exception e) when (e is IOException or AdmissionException or ObjectDisposedException)
        {
            lock (sync)
            {
                if (Volatile.Read(ref disposed) == 0 &&
                    (state != LaunchDeliveryState.Closed || e is not (EndOfStreamException or ObjectDisposedException)))
                    state = LaunchDeliveryState.Unknown;
                enqueued.TrySetException(new AdmissionException("BOOTSTRAP_CONTROL_CLOSED", true));
                // Наблюдаем fault также когда delivery ещё не вызывалась.
                _ = enqueued.Task.Exception;
            }
        }
    }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        install.Dispose(); // Pin GameProcess сохраняется до actual exit, включая этот Dispose.
        lock (sync) { state = LaunchDeliveryState.Closed; shutdown = ShutdownAsync(); }
    }
    private async Task ShutdownAsync()
    {
        try { await process.CloseAsync(); if (monitor is not null) await monitor; }
        catch (IOException) { /* Ошибка watcher не освобождает lease без actual exit. */ }
    }
}
