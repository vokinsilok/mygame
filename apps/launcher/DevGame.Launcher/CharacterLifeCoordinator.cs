namespace DevGame.Launcher;

public sealed partial class CharacterCoordinator
{
    private LifeIdentityBinding? acceptedLifeIdentity;
    private LifePendingStore? lifeStore;
    public PlayerLifeState? LifeState { get; private set; }
    public bool HasPendingLifeOperation { get; private set; }
    public CharacterCoordinator(ICharacterIdentity identity, string privateLifeRoot) : this(identity)
    { lifeStore = new LifePendingStore(privateLifeRoot); }
    private void InvalidateLife()
    {
        acceptedLifeIdentity = null; LifeState = null;
        // Это только сброс разрешения/представления. Устойчивый ID остаётся на диске.
        HasPendingLifeOperation = false;
    }
    private LifeAccountScope LifeBinding()
    {
        EnsureSession();
        var binding = acceptedLifeIdentity ?? throw new CharacterException("LIFE_LOGIN_BINDING_REQUIRED");
        binding.EnsureCurrent();
        var selected = SelectedServer!;
        if (binding.Environment != selected.Environment || Profile is null) throw new CharacterException("LIFE_SCOPE_MISMATCH");
        return new(binding.AccountId, selected.Environment, selected.ServerId, Profile.CharacterId, selected.BaseUrl);
    }
    private LifePendingStore LifeStore => lifeStore ??= new LifePendingStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DevGame", "launcher-life-v1"));
    private void CurrentLife(LifeAccountScope binding, long epoch, CancellationToken token)
    {
        Current(epoch, token);
        if (LifeBinding() != binding) throw new CharacterException("LIFE_SCOPE_CHANGED");
    }
    public Task ReadLifeAsync(CancellationToken cancellation = default) => RunAsync(async (token, epoch) =>
    {
        LifeState = null; var binding = LifeBinding();
        HasPendingLifeOperation = LifeStore.Read(binding) is not null;
        var received = await client!.LifeStatusAsync(player!.PlayerCredential, binding.CharacterId, token);
        CurrentLife(binding, epoch, token); LifeState = received; SetStatus("Состояние жизни: " + received.Phase);
    }, cancellation);
    public Task RespawnLifeAsync(CancellationToken cancellation = default) => RunAsync(async (token, epoch) =>
    {
        LifeState = null; var binding = LifeBinding();
        var operation = LifeStore.Read(binding);
        if (operation is null)
        {
            var status = await client!.LifeStatusAsync(player!.PlayerCredential, binding.CharacterId, token);
            CurrentLife(binding, epoch, token); LifeState = status;
            if (status.Phase != "DEAD" || status.DeathId is not { } death) throw new CharacterException("LIFE_NOT_DEAD");
            var request = new LifeRespawnRequest("character_life_respawn", 1, new(binding.Environment, binding.ServerId), Guid.NewGuid(), status.Life, status.LifeRevision, death);
            CurrentLife(binding, epoch, token);
            try { operation = LifeStore.Save(binding, request); }
            catch (CharacterException e) when (e.Code == "LIFE_OPERATION_PENDING")
            { operation = LifeStore.Read(binding) ?? throw new CharacterException("LIFE_PENDING_MISSING"); }
        }
        HasPendingLifeOperation = true;
        await ContinueLifeAsync(binding, operation, token, epoch);
    }, cancellation);
    public Task RecoverLifeAsync(CancellationToken cancellation = default) => RunAsync(async (token, epoch) =>
    {
        LifeState = null; var binding = LifeBinding();
        var operation = LifeStore.Read(binding) ?? throw new CharacterException("LIFE_NO_PENDING_OPERATION");
        HasPendingLifeOperation = true;
        await ContinueLifeAsync(binding, operation, token, epoch);
    }, cancellation);
    private async Task ContinueLifeAsync(LifeAccountScope binding, LifePending operation, CancellationToken token, long epoch)
    {
        // Новый PID/повтор всегда начинает с historical observe, даже если исходная отправка неизвестна.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            CurrentLife(binding, epoch, token);
            var observed = await client!.LifeObserveAsync(player!.PlayerCredential, binding.CharacterId, operation.OperationId, token);
            CurrentLife(binding, epoch, token);
            if (observed.Result is { Phase: "SPAWN_PENDING" })
            { await FinishLifeAsync(binding, operation, token, epoch); return; }
            if (observed.Result is { Phase: "PENDING" })
            { await Task.Delay(TimeSpan.FromSeconds(1), token); CurrentLife(binding, epoch, token); }
            CurrentLife(binding, epoch, token);
            PlayerLifeResult result;
            try { result = await client.LifeRespawnAsync(player.PlayerCredential, binding.CharacterId, operation.OperationId, operation.Bytes, token); }
            catch (CharacterException e) when (e.Code == "STALE_LIFE")
            {
                // Старый LifeRef может отвергаться раньше receipt: ID не меняется и не удаляется.
                CurrentLife(binding, epoch, token); continue;
            }
            CurrentLife(binding, epoch, token);
            if (result.Phase == "SPAWN_PENDING") { await FinishLifeAsync(binding, operation, token, epoch); return; }
            await Task.Delay(TimeSpan.FromSeconds(1), token); CurrentLife(binding, epoch, token);
        }
        SetStatus("Возрождение ожидает сервер. Сохранена прежняя операция; повторите сверку");
    }
    private async Task FinishLifeAsync(LifeAccountScope binding, LifePending operation, CancellationToken token, long epoch)
    {
        var status = await client!.LifeStatusAsync(player!.PlayerCredential, binding.CharacterId, token);
        CurrentLife(binding, epoch, token);
        LifeStore.Complete(operation); HasPendingLifeOperation = false; LifeState = status;
        SetStatus("Возрождение подтверждено. Состояние жизни: " + status.Phase);
    }
}
