using System.Threading.RateLimiting;

namespace Ams.Configuration.Application.Endpoints;

/// <summary>Per-organisation, per-endpoint call limits for dynamic endpoints that set rateLimitPerMinute.</summary>
public sealed class DynamicRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(key =>
        RateLimitPartition.GetFixedWindowLimiter(key, k => new FixedWindowRateLimiterOptions
        {
            PermitLimit = int.Parse(k[(k.LastIndexOf('|') + 1)..], System.Globalization.CultureInfo.InvariantCulture),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        }));

    public bool TryAcquire(int tenantId, string endpointCode, int perMinute)
    {
        // The limit is part of the key, so changing it takes effect with a fresh window.
        using var lease = _limiter.AttemptAcquire($"{tenantId}|{endpointCode}|{perMinute}");
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
