namespace DevGame.Launcher;

// UI подписывается отдельно и сам выбирает свой dispatcher; здесь нет зависимости от Avalonia.
public sealed class CatalogCoordinator(ICatalogReader reader, ICatalogClock? clock = null) : IAsyncDisposable
{
    private readonly ICatalogClock clock = clock ?? new CatalogSystemClock();
    private readonly object sync = new();
    private CancellationTokenSource? active;
    private long epoch;
    private bool disposed;
    private CatalogSnapshot? snapshot;
    private string state = "empty";
    private string? error;
    public event Action? Changed;
    public CatalogView View
    {
        get { lock (sync) { return new(state, error, snapshot?.View(clock.Read(), error is not null) ?? []); } }
    }
    public async Task RefreshAsync(CancellationToken cancellation = default)
    {
        CancellationTokenSource linked; long operation;
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (active is not null) return;
            active = linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation); operation = ++epoch; state = "loading"; error = null;
        }
        Changed?.Invoke();
        try
        {
            var received = await reader.RefreshAsync(linked.Token);
            lock (sync) { if (disposed || epoch != operation) return; linked.Token.ThrowIfCancellationRequested(); snapshot = received; state = received.Page.Items.Count == 0 ? "empty" : "ready"; error = null; }
        }
        catch (OperationCanceledException)
        { lock (sync) { if (!disposed && epoch == operation) { state = snapshot is null ? "empty" : "stale"; error = "CATALOG_CANCELLED"; } } }
        catch (CatalogException exception)
        { lock (sync) { if (!disposed && epoch == operation) { state = snapshot is not null ? "stale" : exception.Code is "CATALOG_UNAVAILABLE" or "CATALOG_TIMEOUT" ? "offline" : "error"; error = exception.Code; } } }
        finally
        {
            lock (sync) { if (ReferenceEquals(active, linked)) active = null; } linked.Dispose(); Changed?.Invoke();
        }
    }
    public void Cancel()
    {
        lock (sync) { if (disposed) return; epoch++; active?.Cancel(); state = snapshot is null ? "empty" : "stale"; error = "CATALOG_CANCELLED"; }
        Changed?.Invoke();
    }
    public ValueTask DisposeAsync()
    {
        lock (sync) { if (disposed) return ValueTask.CompletedTask; disposed = true; epoch++; active?.Cancel(); snapshot = null; }
        return ValueTask.CompletedTask;
    }
}
