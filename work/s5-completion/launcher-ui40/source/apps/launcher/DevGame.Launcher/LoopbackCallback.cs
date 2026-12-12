using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DevGame.Launcher;

public sealed record CallbackResult(string Code, string State, string Issuer, bool Denied);
public sealed class LoopbackCallback : IAsyncDisposable
{
    private WebApplication? server;
    private string? expectedState;
    private readonly string issuer;
    private readonly TaskCompletionSource<CallbackResult> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int invalid;
    private int accepted;
    public int Port { get; private set; }
    public LoopbackCallback(string issuer) { this.issuer = issuer; }

    public async Task StartAsync(CancellationToken cancellation, int port = 0)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], EnvironmentName = "Production" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestLineSize = 8192;
            options.Limits.MaxRequestHeadersTotalSize = 8192;
            options.Limits.MaxRequestHeaderCount = 24;
            options.Limits.MaxRequestBodySize = 0;
            options.Limits.MaxConcurrentConnections = 8;
            options.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(2);
            options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(3);
            options.Listen(IPAddress.Loopback, port);
        });
        server = builder.Build();
        server.Run(HandleAsync);
        try
        {
            await server.StartAsync(cancellation);
            var addresses = server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses;
            Port = new Uri(addresses.Single()).Port;
            if (Port < 1024) throw new LoginException("LOGIN_BIND_FAILED");
        }
        catch { await server.DisposeAsync(); server = null; throw new LoginException("LOGIN_BIND_FAILED"); }
    }
    public void Arm(string state)
    {
        if (expectedState is not null || state.Length != 43) throw new LoginException("LOGIN_INVALID_STATE");
        expectedState = state;
    }
    public async Task<CallbackResult> WaitAsync(CancellationToken cancellation) => await result.Task.WaitAsync(cancellation);
    private async Task HandleAsync(HttpContext context)
    {
        var r = context.Request;
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        bool valid = expectedState is not null && Volatile.Read(ref accepted) == 0 && r.Method == "GET"
            && r.Path.Value == "/oidc/callback" && r.Host.Value == $"127.0.0.1:{Port}"
            && r.QueryString.Value?.Length <= 8192
            && r.HttpContext.Features.Get<IHttpRequestFeature>()?.RawTarget?.Split('?')[0] == "/oidc/callback";
        var q = r.Query;
        valid &= q.All(p => p.Value.Count == 1 && p.Key is "state" or "code" or "error" or "iss" or "session_state" or "error_description");
        var state = q["state"].ToString();
        valid &= state.Length == 43 && expectedState is not null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(state), Encoding.ASCII.GetBytes(expectedState));
        valid &= q["iss"].ToString() == issuer && q.ContainsKey("code") != q.ContainsKey("error");
        var code = q["code"].ToString();
        valid &= q.ContainsKey("error") ? q["error"].ToString().Length is > 0 and <= 128 : code.Length is > 0 and <= 4096;
        if (!valid || Interlocked.CompareExchange(ref accepted, 1, 0) != 0)
        {
            context.Response.StatusCode = 400;
            if (Interlocked.Increment(ref invalid) >= 32) result.TrySetException(new LoginException("LOGIN_INVALID_CALLBACK"));
            await context.Response.WriteAsync("Некорректный запрос входа.", context.RequestAborted);
            return;
        }
        result.TrySetResult(new(code, state, issuer, q.ContainsKey("error")));
        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.WriteAsync("<!doctype html><html lang=ru><meta charset=utf-8><title>DevGame</title><p>Ответ получен. Вернитесь в лаунчер.</p></html>", context.RequestAborted);
    }
    public async ValueTask DisposeAsync()
    {
        result.TrySetCanceled(); expectedState = null;
        if (server is not null)
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await server.StopAsync(stop.Token); await server.DisposeAsync(); server = null;
        }
    }
}
