namespace DevGame.Launcher;

public sealed partial class LoginCoordinator : IAsyncDisposable, ICharacterIdentity
{
    private readonly LauncherConfiguration configuration;
    private readonly PlatformClient platform;
    private readonly IRefreshStore store;
    private readonly ISystemBrowser browser;
    private readonly SemaphoreSlim operation = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? active;
    private PlatformSession? session;
    private bool disposed;
    private (Guid Operation, string Refresh)? pendingLogout;
    public event Action<string>? StatusChanged;
    public event Action? IdentityInvalidated;
    private long identityGeneration;
    private void NotifyIdentityChanged(){Interlocked.Increment(ref identityGeneration);IdentityInvalidated?.Invoke();}
    private void SetSession(PlatformSession value){session=value;NotifyIdentityChanged();}
    public bool HasSession => session is not null;
    public string Status { get; private set; } = "Вход не выполнен";
    public LoginCoordinator(LauncherConfiguration configuration, PlatformClient platform, IRefreshStore store, ISystemBrowser browser)
    { this.configuration = configuration; this.platform = platform; this.store = store; this.browser = browser; }
    private void SetStatus(string value) { if (disposed) return; Status = value; StatusChanged?.Invoke(value); }
    public void Cancel()
    {
        if (active is null) return;
        try { store.Invalidate(); } catch (LoginException) { SetStatus("Локальная отмена хранилища не подтверждена"); }
        active.Cancel();
    }
    public async Task LoginAsync(CancellationToken cancellation = default)
    {
        if (disposed || !await operation.WaitAsync(0, cancellation)) return;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, lifetime.Token);
        linked.CancelAfter(TimeSpan.FromSeconds(300)); active = linked;
        LoginAttempt? attempt = null;
        try
        {
            if (session is not null) { SetStatus("Сначала выйдите из текущей сессии"); return; }
            await RetryLogoutAsync(linked.Token);
            await using var callback = new LoopbackCallback(configuration.Issuer);
            SetStatus("Подготовка безопасного входа…");
            await callback.StartAsync(linked.Token);
            var verifier = Pkce.CreateVerifier();
            var challenge = Pkce.Challenge(verifier);
            var id = Guid.NewGuid();
            attempt = await platform.BeginAsync(id, callback.Port, challenge, configuration.ProviderId, linked.Token);
            configuration.ValidateAuthorization(attempt.AuthorizationUrl, callback.Port, attempt.State, challenge);
            callback.Arm(attempt.State);
            SetStatus("Завершите вход в системном браузере");
            browser.Open(new Uri(attempt.AuthorizationUrl));
            var answer = await callback.WaitAsync(linked.Token);
            if (answer.Denied) throw new LoginException("LOGIN_DENIED");
            SetStatus("Подтверждение сессии платформы…");
            var received = await platform.CompleteAsync(Guid.NewGuid(), attempt, answer, verifier, linked.Token);
            ValidateSession(received); linked.Token.ThrowIfCancellationRequested();
            if (disposed) return; SetSession(received); pendingLogout = null;
            await SaveAsync(linked.Token);
        }
        catch (OperationCanceledException) { ForgetSession(); SetStatus("Вход отменён или истёк срок ожидания"); }
        catch (LoginException e) { SetStatus($"Вход не выполнен: {e.Code}"); }
        finally
        {
            if (attempt is not null && session is null)
            {
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                try { await platform.CancelAsync(attempt, stop.Token); }
                catch (Exception e) when (e is LoginException or OperationCanceledException) { }
            }
            active = null; operation.Release();
        }
    }
    public async Task RestoreAsync(CancellationToken cancellation = default)
    {
        if (disposed || !await operation.WaitAsync(0, cancellation)) return;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, lifetime.Token); active = linked;
        try
        {
            SetStatus("Проверка сохранённой сессии…");
            string? refresh;
            try { refresh = await store.ReadAsync(linked.Token); }
            catch (LoginException) { SetStatus("Защищённое хранилище недоступно. Доступен вход только на время работы"); return; }
            if (refresh is null) { SetStatus("Вход не выполнен"); return; }
            ValidateRefresh(refresh);
            pendingLogout = (Guid.NewGuid(), refresh);
            await TryDeleteAsync(linked.Token);
            var received = await platform.RefreshAsync(refresh, linked.Token);
            ValidateSession(received); linked.Token.ThrowIfCancellationRequested();
            if (disposed) return; SetSession(received); pendingLogout = null;
            await SaveAsync(linked.Token);
        }
        catch (LoginException e) { SetStatus($"Сессия не восстановлена: {e.Code}. Повторите вход"); }
        catch (OperationCanceledException) { ForgetSession(); SetStatus("Восстановление отменено"); }
        finally { active = null; operation.Release(); }
    }
    public async Task RefreshAsync(CancellationToken cancellation = default)
    {
        if (disposed || !await operation.WaitAsync(0, cancellation)) return;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, lifetime.Token); active = linked;
        try
        {
            if (session is null) return;
            SetStatus("Обновление сессии…");
            var previous = session;
            pendingLogout = (Guid.NewGuid(), previous.Refresh);
            // Не оставляем уже использованный refresh в OS store при неизвестном исходе rotation.
            await TryDeleteAsync(linked.Token);
            session = null; NotifyIdentityChanged();
            var received = await platform.RefreshAsync(previous.Refresh, linked.Token);
            ValidateSession(received); linked.Token.ThrowIfCancellationRequested();
            if (disposed) return; SetSession(received); pendingLogout = null;
            await SaveAsync(linked.Token);
        }
        catch (LoginException e) { SetStatus($"Нужно повторить вход: {e.Code}"); }
        catch (OperationCanceledException) { ForgetSession(); SetStatus("Обновление отменено. Повторите вход"); }
        finally { active = null; operation.Release(); }
    }
    public async Task LogoutAsync(CancellationToken cancellation = default)
    {
        if (disposed) return;
        NotifyIdentityChanged();
        Cancel();
        bool acquired;
        try { acquired = await operation.WaitAsync(TimeSpan.FromSeconds(3), cancellation); }
        catch (OperationCanceledException) { LogoutCancelled(); return; }
        if (!acquired)
        { SetStatus("Выход не завершён: предыдущая операция ещё останавливается"); return; }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, lifetime.Token); active = linked;
        try
        {
            ForgetSession();
            bool readFailed = false;
            if (pendingLogout is null)
            {
                try
                {
                    var refresh = await store.ReadForLogoutAsync(linked.Token);
                    if (refresh is not null) { ValidateRefresh(refresh); pendingLogout = (Guid.NewGuid(), refresh); }
                }
                catch (LoginException) { readFailed = true; }
            }
            var deleted = await TryDeleteAsync(linked.Token);
            try
            {
                bool acknowledged = await RetryLogoutAsync(linked.Token);
                if (acknowledged)
                    SetStatus(deleted ? "Вы вышли из платформы. Браузерная сессия провайдера может сохраняться" : "Выход подтверждён сервером; удаление из OS store не подтверждено");
                else if (readFailed || !deleted)
                    SetStatus("Нет известного credential. Выход на сервере и очистка хранилища не подтверждены; повторите выход");
                else SetStatus("Локальный вход отсутствует. Серверный выход не запрашивался");
            }
            catch (Exception e) when (e is LoginException or OperationCanceledException)
            { SetStatus(deleted ? "Локальный вход удалён. Выход на сервере не подтверждён; повторите выход" : "Выход и удаление из OS store не подтверждены; повторите выход"); }
        }
        catch (OperationCanceledException) { LogoutCancelled(); }
        finally { active = null; operation.Release(); }
    }
    private void LogoutCancelled()
    {
        // Отмена чтения/удаления не подтверждает отзыв и не забывает известный pending revoke.
        try { store.Invalidate(); } catch (LoginException) { }
        SetStatus("Выход отменён. Серверный выход и очистка хранилища не подтверждены; повторите выход");
    }
    private void ForgetSession()
    {
        if (session is not null) pendingLogout = (Guid.NewGuid(), session.Refresh);
        session = null;NotifyIdentityChanged();
    }
    private async Task<bool> RetryLogoutAsync(CancellationToken token)
    {
        if (pendingLogout is not { } pending) return false;
        await platform.LogoutAsync(pending.Operation, pending.Refresh, token); pendingLogout = null; return true;
    }
    private async Task SaveAsync(CancellationToken token)
    {
        try { await store.WriteAsync(session!.Refresh, token); SetStatus($"Вход выполнен · сессия до {session.ExpiresAt.ToLocalTime():HH:mm}"); }
        catch (LoginException)
        {
            var deleted = await TryDeleteAsync(token);
            SetStatus(deleted ? "Вход выполнен только на время работы. OS store недоступно" : "Вход только в памяти; удаление прежней записи OS store не подтверждено");
        }
    }
    private async Task<bool> TryDeleteAsync(CancellationToken token)
    { try { await store.DeleteAsync(token); return true; } catch (LoginException) { return false; } }
    private static void ValidateRefresh(string? refresh)
    { if (refresh is null || !System.Text.RegularExpressions.Regex.IsMatch(refresh, "^pr1\\.[A-Za-z0-9_-]{43}$")) throw new LoginException("PLATFORM_RESPONSE_INVALID"); }
    private static void ValidateSession(PlatformSession value) => PlatformClient.ValidateReceipt(value);
    public async Task<string> CreateGrantAsync(string serverId,CancellationToken cancellation)
    {
        if(disposed||!await operation.WaitAsync(0,cancellation))throw new LoginException("LOGIN_IN_PROGRESS");
        try
        {
            var current=session??throw new LoginException("PLATFORM_SESSION_INACTIVE");var generation=Volatile.Read(ref identityGeneration);
            if(current.AccessExpiresAt<=DateTimeOffset.UtcNow)throw new LoginException("PLATFORM_ACCESS_EXPIRED");
            var receipt=await platform.IdentityGrantAsync(current.Access,serverId,cancellation);
            cancellation.ThrowIfCancellationRequested();
            if(disposed||generation!=Volatile.Read(ref identityGeneration)||!ReferenceEquals(current,session))throw new LoginException("PLATFORM_SESSION_CHANGED");
            return receipt.Token;
        }
        finally{operation.Release();}
    }
    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;NotifyIdentityChanged();
        if (active is not null) { try { store.Invalidate(); } catch (LoginException) { } }
        lifetime.Cancel(); active?.Cancel();
        bool acquired = await operation.WaitAsync(TimeSpan.FromSeconds(3));
        session = null; pendingLogout = null; platform.Dispose();
        if (acquired) operation.Release();
    }
}
