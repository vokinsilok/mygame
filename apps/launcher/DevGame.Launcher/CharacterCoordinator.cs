namespace DevGame.Launcher;

public interface ICharacterIdentity
{
    event Action? IdentityInvalidated;
    Task<string> CreateGrantAsync(string serverId, CancellationToken token);
}
public sealed partial class CharacterCoordinator : IAsyncDisposable
{
    private readonly ICharacterIdentity identity; private readonly SemaphoreSlim gate = new(1, 1); private long generation; private CancellationTokenSource? active; private GameplayClient? client; private CharacterPlayerSession? player; private CharacterMutation? pending; private bool disposed; private bool reconcile;
    public ServerProfile? SelectedServer { get; private set; }
    public CharacterProfile? Profile { get; private set; }
    public string Status { get; private set; } = "Выберите тестовый сервер"; public bool HasPending => pending is not null; public long Generation => Volatile.Read(ref generation); public event Action? Changed;
    public CharacterCoordinator(ICharacterIdentity identity) { this.identity = identity; identity.IdentityInvalidated += Invalidate; }
    private void SetStatus(string value) { if (disposed) return; Status = value; Changed?.Invoke(); }
    public void Cancel() { Invalidate(); SetStatus("Действие отменено. Результат записи мог сохраниться; выберите сервер и перечитайте профиль"); }
    private void Invalidate()
    {
        Interlocked.Increment(ref generation); try { active?.Cancel(); } catch (ObjectDisposedException) { }
        InvalidateLife(); player = null; Profile = null; SelectedServer = null; reconcile = true;
        pending = null;
        SetStatus("Игровая сессия сброшена. Выберите сервер заново");
    }
    public async Task SelectAsync(ServerProfile profile, CancellationToken cancellation = default)
    {
        Invalidate();
        await RunAsync(async (token, epoch) =>
        {
            profile.Validate(); client?.Dispose(); client = new GameplayClient(profile); SelectedServer = profile; SetStatus("Получение допуска выбранного сервера…");
            // Single-use JWS не повторяется после неизвестного exchange: новый выбор получает новый grant.
            var lifeBinding = identity is LoginCoordinator login ? await login.CaptureLifeIdentityAsync(token) : null; Current(epoch, token);
            var grant = await identity.CreateGrantAsync(profile.ServerId, token); Current(epoch, token); lifeBinding?.EnsureCurrent();
            var received = await client.ExchangeAsync(grant, token); Current(epoch, token); lifeBinding?.EnsureCurrent(); player = received; acceptedLifeIdentity = lifeBinding;
            await LoadAsync(token, epoch);
        }, cancellation);
    }
    public Task ReloadAsync(CancellationToken token = default) => RunAsync(LoadAsync, token);
    public Task RenewAsync(CancellationToken cancellation = default) => RunAsync(async (token, epoch) =>
    {
        EnsureSession(); var grant = await identity.CreateGrantAsync(SelectedServer!.ServerId, token); var state = await client!.RenewAsync(player!.PlayerCredential, grant, token); Current(epoch, token);
        player = player with { IdentityValidUntil = state.IdentityValidUntil };
        // Продление lease не меняет прочитанную revision и решение о конфликтующем черновике.
        SetStatus(reconcile ? "Допуск продлён. Перечитайте профиль перед записью" : "Допуск продлён");
    }, cancellation);
    public Task CreateAsync(CharacterDraft draft, CancellationToken token = default) => RunAsync(async (t, e) =>
    {
        EnsureSession(); if (Profile is not null || reconcile) throw new CharacterException("READ_PROFILE_FIRST"); Prepare(draft, false); await SaveAsync(t, e);
    }, token);
    public Task PatchAsync(CharacterDraft draft, CancellationToken token = default) => RunAsync(async (t, e) =>
    {
        EnsureSession(); if (Profile is null || reconcile) throw new CharacterException("READ_PROFILE_FIRST"); Prepare(draft, true); await SaveAsync(t, e);
    }, token);
    public Task RetryAsync(CancellationToken token = default) => RunAsync(SaveAsync, token);
    private void Prepare(CharacterDraft draft, bool patch)
    {
        if (pending is not null) throw new CharacterException("OPERATION_PENDING_RETRY");
        if (draft.GivenName is null || draft.FamilyName is null || draft.CallSign is null || draft.Biography is null) throw new CharacterException("PROFILE_INVALID");
        try { draft = draft with { GivenName = draft.GivenName.Normalize().Trim(), FamilyName = draft.FamilyName.Normalize().Trim(), CallSign = draft.CallSign.Normalize().Trim(), Biography = draft.Biography.Replace("\r\n", "\n").Normalize().Trim() }; } catch (ArgumentException) { throw new CharacterException("PROFILE_INVALID"); }
        if (!GameplayClient.ValidText(draft.GivenName, 32, true, false) || !GameplayClient.ValidText(draft.FamilyName, 32, true, false) || !GameplayClient.ValidText(draft.CallSign, 32, false, false) || !GameplayClient.ValidText(draft.Biography, 1024, false, true)) throw new CharacterException("PROFILE_INVALID");
        var id = Guid.NewGuid(); var bytes = patch ? GameplayClient.Serialize(new { type = "character_patch", schema_version = 1, operation_id = id, expected_revision = Profile!.Revision, given_name = draft.GivenName, family_name = draft.FamilyName, call_sign = draft.CallSign, biography = draft.Biography }) : GameplayClient.Serialize(new { type = "character_create", schema_version = 1, operation_id = id, given_name = draft.GivenName, family_name = draft.FamilyName, call_sign = draft.CallSign, biography = draft.Biography, appearance = CharacterAppearance.Male });
        pending = new(patch ? "PATCH" : "POST", patch ? "player/v1/characters/" + Profile!.CharacterId.ToString("D") : "player/v1/characters", bytes, id);
    }
    private async Task SaveAsync(CancellationToken token, long epoch)
    {
        EnsureSession(); var mutation = pending ?? throw new CharacterException("NO_PENDING_OPERATION"); SetStatus("Сохранение RP-профиля…");
        try
        {
            var received = await client!.MutateAsync(player!.PlayerCredential, mutation, token); Current(epoch, token); Profile = received; pending = null; reconcile = false; SetStatus("Профиль сохранён · ревизия " + received.Revision);
        }
        catch (CharacterException e)
        {
            if (!e.Unknown) { pending = null; if (e.Code is "REVISION_CONFLICT" or "CHARACTER_EXISTS") reconcile = true; }
            throw;
        }
    }
    private async Task LoadAsync(CancellationToken token, long epoch)
    {
        EnsureSession(); if (pending is not null) throw new CharacterException("OPERATION_PENDING_RETRY");
        // Неудавшееся чтение не доказывает ни отсутствие персонажа, ни актуальность прежней revision.
        reconcile = true; SetStatus("Чтение собственного персонажа…");
        var list = await client!.ListAsync(player!.PlayerCredential, token); Current(epoch, token);
        if (list.Characters.Length > 1) throw new CharacterException("GAMEPLAY_RESPONSE_INVALID");
        var received = list.Characters.Length == 0 ? null : await client.ReadAsync(player.PlayerCredential, list.Characters[0].CharacterId, token); Current(epoch, token); Profile = received; reconcile = false; SetStatus(received is null ? "Персонажа нет. Можно создать мужской RP-профиль" : "Профиль прочитан · ревизия " + received.Revision);
    }
    private void EnsureSession() { if (client is null || player is null || SelectedServer is null) throw new CharacterException("SELECT_SERVER_FIRST"); if (player.IdentityValidUntil <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()) throw new CharacterException("LEASE_EXPIRED"); }
    private void Current(long epoch, CancellationToken token) { token.ThrowIfCancellationRequested(); if (disposed || epoch != Volatile.Read(ref generation)) throw new OperationCanceledException(); }
    private async Task RunAsync(Func<CancellationToken, long, Task> action, CancellationToken cancellation)
    {
        if (disposed) return; bool entered; try { entered = await gate.WaitAsync(TimeSpan.FromSeconds(2), cancellation); } catch (OperationCanceledException) { Cancel(); return; }
        if (!entered) { SetStatus("Предыдущее действие останавливается"); return; }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation); active = linked; var epoch = Volatile.Read(ref generation);
        try { await action(linked.Token, epoch); }
        catch (OperationCanceledException) { if (epoch == Volatile.Read(ref generation)) { Invalidate(); SetStatus("Действие отменено; выберите сервер и перечитайте профиль"); } }
        catch (LoginException e) { if (epoch == Volatile.Read(ref generation)) SetStatus("Вход платформы: " + e.Code); }
        catch (CharacterException e) { if (epoch == Volatile.Read(ref generation)) SetStatus(e.Code switch { "REVISION_CONFLICT" => "Конфликт ревизии. Перечитайте профиль и примите решение", "APPEARANCE_CHANGE_BLOCKED" => "Изменение внешности закрыто сервером", _ => "Операция не завершена: " + e.Code + (e.Unknown ? (pending is not null ? " · результат неизвестен, повторите ту же запись" : " · результат неизвестен, выберите сервер заново") : "") }); }
        finally { active = null; gate.Release(); Changed?.Invoke(); }
    }
    public ValueTask DisposeAsync() { if (disposed) return ValueTask.CompletedTask; Invalidate(); disposed = true; identity.IdentityInvalidated -= Invalidate; client?.Dispose(); return ValueTask.CompletedTask; }
}
