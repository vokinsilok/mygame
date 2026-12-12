namespace DevGame.Launcher;

internal enum LaunchPhase { Idle, Preparing, Queued, RequestingGrant, Unknown, ReadyForHandoff, HandoffStarted, Delivered, Admitted, Closing, DeliveryUnknown, Stopped, Rejected }
internal sealed class LaunchCoordinator : IDisposable
{
    private readonly ILaunchSelection selection;
    private readonly ILaunchReadiness readiness;
    private readonly TimeProvider clock;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly object stateGate = new();
    private readonly CancellationTokenRegistration invalidation;
    private LaunchPhase phase;
    private LaunchState? launch;
    private AdmissionOperation? operation;
    private AdmissionGrant? grant;
    private ILaunchPreparedClient? preparedClient;
    private LaunchPreparedVersion? preparedVersion;
    private long generation;
    private long queueLimit;
    private long readyLimit;
    private long createRetryLimit;
    private long? queueWallDeadline;
    private bool disposed;
    internal LaunchCoordinator(ILaunchSelection selection, ILaunchReadiness? readiness = null, TimeProvider? clock = null)
    {
        this.selection = selection; this.readiness = readiness ?? new LaunchReadinessClosed(); this.clock = clock ?? TimeProvider.System;
        invalidation = selection.Invalidated.Register(Cancel);
    }
    internal LaunchPhase Phase
    {
        get
        {
            bool invalid;
            lock (stateGate) invalid = !selection.IsCurrent || (phase == LaunchPhase.ReadyForHandoff && grant is not null &&
                (grant.ExpiresAt <= AdmissionWire.Now || clock.GetTimestamp() >= readyLimit));
            if (invalid) Cancel();
            lock (stateGate)
            {
                if (phase is LaunchPhase.Delivered or LaunchPhase.Admitted or LaunchPhase.Closing && preparedClient is ILaunchAdmissionSink sink)
                {
                    if (sink.DeliveryState == LaunchDeliveryState.Unknown) phase = LaunchPhase.DeliveryUnknown;
                    else if (sink.DeliveryState == LaunchDeliveryState.Closed) phase = LaunchPhase.Closing;
                    else if (phase == LaunchPhase.Delivered && sink.DeliveryState == LaunchDeliveryState.Admitted) phase = LaunchPhase.Admitted;
                }
                return phase;
            }
        }
    }
    private void ReleasePrepared()
    {
        ILaunchPreparedClient? release;
        lock (stateGate) { release = preparedClient; preparedClient = null; preparedVersion = null; }
        release?.Dispose();
    }
    private void Stop() { generation++; grant = null; phase = LaunchPhase.Stopped; }
    internal void Cancel()
    {
        lock (stateGate) Stop();
        lifetime.Cancel();
        ReleasePrepared();
    }
    private void Current(long epoch, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (disposed || epoch != generation || !selection.IsCurrent) throw new OperationCanceledException();
    }
    private void Publish(long epoch, LaunchPhase value, CancellationToken token)
    { lock (stateGate) { Current(epoch, token); phase = value; } }
    // Повтор продолжает тот же workflow и immutable registry operation; нового jti клиент не просит.
    internal async Task RunAsync(CancellationToken cancellation = default)
    {
        if (!await gate.WaitAsync(0, cancellation)) throw new AdmissionException("LAUNCH_IN_PROGRESS");
        lock (stateGate)
        {
            if (phase is LaunchPhase.HandoffStarted or LaunchPhase.Delivered or LaunchPhase.Admitted or LaunchPhase.Closing or LaunchPhase.DeliveryUnknown)
            { gate.Release(); throw new AdmissionException("HANDOFF_ALREADY_STARTED", true); }
        }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, lifetime.Token, selection.Invalidated);
        linked.CancelAfter(TimeSpan.FromSeconds(185));
        var token = linked.Token;
        long epoch;
        lock (stateGate) epoch = generation;
        try
        {
            Current(epoch, token);
            if (phase is LaunchPhase.HandoffStarted or LaunchPhase.Delivered or LaunchPhase.Admitted or LaunchPhase.Closing or LaunchPhase.DeliveryUnknown)
                throw new AdmissionException("HANDOFF_ALREADY_STARTED", true);
            if (phase is LaunchPhase.Rejected or LaunchPhase.Stopped) throw new AdmissionException("LAUNCH_RESELECT_REQUIRED");
            if (grant is not null)
            {
                if (grant.ExpiresAt <= AdmissionWire.Now || clock.GetTimestamp() >= readyLimit) throw new AdmissionException("INTENT_EXPIRED");
                return;
            }
            Publish(epoch, LaunchPhase.Preparing, token);
            if (preparedClient is null) await PrepareAsync(epoch, token);
            Current(epoch, token);
            if (launch is null)
            {
                // Без launch_id нет status lookup: после минимального ready TTL повтор POST
                // мог бы незаметно создать новый intent вместо восстановления неизвестного.
                if (createRetryLimit == 0) createRetryLimit = clock.GetTimestamp() + 60 * clock.TimestampFrequency;
                else if (clock.GetTimestamp() >= createRetryLimit) throw new AdmissionException("LAUNCH_UNKNOWN_RESELECT_REQUIRED");
                await RevalidatePreparedAsync(epoch, token);
                Current(epoch, token);
                launch = await selection.CreateAsync(token);
            }
            Current(epoch, token);
            while (launch.State == "queued")
            {
                ValidateState(launch);
                queueWallDeadline ??= launch.ExpiresAt;
                if (queueLimit == 0) queueLimit = clock.GetTimestamp() + (long)(TimeSpan.FromSeconds(120).TotalSeconds * clock.TimestampFrequency);
                if (launch.ExpiresAt > queueWallDeadline || clock.GetTimestamp() >= queueLimit) throw new AdmissionException("QUEUE_DEADLINE_EXCEEDED");
                Publish(epoch, LaunchPhase.Queued, token);
                await Task.Delay(TimeSpan.FromMilliseconds(500), token);
                Current(epoch, token);
                launch = await selection.ReadAsync(launch.LaunchId, token);
                Current(epoch, token);
                if (clock.GetTimestamp() >= queueLimit || AdmissionWire.Now >= queueWallDeadline) throw new AdmissionException("QUEUE_DEADLINE_EXCEEDED");
            }
            ValidateState(launch);
            if (launch.State != "ready") throw new AdmissionException("INTENT_" + launch.State.ToUpperInvariant());
            if (readyLimit == 0) readyLimit = clock.GetTimestamp() + (launch.ExpiresAt - AdmissionWire.Now) * clock.TimestampFrequency;
            if (clock.GetTimestamp() >= readyLimit) throw new AdmissionException("INTENT_EXPIRED");
            var tuple = new AdmissionTuple(selection.ServerId, launch.LaunchId, launch.DeploymentGeneration, launch.ProfileLockRevision, launch.RuntimeReleaseId);
            if (operation is not null && operation.Tuple != tuple) throw new AdmissionException("LAUNCH_TUPLE_CHANGED");
            if (preparedVersion?.Matches(tuple) != true) throw new AdmissionException("PREPARED_TUPLE_MISMATCH");
            await RevalidatePreparedAsync(epoch, token);
            Current(epoch, token);
            if (preparedVersion?.Matches(tuple) != true) throw new AdmissionException("PREPARED_TUPLE_MISMATCH");
            if (launch.ExpiresAt <= AdmissionWire.Now || clock.GetTimestamp() >= readyLimit) throw new AdmissionException("INTENT_EXPIRED");
            operation ??= new(tuple);
            Publish(epoch, LaunchPhase.RequestingGrant, token);
            var received = await selection.IssueAsync(operation, launch.ExpiresAt, token);
            lock (stateGate)
            {
                Current(epoch, token);
                if (received.ExpiresAt <= AdmissionWire.Now || received.ExpiresAt > launch.ExpiresAt || clock.GetTimestamp() >= readyLimit) throw new AdmissionException("ADMISSION_EXPIRED", true);
                grant = received; phase = LaunchPhase.ReadyForHandoff;
            }
        }
        catch (OperationCanceledException)
        {
            Cancel(); throw;
        }
        catch (AdmissionException e)
        {
            lock (stateGate)
            {
                if (epoch == generation && !disposed) { grant = null; phase = e.Unknown ? LaunchPhase.Unknown : LaunchPhase.Rejected; }
            }
            if (!e.Unknown) ReleasePrepared();
            throw;
        }
        catch (LoginException)
        {
            Cancel(); throw;
        }
        finally { gate.Release(); }
    }
    private async Task PrepareAsync(long epoch, CancellationToken token)
    {
        var target = new LaunchTarget(selection.Environment, selection.ServerId);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        var attempt = readiness.PrepareAsync(target, deadline.Token);
        try
        {
            var received = await attempt.WaitAsync(deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            Current(epoch, token);
            var version = received?.Version ?? throw new AdmissionException("PREPARED_CLIENT_INVALID");
            version.Validate(target);
            lock (stateGate)
            {
                Current(epoch, token);
                preparedClient = received; preparedVersion = version;
            }
        }
        catch
        {
            // Завершившийся позже preflight больше не может передать владение workflow.
            // Наблюдаем отказ task и освобождаем поздно созданные handles ровно у её результата.
            _ = attempt.ContinueWith(completed =>
            {
                if (completed.IsCompletedSuccessfully) completed.Result?.Dispose();
                else if (completed.IsFaulted) _ = completed.Exception;
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            if (deadline.IsCancellationRequested && !token.IsCancellationRequested)
                throw new AdmissionException("CLIENT_READY_PREFLIGHT_TIMEOUT");
            throw;
        }
    }
    private async Task RevalidatePreparedAsync(long epoch, CancellationToken token)
    {
        ILaunchPreparedClient client;
        LaunchPreparedVersion version;
        lock (stateGate)
        {
            Current(epoch, token);
            client = preparedClient ?? throw new AdmissionException("PREPARED_CLIENT_INVALID");
            version = preparedVersion ?? throw new AdmissionException("PREPARED_CLIENT_INVALID");
        }
        if (client.Version != version) throw new AdmissionException("PREPARED_CLIENT_CHANGED");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        try { await client.RevalidateAsync(deadline.Token).WaitAsync(deadline.Token); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { throw new AdmissionException("CLIENT_READY_RECHECK_TIMEOUT"); }
        deadline.Token.ThrowIfCancellationRequested();
        Current(epoch, token);
        if (client.Version != version) throw new AdmissionException("PREPARED_CLIENT_CHANGED");
    }
    private void ValidateState(LaunchState state)
    {
        AdmissionWire.ValidateLaunch(state, selection.CharacterId, launch?.LaunchId);
        var remaining = state.ExpiresAt - AdmissionWire.Now;
        if (state.State is "queued" or "ready" && (remaining <= 0 || remaining > (state.State == "queued" ? 120 : 60)))
            throw new AdmissionException("LAUNCH_DEADLINE_INVALID");
    }
    // Только этот метод видит retained grant: UI получает фазы, не bearer.
    internal async Task HandoffAsync(CancellationToken cancellation = default)
    {
        if (!await gate.WaitAsync(0, cancellation)) throw new AdmissionException("LAUNCH_IN_PROGRESS");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, lifetime.Token, selection.Invalidated);
        linked.CancelAfter(TimeSpan.FromSeconds(10));
        long epoch; bool started = false, attempting = false;
        lock (stateGate) epoch = generation;
        try
        {
            AdmissionGrant secret; AdmissionTuple tuple; ILaunchAdmissionSink sink;
            lock (stateGate)
            {
                Current(epoch, linked.Token);
                if (phase != LaunchPhase.ReadyForHandoff || grant is null || operation is null || preparedClient is not ILaunchAdmissionSink available)
                    throw new AdmissionException("HANDOFF_NOT_READY");
                secret = grant; tuple = operation.Tuple; sink = available; attempting = true;
            }
            await RevalidatePreparedAsync(epoch, linked.Token);
            lock (stateGate)
            {
                Current(epoch, linked.Token);
                if (secret.ExpiresAt <= AdmissionWire.Now || clock.GetTimestamp() >= readyLimit)
                    throw new AdmissionException("ADMISSION_EXPIRED");
                // С этого момента любой сбой может означать частичную доставку.
                phase = LaunchPhase.HandoffStarted; started = true;
            }
            await sink.DeliverAsync(tuple, secret, linked.Token);
            lock (stateGate) { Current(epoch, linked.Token); grant = null; phase = LaunchPhase.Delivered; }
        }
        catch
        {
            lock (stateGate)
            {
                if (epoch == generation && !disposed && started) { grant = null; phase = LaunchPhase.DeliveryUnknown; }
                else if (epoch == generation && !disposed && attempting) { grant = null; phase = LaunchPhase.Rejected; }
            }
            if (attempting && !started) ReleasePrepared();
            throw;
        }
        finally
        {
            // После attempted delivery TTL гранта больше не управляет процессом игры.
            if (started) lock (stateGate) grant = null;
            gate.Release();
        }
    }
    public void Dispose()
    {
        lock (stateGate) { if (disposed) return; disposed = true; Stop(); }
        lifetime.Cancel(); ReleasePrepared(); invalidation.Dispose(); selection.Dispose();
    }
}
