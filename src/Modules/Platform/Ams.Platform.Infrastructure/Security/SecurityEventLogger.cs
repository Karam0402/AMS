using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Abstractions;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Http;

namespace Ams.Platform.Infrastructure.Security;

/// <summary>Writes authentication and authorization events to Logging.SecurityEventLog.</summary>
internal sealed class SecurityEventLogger(IStoredProcedureExecutor sp, IRequestContext requestContext, IHttpContextAccessor httpContextAccessor) : ISecurityEventLogger
{
    public Task LogAsync(SecurityEvent securityEvent, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("Logging.usp_SecurityEvent_Insert", new
            {
                EventTenantId = securityEvent.TenantId,
                EventUserId = securityEvent.UserId,
                securityEvent.UserName,
                securityEvent.EventType,
                securityEvent.IsSuccess,
                securityEvent.Detail,
                requestContext.ClientIp,
                UserAgent = httpContextAccessor.HttpContext?.Request.Headers.UserAgent.ToString(),
                EventCorrelationId = requestContext.CorrelationId,
            })
            { SystemScope = true },
            cancellationToken);
}
