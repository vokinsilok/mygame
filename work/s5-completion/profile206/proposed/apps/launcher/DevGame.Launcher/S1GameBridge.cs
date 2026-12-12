using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using DevGame.Compatibility;

namespace DevGame.Launcher;

// Секреты передаются исключительно через перенаправленный stdin дочернего процесса.
public sealed class S1GameBridge(S1PlatformClient platform,Action<string> status) : IAsyncDisposable
{
    private Process? game;
    private readonly string nonce=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly SemaphoreSlim writer=new(1,1);
    private readonly CancellationTokenSource lifetime=new();
    private DateTime lastPong=DateTime.UtcNow;
    private enum BootstrapState { AwaitingBootstrap, Ready, Expired }
    private readonly object bootstrapGate=new();
    private readonly Stopwatch bootstrapClock=new();
    private BootstrapState bootstrapState=BootstrapState.AwaitingBootstrap;
    private S1Lease? lease;
    private Task? reader;
    private Task? heartbeat;
    private string? launchedProfileRevision;
    public bool Running=>game is {HasExited:false};
    internal async Task StartVerified(VerifiedInstallHandle install)
    {
        await install.RevalidateAsync();
        var pin=install.PinUseLease();
        try { await Start(install.Entrypoint,install.Compatibility.ProfileRevision); }
        catch { if(game is {HasExited:false}) { _=HoldUntilExit(game,pin); await Stop(); } else pin.Dispose(); throw; }
        _=HoldUntilExit(game!,pin);
    }
    private static async Task HoldUntilExit(Process child,InstallUseLeasePin pin)
    {
        try {await child.WaitForExitAsync();}
        finally {pin.Dispose();}
    }
    public async Task Start(string executable,string? expectedProfileRevision=null)
    {
        if(Running) throw new InvalidOperationException("Игра уже работает");
        if(!Path.IsPathFullyQualified(executable) || !File.Exists(executable)) throw new InvalidOperationException("Укажите полный путь к сборке игры в DEVGAME_CLIENT_EXECUTABLE");
        if(platform.Access is null) throw new InvalidOperationException("Сначала войдите");
        if(expectedProfileRevision is not null && GameplayProfileCompatibility.Find(expectedProfileRevision) is null) throw new InvalidOperationException("PROFILE_INCOMPATIBLE");
        launchedProfileRevision=expectedProfileRevision;
        var info=new ProcessStartInfo(executable) {UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(executable)!};
        info.ArgumentList.Add("--s1-client");
        if(expectedProfileRevision=="s4.0.0-dev"||expectedProfileRevision=="s5.0.0-dev")info.ArgumentList.Add("--s4-world");
        info.ArgumentList.Add("-logFile");
        info.ArgumentList.Add("-");
        info.Environment.Remove("DEVGAME_WORLD_KEY");
        info.Environment.Remove("DEVGAME_SERVER_KEY");
        info.Environment.Remove("DEVGAME_WORLD_DATABASE");
        info.Environment.Remove("DEVGAME_PLATFORM_DB");
        info.Environment.Remove("DEVGAME_WORLD_DB");
        lastPong=DateTime.UtcNow;
        lock(bootstrapGate) { bootstrapState=BootstrapState.AwaitingBootstrap; bootstrapClock.Restart(); }
        game=Process.Start(info) ?? throw new InvalidOperationException("Игра не запущена");
        game.Exited+=(_,_)=>status("Игра завершена");
        game.EnableRaisingEvents=true;
        // stderr не сохраняется: Unity/плагины могут случайно вывести чувствительные данные.
        game.ErrorDataReceived+=(_,_)=>{}; game.BeginErrorReadLine();
        await Write(new {kind="bootstrap",nonce,common_url=platform.BaseUri.ToString()});
        heartbeat=Heartbeat(); reader=Read();
    }
    private BootstrapState ObserveBootstrap(string? kind=null)
    {
        lock(bootstrapGate) {
            if(bootstrapState==BootstrapState.AwaitingBootstrap) {
                if(bootstrapClock.Elapsed>=TimeSpan.FromSeconds(30)) bootstrapState=BootstrapState.Expired;
                else if(kind is "catalog" or "pong") {
                    lastPong=DateTime.UtcNow;
                    bootstrapState=BootstrapState.Ready;
                }
            }
            return bootstrapState;
        }
    }
    private async Task Write(object value)
    {
        await writer.WaitAsync();
        try { if(game is {HasExited:false}) { await game.StandardInput.WriteLineAsync(JsonSerializer.Serialize(value,S1PlatformClient.Json)); await game.StandardInput.FlushAsync(); } }
        finally {writer.Release();}
    }
    private async Task Read()
    {
        try {
            while(game is {HasExited:false} && !lifetime.IsCancellationRequested)
            {
                var line=await game.StandardOutput.ReadLineAsync(lifetime.Token); if(line is null) break;
                if(line.Length>16_384 || !line.StartsWith('{')) continue;
                JsonDocument data; try { data=JsonDocument.Parse(line); } catch(JsonException) {continue;}
                using(data) {
                    var root=data.RootElement;
                    if(!root.TryGetProperty("nonce",out var n) || n.GetString()!=nonce || !root.TryGetProperty("kind",out var k)) continue;
                    var bootstrap=ObserveBootstrap(k.GetString());
                    if(bootstrap==BootstrapState.Expired) { await Stop(); break; }
                    if(bootstrap!=BootstrapState.Ready) continue;
                    switch(k.GetString()) {
                        case "pong": lastPong=DateTime.UtcNow; break;
                        case "catalog":
                            try { var catalog=await platform.Catalog(); await Write(new {kind="catalog",nonce,servers=catalog.Servers}); }
                            catch(Exception e) when(e is HttpRequestException or InvalidOperationException or TaskCanceledException) { await Write(new {kind="error",nonce,error="PLATFORM_UNAVAILABLE"}); }
                            break;
                        case "select":
                            try {
                                var id=root.GetProperty("server_id").GetString()!;
                                var server=(await platform.Catalog()).Servers.Single(s=>s.ServerId==id);
                                if(server.ProtocolVersion!=GameplayProfileCompatibility.Protocol || GameplayProfileCompatibility.Find(server.ProfileVersion) is null || launchedProfileRevision is not null && server.ProfileVersion!=launchedProfileRevision) throw new InvalidOperationException("PROFILE_INCOMPATIBLE");
                                lease=await platform.Issue(id);
                                await Write(new {kind="admission",nonce,lease.AccountId,lease.ServerId,lease.SessionId,lease.Generation,lease.ExpiresAt,lease.Ticket,server.Host,server.Port,server.ProfileVersion});
                                status("Вход в выбранный мир разрешён");
                            } catch(Exception e) when(e is HttpRequestException or InvalidOperationException or TaskCanceledException) { await Write(new {kind="error",nonce,error=e is InvalidOperationException ? e.Message : "PLATFORM_UNAVAILABLE"}); status("Вход в мир не выполнен"); }
                            break;
                    }
                }
            }
        } catch(Exception e) when(e is IOException or OperationCanceledException or InvalidOperationException) { }
        finally { await Revoke(); status("Связь с игрой завершена"); }
    }
    private async Task Heartbeat()
    {
        try { while(Running && !lifetime.IsCancellationRequested) { await Task.Delay(2000,lifetime.Token); var bootstrap=ObserveBootstrap(); if(bootstrap==BootstrapState.Expired || (bootstrap==BootstrapState.Ready && DateTime.UtcNow-lastPong>TimeSpan.FromSeconds(10))) { await Stop(); break; } await Write(new {kind="ping",nonce}); } }
        catch(Exception e) when(e is IOException or OperationCanceledException or InvalidOperationException) { await Revoke(); }
    }
    private async Task Revoke() { var current=lease; lease=null; if(current is not null) try {await platform.Revoke(current);} catch(Exception e) when(e is HttpRequestException or InvalidOperationException or TaskCanceledException) {} }
    public async Task Stop()
    {
        try {
            if(Running) {
                try {
                    await Write(new {kind="stop",nonce});
                    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await game!.WaitForExitAsync(timeout.Token);
                } catch(Exception e) when(e is IOException or InvalidOperationException or OperationCanceledException) { }
                if(Running) {game!.Kill(true);await game.WaitForExitAsync();}
            }
        } finally {await Revoke();}
    }
    public async ValueTask DisposeAsync() { await Stop(); lifetime.Cancel(); if(reader is not null) await reader; if(heartbeat is not null) await heartbeat; game?.Dispose(); lifetime.Dispose(); }
}
