using System.Diagnostics;
using System.Net;

// Бюджеты common API: без ключей из токенов/логинов, таймеров, очередей и вытеснения активных окон.
internal sealed class CommonRequestRateLimits
{
    internal static readonly object ApiScope = new();
    internal static readonly object CredentialsScope = new();
    internal const int MaximumCounters = 4096;
    internal const int CoarsePerIp = 1024, CredentialsPerIp = 120, AccountPerMinute = 120, TrustedWorldPerMinute = 4096;
    private static readonly long WindowTicks = checked(Stopwatch.Frequency * 60L);
    private readonly object gate = new();
    private readonly Dictionary<BucketKey, Counter> counters = new();
    private readonly string configuredWorld;

    private enum Bucket { CoarseIp, CredentialsIp, Account, TrustedWorld, UntrustedWorldIp }
    private readonly record struct BucketKey(Bucket Kind, string Identity);
    private sealed class Counter
    {
        internal long StartedAt;
        internal int Used;
    }

    internal CommonRequestRateLimits(Guid worldId) => configuredWorld = worldId.ToString("N");
    internal bool TryCoarse(IPAddress? ip) => Take(new(Bucket.CoarseIp, Address(ip)), CoarsePerIp);
    internal bool TryCredentials(IPAddress? ip) => Take(new(Bucket.CredentialsIp, Address(ip)), CredentialsPerIp);
    internal bool TryAccount(Guid validatedAccount) => Take(new(Bucket.Account, validatedAccount.ToString("N")), AccountPerMinute);
    internal bool TryTrustedWorld() => Take(new(Bucket.TrustedWorld, configuredWorld), TrustedWorldPerMinute);
    // Неверные серверные ключи сохраняют прежний предел 120/IP и не расходуют попытки login/accounts.
    internal bool TryUntrustedWorld(IPAddress? ip) => Take(new(Bucket.UntrustedWorldIp, Address(ip)), CredentialsPerIp);

    private static string Address(IPAddress? ip) => ip is null ? "unknown" : (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
    private static bool Expired(Counter counter, long now) => now - counter.StartedAt >= WindowTicks;
    private bool Take(BucketKey key, int limit)
    {
        lock (gate)
        {
            long now = Stopwatch.GetTimestamp();
            if (!counters.TryGetValue(key, out var counter))
            {
                if (counters.Count >= MaximumCounters)
                {
                    var expired = new List<BucketKey>();
                    foreach (var pair in counters) if (Expired(pair.Value, now)) expired.Add(pair.Key);
                    foreach (var old in expired) counters.Remove(old);
                    if (counters.Count >= MaximumCounters) return false;
                }
                counter = new Counter { StartedAt = now };
                counters.Add(key, counter);
            }
            else if (Expired(counter, now))
            {
                counter.StartedAt = now;
                counter.Used = 0;
            }
            if (counter.Used >= limit) return false;
            counter.Used++;
            return true;
        }
    }
}
