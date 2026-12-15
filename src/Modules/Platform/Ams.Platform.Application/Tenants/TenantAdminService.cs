using System.Text.RegularExpressions;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Application.Users;
using Ams.Platform.Domain.Users;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using FluentValidation;

namespace Ams.Platform.Application.Tenants;

/// <summary>A new customer organisation and its first administrator, who must change the temporary password within 72 hours.</summary>
public sealed record CreateTenantRequest(string Code, string Name, string AdminUserName, string AdminDisplayName, string? AdminEmail, string TemporaryPassword);

public sealed record TenantCreated(string Code, int TenantId);

public sealed class CreateTenantRequestValidator : AbstractValidator<CreateTenantRequest>
{
    public CreateTenantRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50).Matches("^[A-Za-z0-9_-]{2,50}$").WithErrorCode("INVALID_TENANT_CODE");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.AdminUserName).NotEmpty().MaximumLength(100).Matches(@"^[A-Za-z0-9._@-]+$").WithErrorCode("INVALID_USER_NAME");
        RuleFor(x => x.AdminDisplayName).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_DISPLAY_NAME");
        RuleFor(x => x.AdminEmail).MaximumLength(256).EmailAddress().When(x => !string.IsNullOrEmpty(x.AdminEmail)).WithErrorCode("INVALID_EMAIL");
        RuleFor(x => x.TemporaryPassword).NotEmpty().MaximumLength(PasswordPolicy.MaximumLength).WithErrorCode("INVALID_PASSWORD");
    }
}

public interface ITenantAdminService
{
    Task<Result<IReadOnlyList<TenantSummary>>> ListAsync(CancellationToken cancellationToken);

    Task<Result<TenantCreated>> CreateAsync(CreateTenantRequest request, CancellationToken cancellationToken);

    Task<Result> SetStatusAsync(string code, bool active, CancellationToken cancellationToken);
}

/// <summary>
/// Platform operator: list, create, suspend and reactivate customer organisations. Operators see counts only;
/// each tenant's counts are read on a connection bound to that tenant, so Row-Level Security stays in force.
/// </summary>
public sealed partial class TenantAdminService(
    ITenantAdminRepository tenants,
    IPasswordService passwords,
    ISecurityEventLogger securityLog,
    IRequestContext requestContext) : ITenantAdminService
{
    public async Task<Result<IReadOnlyList<TenantSummary>>> ListAsync(CancellationToken cancellationToken)
    {
        var list = await tenants.ListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var tenant in list)
        {
            tenant.Usage = await tenants.GetUsageAsync(tenant.TenantId, cancellationToken).ConfigureAwait(false);
        }

        return Result<IReadOnlyList<TenantSummary>>.Success(list);
    }

    public async Task<Result<TenantCreated>> CreateAsync(CreateTenantRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var weak = PasswordRules.Check(request.TemporaryPassword, request.AdminUserName, PasswordPolicy.MinimumLength, "temporaryPassword");
        if (weak.Count > 0)
        {
            return Result<TenantCreated>.Failure(weak);
        }

        var code = request.Code.Trim().ToUpperInvariant();
        var tenantId = await tenants.CreateAsync(code, request.Name.Trim(), cancellationToken).ConfigureAwait(false);
        await tenants.ProvisionAsync(
            tenantId,
            request.AdminUserName.Trim(),
            request.AdminDisplayName.Trim(),
            string.IsNullOrWhiteSpace(request.AdminEmail) ? null : request.AdminEmail.Trim(),
            passwords.Hash(request.TemporaryPassword),
            cancellationToken).ConfigureAwait(false);
        await LogAsync(SecurityEventTypes.TenantCreated, $"Tenant {code} created with administrator {request.AdminUserName.Trim()}", cancellationToken).ConfigureAwait(false);
        return new TenantCreated(code, tenantId);
    }

    public async Task<Result> SetStatusAsync(string code, bool active, CancellationToken cancellationToken)
    {
        var normalized = code?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!TenantCode().IsMatch(normalized))
        {
            return Result.Failure(Error.NotFound("TENANT_NOT_FOUND", "The tenant was not found."));
        }

        await tenants.SetStatusAsync(normalized, active ? (byte)1 : (byte)2, cancellationToken).ConfigureAwait(false);
        await LogAsync(active ? SecurityEventTypes.TenantReactivated : SecurityEventTypes.TenantSuspended, $"Tenant {normalized}", cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    [GeneratedRegex("^[A-Z0-9_-]{2,50}$", RegexOptions.CultureInvariant)]
    private static partial Regex TenantCode();

    private Task LogAsync(string type, string detail, CancellationToken cancellationToken) =>
        securityLog.LogAsync(new SecurityEvent(type, true, requestContext.TenantId, requestContext.UserId, requestContext.UserName, detail), cancellationToken);
}
