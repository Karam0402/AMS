using Ams.SharedKernel.Context;
using Ams.SharedKernel.Logging;

namespace Ams.Infrastructure.Web.Context;

/// <summary>Scoped per request. Filled by middleware from the correlation header and the validated JWT.</summary>
public sealed class RequestContext : IRequestContext, IRequestContextSetter, IApiCallInfo
{
    public string CorrelationId { get; private set; } = Guid.NewGuid().ToString("N");

    public int? TenantId { get; private set; }

    public long? UserId { get; private set; }

    public string? UserName { get; private set; }

    public string? ClientIp { get; private set; }

    public string? UserAgent { get; private set; }

    public string? ApiIdentifier { get; internal set; }

    public string? Module { get; internal set; }

    public void SetCorrelationId(string correlationId) => CorrelationId = correlationId;

    public void SetCaller(int tenantId, long? userId, string? userName)
    {
        if (TenantId.HasValue && TenantId != tenantId)
        {
            throw new InvalidOperationException("The tenant of a request cannot change once set.");
        }

        TenantId = tenantId;
        UserId = userId;
        UserName = userName;
    }

    public void SetClientIp(string? clientIp) => ClientIp = clientIp;

    public void SetUserAgent(string? userAgent) =>
        UserAgent = string.IsNullOrWhiteSpace(userAgent) ? null : userAgent.Length > 300 ? userAgent[..300] : userAgent;
}
