namespace DevGame.Launcher;

internal interface ILaunchSelection : IDisposable
{
    string ServerId { get; }
    string Environment { get; }
    Guid CharacterId { get; }
    bool IsCurrent { get; }
    CancellationToken Invalidated { get; }
    Task<LaunchState> CreateAsync(CancellationToken token);
    Task<LaunchState> ReadAsync(Guid launch, CancellationToken token);
    Task<AdmissionGrant> IssueAsync(AdmissionOperation operation, long deadline, CancellationToken token);
}

public sealed partial class CharacterCoordinator
{
    private LaunchSelection? activeLaunchSelection;
    internal async Task<ILaunchSelection> CaptureLaunchAsync(LoginCoordinator login, AdmissionClient registry, CancellationToken token)
    {
        if (disposed || !await gate.WaitAsync(0, token)) throw new CharacterException("CHARACTER_IN_PROGRESS");
        try
        {
            EnsureSession();
            if (activeLaunchSelection?.IsCurrent == true) throw new CharacterException("LAUNCH_IN_PROGRESS");
            if (Profile is null || reconcile || pending is not null) throw new CharacterException("READ_PROFILE_FIRST");
            var epoch = Generation;
            var capturedPlayer = player!;
            var capturedServer = SelectedServer!;
            var capturedProfile = Profile;
            var identityLease = await login.CaptureAdmissionAsync(registry, capturedServer.Environment, token);
            Current(epoch, token);
            if (!ReferenceEquals(capturedPlayer, player) || !ReferenceEquals(capturedProfile, Profile) ||
                !ReferenceEquals(capturedServer, SelectedServer)) throw new OperationCanceledException();
            var selection = new LaunchSelection(this, identityLease, capturedPlayer, capturedServer, capturedProfile, epoch);
            activeLaunchSelection = selection;
            return selection;
        }
        finally { gate.Release(); }
    }
    private sealed class LaunchSelection : ILaunchSelection
    {
        private readonly CharacterCoordinator owner;
        private readonly LoginCoordinator.AdmissionIdentityLease identityLease;
        private readonly CharacterPlayerSession capturedPlayer;
        private readonly ServerProfile server;
        private readonly CharacterProfile profile;
        private readonly long generation;
        private readonly AdmissionClient client;
        private readonly CancellationTokenSource invalidated = new();
        private bool disposed;
        internal LaunchSelection(CharacterCoordinator owner, LoginCoordinator.AdmissionIdentityLease identityLease,
            CharacterPlayerSession player, ServerProfile server, CharacterProfile profile, long generation)
        {
            this.owner = owner; this.identityLease = identityLease; capturedPlayer = player;
            this.server = server; this.profile = profile; this.generation = generation;
            client = new(server); owner.Changed += CheckInvalidation;
        }
        public string ServerId => server.ServerId;
        public string Environment => server.Environment;
        public Guid CharacterId => profile.CharacterId;
        public CancellationToken Invalidated => invalidated.Token;
        public bool IsCurrent => !disposed && !owner.disposed && generation == owner.Generation &&
            ReferenceEquals(capturedPlayer, owner.player) && ReferenceEquals(server, owner.SelectedServer) &&
            ReferenceEquals(profile, owner.Profile) && !owner.reconcile && owner.pending is null &&
            capturedPlayer.IdentityValidUntil > AdmissionWire.Now && identityLease.IsCurrent;
        private void CheckInvalidation() { if (!IsCurrent) invalidated.Cancel(); }
        private void Current(CancellationToken token)
        { token.ThrowIfCancellationRequested(); if (!IsCurrent) { invalidated.Cancel(); throw new OperationCanceledException(); } }
        public async Task<LaunchState> CreateAsync(CancellationToken token)
        {
            Current(token);
            var result = await client.CreateLaunchAsync(capturedPlayer.PlayerCredential, CharacterId, token);
            Current(token); return result;
        }
        public async Task<LaunchState> ReadAsync(Guid launch, CancellationToken token)
        {
            Current(token);
            var result = await client.ReadLaunchAsync(capturedPlayer.PlayerCredential, CharacterId, launch, token);
            Current(token); return result;
        }
        public async Task<AdmissionGrant> IssueAsync(AdmissionOperation operation, long deadline, CancellationToken token)
        {
            Current(token);
            var grant = await identityLease.IssueAsync(operation, deadline, token);
            Current(token); return grant;
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; owner.Changed -= CheckInvalidation; invalidated.Cancel(); client.Dispose();
            Interlocked.CompareExchange(ref owner.activeLaunchSelection, null, this);
            // CTS остаётся доступным уже захваченным токенам до завершения их ожидания.
        }
    }
}
