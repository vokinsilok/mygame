namespace DevGame.Launcher;

public sealed partial class LoginCoordinator
{
    internal async Task<AdmissionIdentityLease> CaptureAdmissionAsync(AdmissionClient registry, string environment, CancellationToken token)
    {
        if (disposed || !await operation.WaitAsync(0, token)) throw new LoginException("LOGIN_IN_PROGRESS");
        try
        {
            var current = session ?? throw new LoginException("PLATFORM_SESSION_INACTIVE");
            if (current.AccessExpiresAt <= DateTimeOffset.UtcNow || configuration.Environment != environment)
                throw new LoginException("PLATFORM_SCOPE_INVALID");
            return new(this, registry, current, Volatile.Read(ref identityGeneration), environment);
        }
        finally { operation.Release(); }
    }
    internal sealed class AdmissionIdentityLease
    {
        private readonly LoginCoordinator owner;
        private readonly AdmissionClient registry;
        private readonly PlatformSession captured;
        private readonly long generation;
        private readonly string environment;
        internal AdmissionIdentityLease(LoginCoordinator owner, AdmissionClient registry, PlatformSession captured, long generation, string environment)
        { this.owner = owner; this.registry = registry; this.captured = captured; this.generation = generation; this.environment = environment; }
        internal bool IsCurrent => !owner.disposed && generation == Volatile.Read(ref owner.identityGeneration) &&
            ReferenceEquals(captured, owner.session) && captured.AccessExpiresAt > DateTimeOffset.UtcNow;
        internal async Task<AdmissionGrant> IssueAsync(AdmissionOperation request, long deadline, CancellationToken token)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, owner.lifetime.Token);
            if (!await owner.operation.WaitAsync(0, linked.Token)) throw new LoginException("LOGIN_IN_PROGRESS");
            try
            {
                if (!IsCurrent) throw new LoginException("PLATFORM_SESSION_CHANGED");
                var grant = await registry.IssueAsync(captured.Access, request, environment, captured.AccountId, captured.SessionId, deadline, linked.Token);
                linked.Token.ThrowIfCancellationRequested();
                if (!IsCurrent) throw new LoginException("PLATFORM_SESSION_CHANGED");
                return grant;
            }
            finally { owner.operation.Release(); }
        }
    }
}
