namespace DevGame.Launcher;

internal sealed class LifeIdentityBinding(Guid accountId, string environment, Func<bool> current)
{
    internal Guid AccountId { get; } = accountId;
    internal string Environment { get; } = environment;
    internal void EnsureCurrent() { if (!current()) throw new CharacterException("LIFE_IDENTITY_CHANGED"); }
}
public sealed partial class LoginCoordinator
{
    internal async Task<LifeIdentityBinding> CaptureLifeIdentityAsync(CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        if (disposed || !await operation.WaitAsync(0, linked.Token)) throw new CharacterException("LIFE_LOGIN_BUSY");
        try
        {
            var captured = session ?? throw new CharacterException("LIFE_LOGIN_REQUIRED");
            var epoch = Volatile.Read(ref identityGeneration);
            var binding = new LifeIdentityBinding(captured.AccountId, configuration.Environment,
                () => !disposed && ReferenceEquals(session, captured) && epoch == Volatile.Read(ref identityGeneration) && captured.AccessExpiresAt > DateTimeOffset.UtcNow);
            binding.EnsureCurrent(); return binding;
        }
        finally { operation.Release(); }
    }
}
