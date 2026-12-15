namespace Ams.SharedKernel.Context;

/// <summary>
/// Who is calling and for which tenant. Filled from the signed JWT by the web layer;
/// the data layer copies it into SQL Server SESSION_CONTEXT for Row-Level Security.
/// </summary>
public interface IRequestContext
{
    string CorrelationId { get; }

    int? TenantId { get; }

    long? UserId { get; }

    string? UserName { get; }

    string? ClientIp { get; }

    bool IsAuthenticated => UserId.HasValue;
}

/// <summary>Write side of the request context, used only by infrastructure (middleware, login flow).</summary>
public interface IRequestContextSetter
{
    void SetCorrelationId(string correlationId);

    void SetCaller(int tenantId, long? userId, string? userName);

    void SetClientIp(string? clientIp);
}
