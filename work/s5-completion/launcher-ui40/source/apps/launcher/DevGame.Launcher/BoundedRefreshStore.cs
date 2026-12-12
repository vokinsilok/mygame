using System.Text.Json;
using System.Runtime.InteropServices;

namespace DevGame.Launcher;

public sealed record RestoreFence(Guid Generation, bool Enabled);
public interface IRestoreFence
{
    RestoreFence Read();
    RestoreFence Replace(bool enabled, Guid? expected = null);
}
public sealed class FileRestoreFence(string path) : IRestoreFence
{
    private readonly object sync = new();
    public RestoreFence Read()
    {
        lock (sync)
        {
            try
            {
                if (!File.Exists(path)) return Replace(false);
                if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(path) & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite)) != 0)
                    throw new LoginException("SECURE_STORE_FENCE_UNAVAILABLE");
                var value = JsonSerializer.Deserialize<RestoreFence>(File.ReadAllText(path), new JsonSerializerOptions { RespectRequiredConstructorParameters = true })!;
                if (value is null || value.Generation == Guid.Empty) throw new LoginException("SECURE_STORE_FENCE_UNAVAILABLE");
                return value;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            { throw new LoginException("SECURE_STORE_FENCE_UNAVAILABLE"); }
        }
    }
    [DllImport("libc", SetLastError = true)] private static extern int open(string path, int flags);
    [DllImport("libc", SetLastError = true)] private static extern int fsync(int fd);
    [DllImport("libc")] private static extern int close(int fd);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool MoveFileEx(string from, string to, uint flags);
    private static void DurableReplace(string temporary, string target, string directory)
    {
        if (OperatingSystem.IsWindows())
        { if (!MoveFileEx(temporary, target, 9)) throw new IOException(); return; }
        File.Move(temporary, target, true);
        var fd = open(directory, 0);
        if (fd < 0) throw new IOException();
        try { if (fsync(fd) != 0) throw new IOException(); } finally { close(fd); }
    }
    public RestoreFence Replace(bool enabled, Guid? expected = null)
    {
        lock (sync)
        {
            string? temporary = null;
            try
            {
                var previous = expected is null ? null : Read();
                if (expected is not null && previous!.Generation != expected) throw new LoginException("SECURE_STORE_WRITE_CANCELLED");
                var value = new RestoreFence(expected ?? Guid.NewGuid(), enabled);
                var directory = Path.GetDirectoryName(path)!; Directory.CreateDirectory(directory);
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, Options = FileOptions.WriteThrough };
                if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using (var stream = new FileStream(temporary, options))
                { JsonSerializer.Serialize(stream, value); stream.Flush(true); }
                DurableReplace(temporary, path, directory); temporary = null;
                return value;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { throw new LoginException("SECURE_STORE_FENCE_UNAVAILABLE"); }
            finally { if (temporary is not null) { try { File.Delete(temporary); } catch (IOException) { } } }
        }
    }
}

public sealed class BoundedRefreshStore(IRefreshStore native, IRestoreFence fence, TimeSpan? timeout = null) : IRefreshStore
{
    private readonly SemaphoreSlim nativeGate = new(1, 1);
    private readonly TimeSpan wait = timeout ?? TimeSpan.FromSeconds(2);
    private bool disabled;
    private sealed record Envelope(int Version, Guid Generation, string Refresh);
    private RestoreFence ReadFence()
    { try { return fence.Read(); } catch (LoginException) { disabled = true; throw; } }
    private RestoreFence ReplaceFence(bool enabled, Guid? expected = null)
    { try { return fence.Replace(enabled, expected); } catch (LoginException) { disabled = true; throw; } }
    public void Invalidate()
    {
        try { fence.Replace(false); }
        catch (LoginException) { disabled = true; throw; }
    }
    public async Task<string?> ReadAsync(CancellationToken token)
    {
        if (disabled) throw new LoginException("SECURE_STORE_FENCE_UNAVAILABLE");
        var before = ReadFence(); if (!before.Enabled) return null;
        var raw = await RunAsync(() => native.ReadAsync(CancellationToken.None), token);
        var after = ReadFence();
        if (!after.Enabled || before.Generation != after.Generation) return null;
        var value = Parse(raw);
        return value?.Generation == after.Generation ? value.Refresh : null;
    }
    public async Task<string?> ReadForLogoutAsync(CancellationToken token)
    { return Parse(await RunAsync(() => native.ReadAsync(CancellationToken.None), token))?.Refresh; }
    public async Task WriteAsync(string refresh, CancellationToken token)
    {
        if (disabled) throw new LoginException("SECURE_STORE_FENCE_UNAVAILABLE");
        var generation = ReplaceFence(false).Generation;
        var payload = JsonSerializer.Serialize(new Envelope(2, generation, refresh));
        await RunAsync(async () => { await native.WriteAsync(payload, CancellationToken.None); return true; }, token);
        token.ThrowIfCancellationRequested();
        ReplaceFence(true, generation);
    }
    public async Task DeleteAsync(CancellationToken token)
    {
        Invalidate();
        await RunAsync(async () => { await native.DeleteAsync(CancellationToken.None); return true; }, token);
    }
    private async Task<T> RunAsync<T>(Func<Task<T>> action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!await nativeGate.WaitAsync(0, token)) throw new LoginException("SECURE_STORE_BUSY");
        var work = CompleteAsync();
        _ = work.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        try { return await work.WaitAsync(wait, token); }
        catch (TimeoutException) { throw new LoginException("SECURE_STORE_TIMEOUT"); }
        async Task<T> CompleteAsync()
        {
            try { return await action(); }
            finally { nativeGate.Release(); }
        }
        // Поздний exception наблюдается, но UI не ждёт незавершённый native вызов.
    }
    private static Envelope? Parse(string? raw)
    {
        if (raw is null) return null;
        try
        {
            var value = JsonSerializer.Deserialize<Envelope>(raw, new JsonSerializerOptions { RespectRequiredConstructorParameters = true });
            if (value is null || value.Version != 2 || value.Generation == Guid.Empty || value.Refresh is null || !System.Text.RegularExpressions.Regex.IsMatch(value.Refresh, "^pr1\\.[A-Za-z0-9_-]{43}$"))
                throw new LoginException("SECURE_STORE_INVALID");
            return value;
        }
        catch (JsonException) { throw new LoginException("SECURE_STORE_INVALID"); }
    }
}
