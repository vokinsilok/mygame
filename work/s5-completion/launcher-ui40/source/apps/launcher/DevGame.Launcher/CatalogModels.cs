using System.Diagnostics;

namespace DevGame.Launcher;

public sealed class CatalogException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

// Trusted=true разрешён только адаптеру подтверждённого времени и непрерывных часов.
public readonly record struct CatalogTime(double WallSeconds, double MonotonicSeconds, long Epoch, bool Trusted, int MaximumSkewSeconds);
public interface ICatalogClock { CatalogTime Read(); }
public sealed class CatalogSystemClock : ICatalogClock
{
    public CatalogTime Read() => new(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000d, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency, 0, false, 30);
}

public sealed record CatalogMetadata(string Title, string Description, string Theme, bool Visible, bool Pinned, bool Recommended, int Priority, int DisplayOrder);
public sealed record CatalogRelease(long DeploymentGeneration, string ProfileLockRevision, string ProfileLockDigest, string RuntimeReleaseId, string RuntimeReleaseDigest);
public sealed record CatalogStatus(string State, string ObservedState, bool ManualMaintenance, bool Fresh, long? ObservedAt, long? ReceivedAt, long? AgeSecondsAtGeneration, long? ExpiresAt, string Reason);
public sealed record CatalogMeasurement(bool Known, long? Value, string? Source, long? ObservedAt, long? ExpiresAt, string? Reason);
public sealed record CatalogPolicy(string State, long Revision);
// PlayerApiBaseUrl — справочная строка; этот пакет не создаёт из неё клиент или доверенный профиль.
public sealed record CatalogCard(string ServerId, string ProjectId, long ServerRevision, CatalogMetadata Metadata, CatalogStatus Status, CatalogMeasurement Online, CatalogMeasurement Capacity, CatalogMeasurement Queue, CatalogRelease? Approved, CatalogRelease? Observed, string Compatibility, CatalogPolicy TechnicalPolicy, string AvailabilityHint, string PlayerApiBaseUrl);
public sealed record CatalogPage(Guid SnapshotId, long Revision, long GeneratedAt, long ValidUntil, IReadOnlyList<CatalogCard> Items, string? NextCursor);
public sealed record CatalogCardView(CatalogCard Card, string State, string Reason, bool Stale, long? AgeSeconds, CatalogMeasurement Online, CatalogMeasurement Capacity, CatalogMeasurement Queue, string Compatibility, string AvailabilityHint)
{
    public int? PingMilliseconds => null;
}

public sealed record CatalogSnapshot(CatalogPage Page, CatalogTime FirstReceipt, string FirstPageETag)
{
    public IReadOnlyList<CatalogCardView> View(CatalogTime now, bool failed = false)
    {
        var elapsed = now.MonotonicSeconds - FirstReceipt.MonotonicSeconds;
        var wallElapsed = now.WallSeconds - FirstReceipt.WallSeconds;
        var continuous = now.Trusted && FirstReceipt.Trusted && now.Epoch == FirstReceipt.Epoch && elapsed >= 0 && wallElapsed >= 0 && Math.Abs(elapsed - wallElapsed) <= 30 && now.MaximumSkewSeconds is >= 0 and <= 30;
        var ageElapsed = Math.Max(0, Math.Max(elapsed, wallElapsed));
        var snapshotFresh = continuous && now.WallSeconds + now.MaximumSkewSeconds >= Page.GeneratedAt && now.WallSeconds + now.MaximumSkewSeconds < Page.ValidUntil && ageElapsed < Page.ValidUntil - Page.GeneratedAt;
        return Page.Items.Select(card =>
        {
            var fresh = snapshotFresh && card.Status.Fresh && card.Status.ExpiresAt is { } expiry && now.WallSeconds + now.MaximumSkewSeconds < expiry && ageElapsed < expiry - Page.GeneratedAt;
            var reason = !continuous ? "clock_untrusted" : !snapshotFresh ? "stale" : !card.Status.Fresh ? card.Status.Reason : !fresh ? "stale" : card.Status.Reason;
            CatalogMeasurement Metric(CatalogMeasurement metric) => fresh && metric.Known && metric.ExpiresAt is { } end && now.WallSeconds + now.MaximumSkewSeconds < end && ageElapsed < end - Page.GeneratedAt ? metric : new(false, null, null, null, null, !fresh ? reason : metric.Reason ?? "stale");
            var age = card.Status.AgeSecondsAtGeneration is { } original ? (long?)Math.Min(9007199254740991d, original + Math.Ceiling(ageElapsed)) : null;
            return new CatalogCardView(card, fresh ? card.Status.State : "unknown", reason, failed || !snapshotFresh || card.Status.Fresh && !fresh, age, Metric(card.Online), Metric(card.Capacity), Metric(card.Queue), fresh ? card.Compatibility : "unknown", fresh ? card.AvailabilityHint : "unknown");
        }).ToArray();
    }
}

public sealed record CatalogView(string State, string? ErrorCode, IReadOnlyList<CatalogCardView> Items);
