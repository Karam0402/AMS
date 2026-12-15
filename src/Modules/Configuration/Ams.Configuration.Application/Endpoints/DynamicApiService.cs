using System.Text.Json;
using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Domain.Endpoints;
using Ams.Configuration.Domain.Forms;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Ams.SharedKernel.Security;
using Microsoft.Extensions.Caching.Memory;

namespace Ams.Configuration.Application.Endpoints;

/// <summary>A call to /dyn/{code}: what the API layer read from the HTTP request.</summary>
public sealed record DynamicRequest(string EndpointCode, string Method, string? RouteId, IReadOnlyDictionary<string, string?> Query, JsonElement? Body);

public interface IDynamicApiService
{
    Task<Result<DynamicResult>> ExecuteAsync(DynamicRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Runs tenant-designed endpoints. Every call passes the normal pipeline (authentication, tenant context, logging),
/// then: published definition (cached 60 s) → permission Dyn.{code}.Execute → rate limit → optional form check →
/// parameter binding with type conversion → the approved procedure through the standard executor (RLS, error codes, DB log).
/// </summary>
public sealed class DynamicApiService(
    IEndpointRepository endpoints,
    IFormRepository forms,
    ILookupRepository lookups,
    IApprovedProcedureCatalog catalog,
    IDynamicProcedureRunner runner,
    IPermissionProvider permissions,
    DynamicRateLimiter rateLimiter,
    IMemoryCache cache,
    IRequestContext requestContext) : IDynamicApiService
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);
    private static readonly Error NotFound = Error.NotFound("ENDPOINT_NOT_FOUND", "The endpoint was not found.");

    public static string CacheKey(int? tenantId, string code) => $"dyn:{tenantId}:{code}";

    public async Task<Result<DynamicResult>> ExecuteAsync(DynamicRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!EndpointCodes.TryNormalize(request.EndpointCode, out var code) || requestContext.TenantId is not int tenantId || requestContext.UserId is not long userId)
        {
            return NotFound;
        }

        var endpoint = await LoadAsync(tenantId, code, cancellationToken).ConfigureAwait(false);
        if (endpoint is null || !endpoint.IsActive || !string.Equals(endpoint.Definition.Method, request.Method, StringComparison.OrdinalIgnoreCase))
        {
            return NotFound;
        }

        var granted = await permissions.GetPermissionsAsync(tenantId, userId, cancellationToken).ConfigureAwait(false);
        if (!granted.Contains($"Dyn.{code}.Execute"))
        {
            return Error.Forbidden("PERMISSION_DENIED", "You do not have permission for this action.");
        }

        var definition = endpoint.Definition;
        if (definition.RateLimitPerMinute is int perMinute && !rateLimiter.TryAcquire(tenantId, code, perMinute))
        {
            return Error.TooManyRequests("RATE_LIMITED", "Too many calls to this endpoint. Try again in a minute.");
        }

        var registry = await catalog.GetAsync(fresh: false, cancellationToken).ConfigureAwait(false);
        if (!registry.TryGetValue(definition.Procedure, out var procedure) || !procedure.IsAvailable)
        {
            return Error.Failure("PROCEDURE_UNAVAILABLE", "This endpoint is temporarily unavailable. Ask an administrator to check it.");
        }

        var body = request.Body;
        if (definition.FormCode is not null)
        {
            var checkedBody = await CheckAgainstFormAsync(definition.FormCode, body, cancellationToken).ConfigureAwait(false);
            if (checkedBody.IsFailure)
            {
                return Result<DynamicResult>.Failure(checkedBody.Errors);
            }

            body = checkedBody.Value;
        }

        var (parameters, errors) = ParameterBinder.Bind(definition, procedure, request.RouteId, request.Query, body);
        if (errors.Count > 0)
        {
            return Result<DynamicResult>.Failure(errors);
        }

        var result = await runner.RunAsync(procedure.Name, procedure.ResultShape, parameters, cancellationToken).ConfigureAwait(false);
        return result.Found ? result : Error.NotFound("NOT_FOUND", "Nothing was found.");
    }

    private async Task<EndpointVersionDefinition?> LoadAsync(int tenantId, string code, CancellationToken cancellationToken)
    {
        var key = CacheKey(tenantId, code);
        if (cache.TryGetValue(key, out EndpointVersionDefinition? cached))
        {
            return cached;
        }

        var endpoint = await endpoints.GetVersionAsync(code, VersionSelector.Published, null, cancellationToken).ConfigureAwait(false);
        cache.Set(key, endpoint, Lifetime);
        return endpoint;
    }

    private async Task<Result<JsonElement?>> CheckAgainstFormAsync(string formCode, JsonElement? body, CancellationToken cancellationToken)
    {
        var form = await forms.GetVersionAsync(formCode, VersionSelector.Published, null, cancellationToken).ConfigureAwait(false);
        if (form is null)
        {
            return Error.Failure("PROCEDURE_UNAVAILABLE", "This endpoint's form is no longer published.");
        }

        var lookupItems = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (var listCode in form.Definition.Fields.Where(f => !f.Hidden && f.LookupList is not null).Select(f => f.LookupList!).Distinct(StringComparer.Ordinal))
        {
            var list = await lookups.GetAsync(listCode, cancellationToken).ConfigureAwait(false);
            lookupItems[listCode] = list is { IsActive: true } ? list.Items.Where(i => i.IsActive).Select(i => i.Code).ToHashSet(StringComparer.Ordinal) : new HashSet<string>();
        }

        var checkedData = RecordDataValidator.Validate(form.Definition, body ?? default, lookupItems, null);
        if (!checkedData.IsValid)
        {
            return Result<JsonElement?>.Failure(checkedData.Errors);
        }

        using var document = JsonDocument.Parse(checkedData.Data.ToJsonString());
        return (JsonElement?)document.RootElement.Clone();
    }
}
