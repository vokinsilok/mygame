using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace DevGame.Launcher;

public sealed record CatalogEndpoint(Uri BaseUri, string Environment, string? TestCaPem = null, bool LocalTest = false)
{
    public void Validate()
    {
        if (BaseUri is null || !BaseUri.IsAbsoluteUri || BaseUri.Scheme != "https" || BaseUri.AbsolutePath != "/" || BaseUri.Query != "" || BaseUri.Fragment != "" || BaseUri.UserInfo != "" || Environment is not ("dev" or "test" or "staging" or "prod") || TestCaPem is not null && !(LocalTest && Environment == "test" && BaseUri.Host == "127.0.0.1") || LocalTest && Environment != "test") throw new CatalogException("CATALOG_CONFIG_INVALID");
    }
}

public interface ICatalogReader { Task<CatalogSnapshot> RefreshAsync(CancellationToken cancellation = default); }

public sealed class CatalogClient : ICatalogReader, IDisposable
{
    private readonly HttpClient http;
    private readonly CatalogEndpoint endpoint;
    private readonly ICatalogClock clock;
    private readonly X509Certificate2? root;
    private readonly SemaphoreSlim gate = new(1, 1);
    private long lastRequest;
    private CatalogSnapshot? cached;
    private bool disposed;
    public CatalogClient(CatalogEndpoint endpoint, ICatalogClock? clock = null)
    {
        endpoint.Validate(); this.endpoint = endpoint; this.clock = clock ?? new CatalogSystemClock();
        var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None, ConnectTimeout = TimeSpan.FromSeconds(3), MaxConnectionsPerServer = 1, MaxResponseHeadersLength = 16 };
        if (endpoint.TestCaPem is not null)
        {
            root = X509Certificate2.CreateFromPem(endpoint.TestCaPem);
            handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, errors) =>
            {
                if (certificate is null || (errors & (SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateNotAvailable)) != 0) return false;
                using var chain = new X509Chain(); chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust; chain.ChainPolicy.CustomTrustStore.Add(root); chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck; chain.ChainPolicy.DisableCertificateDownloads = true; chain.ChainPolicy.ApplicationPolicy.Add(new("1.3.6.1.5.5.7.3.1"));
                using var leaf = new X509Certificate2(certificate);
                return chain.Build(leaf) && CryptographicOperations.FixedTimeEquals(chain.ChainElements[^1].Certificate.GetCertHash(HashAlgorithmName.SHA256), root.GetCertHash(HashAlgorithmName.SHA256));
            };
        }
        http = new(handler) { BaseAddress = endpoint.BaseUri, Timeout = Timeout.InfiniteTimeSpan };
    }
    public async Task<CatalogSnapshot> RefreshAsync(CancellationToken cancellation = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!await gate.WaitAsync(0, cancellation)) throw new CatalogException("CATALOG_BUSY");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation); deadline.CancelAfter(TimeSpan.FromSeconds(27));
        try
        {
            var restarted = false; var retriedRate = false;
            while (true)
            {
                CatalogPage? first = null; CatalogTime receipt = default; string? firstETag = null; string? cursor = null;
                var items = new List<CatalogCard>(); var ids = new HashSet<string>(StringComparer.Ordinal); var cursors = new HashSet<string>(StringComparer.Ordinal); var totalBytes = 0;
                try
                {
                    for (var pages = 0; pages < 200; pages++)
                    {
                        var conditional = cursor is null ? cached?.FirstPageETag : null;
                        var response = await ReadAsync(cursor, conditional, deadline.Token);
                        if (response.Status == 304)
                        {
                            if (cached is null || cursor is not null || response.ETag != cached.FirstPageETag) throw CatalogSchema.Invalid();
                            deadline.Token.ThrowIfCancellationRequested();
                            return cached;
                        }
                        if (response.Status != 200)
                        {
                            using var errorJson = Parse(response.Body); var error = CatalogSchema.Error(errorJson.RootElement, response.Status);
                            if (response.Status == 429 && error.Retryable && !retriedRate && response.RetryAfter == 5)
                            { retriedRate = true; await Task.Delay(TimeSpan.FromSeconds(5), deadline.Token); throw new RestartTraversalException(); }
                            if (response.Status == 409 && error.Code == "CURSOR_EXPIRED" && cursor is not null && !restarted)
                            { restarted = true; throw new RestartTraversalException(); }
                            throw new CatalogException(error.Code);
                        }
                        totalBytes += response.Body.Length; if (totalBytes > 2 * 1024 * 1024) throw new CatalogException("CATALOG_RESPONSE_TOO_LARGE");
                        using var json = Parse(response.Body); var page = CatalogSchema.Page(json.RootElement, endpoint.Environment, 50);
                        if (first is null)
                        {
                            if (cached?.Page.SnapshotId == page.SnapshotId && (cached.FirstPageETag != response.ETag || cached.Page.Revision != page.Revision || cached.Page.GeneratedAt != page.GeneratedAt || cached.Page.ValidUntil != page.ValidUntil)) throw CatalogSchema.Invalid();
                            first = page; receipt = clock.Read(); firstETag = response.ETag;
                        }
                        else if (page.SnapshotId != first.SnapshotId || page.Revision != first.Revision || page.GeneratedAt != first.GeneratedAt || page.ValidUntil != first.ValidUntil) throw CatalogSchema.Invalid();
                        foreach (var card in page.Items) { if (!ids.Add(card.ServerId) || items.Count >= 200) throw CatalogSchema.Invalid(); items.Add(card); }
                        if (page.NextCursor is null)
                        {
                            deadline.Token.ThrowIfCancellationRequested();
                            var firstReceipt = cached?.Page.SnapshotId == first.SnapshotId ? cached.FirstReceipt : receipt;
                            cached = new(first with { Items = items.AsReadOnly() }, firstReceipt, firstETag!); return cached;
                        }
                        if (!cursors.Add(page.NextCursor)) throw CatalogSchema.Invalid(); cursor = page.NextCursor;
                    }
                    throw new CatalogException("CATALOG_PAGE_LIMIT");
                }
                catch (RestartTraversalException) { }
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { throw new CatalogException("CATALOG_TIMEOUT"); }
        catch (Exception e) when (e is HttpRequestException or IOException) { throw new CatalogException("CATALOG_UNAVAILABLE"); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException or DecoderFallbackException or OverflowException) { throw CatalogSchema.Invalid(); }
        finally { gate.Release(); }
    }
    private static JsonDocument Parse(byte[] bytes)
    { _ = new UTF8Encoding(false, true).GetString(bytes); return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 }); }
    private async Task<Response> ReadAsync(string? cursor, string? etag, CancellationToken token)
    {
        var since = lastRequest == 0 ? 5 : Stopwatch.GetElapsedTime(lastRequest).TotalSeconds;
        if (since < 5) await Task.Delay(TimeSpan.FromSeconds(5 - since), token);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(5));
        using var request = new HttpRequestMessage(HttpMethod.Get, "registry/v1/servers?limit=50" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)));
        request.Headers.Accept.ParseAdd("application/json"); if (etag is not null) request.Headers.TryAddWithoutValidation("If-None-Match", etag);
        lastRequest = Stopwatch.GetTimestamp();
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        var status = (int)response.StatusCode;
        var tag = response.Headers.ETag;
        if (response.Content.Headers.ContentLength > 262144) throw new CatalogException("CATALOG_RESPONSE_TOO_LARGE");
        if (response.Content.Headers.ContentEncoding.Count != 0) throw CatalogSchema.Invalid();
        await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token); using var bytes = new MemoryStream(); var chunk = new byte[4096]; int count;
        while ((count = await stream.ReadAsync(chunk, deadline.Token)) > 0) { if (bytes.Length + count > 262144) throw new CatalogException("CATALOG_RESPONSE_TOO_LARGE"); bytes.Write(chunk, 0, count); }
        var body = bytes.ToArray();
        if (status is 200 or 304)
        {
            var control = response.Headers.CacheControl;
            if (control?.Public != true || control.MaxAge != TimeSpan.FromSeconds(5) || !control.MustRevalidate || control.Extensions.Count != 0 || tag is null || tag.IsWeak || !CatalogSchema.Matches(tag.Tag, "^\"[0-9a-f]{64}\"$")) throw CatalogSchema.Invalid();
            if (status == 304 && body.Length != 0) throw CatalogSchema.Invalid();
            if (status == 200 && tag.Tag != "\"" + Convert.ToHexStringLower(SHA256.HashData(body)) + "\"") throw CatalogSchema.Invalid();
        }
        else if (response.Headers.CacheControl?.NoStore != true) throw CatalogSchema.Invalid();
        if (status != 304 && (response.Content.Headers.ContentType?.MediaType != "application/json" || response.Content.Headers.ContentType.CharSet is { } charset && !charset.Equals("utf-8", StringComparison.OrdinalIgnoreCase))) throw CatalogSchema.Invalid();
        return new(status, body, tag?.ToString(), response.Headers.RetryAfter?.Delta?.TotalSeconds);
    }
    private sealed class RestartTraversalException : Exception;
    private sealed record Response(int Status, byte[] Body, string? ETag, double? RetryAfter);
    public void Dispose() { if (disposed) return; disposed = true; http.Dispose(); root?.Dispose(); }
}
