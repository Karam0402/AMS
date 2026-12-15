using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Domain.Endpoints;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Ams.SharedKernel.Security;
using Microsoft.Extensions.Caching.Memory;

namespace Ams.Configuration.Application.Endpoints;

public interface IEndpointService
{
    Task<Result<IReadOnlyList<ApprovedProcedure>>> ListProceduresAsync(CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<EndpointSummary>>> ListAsync(CancellationToken cancellationToken);

    Task<Result<EndpointDetails>> GetAsync(string endpointCode, CancellationToken cancellationToken);

    Task<Result<EndpointVersionDefinition>> GetDraftAsync(string endpointCode, CancellationToken cancellationToken);

    Task<Result<EndpointVersionDefinition>> CreateAsync(CreateEndpointRequest request, CancellationToken cancellationToken);

    Task<Result<DraftSaved>> SaveDraftAsync(string endpointCode, SaveEndpointDraftRequest request, CancellationToken cancellationToken);

    Task<Result<PublishedVersion>> PublishAsync(string endpointCode, PublishEndpointRequest request, CancellationToken cancellationToken);
}

/// <summary>Designing dynamic endpoints: drafts are free-form; publishing checks them against the approved procedure registry.</summary>
public sealed class EndpointService(
    IEndpointRepository endpoints,
    IFormRepository forms,
    IApprovedProcedureCatalog catalog,
    IPermissionCache permissionCache,
    IMemoryCache cache,
    IRequestContext requestContext) : IEndpointService
{
    private static readonly Error NotFound = Error.NotFound("ENDPOINT_NOT_FOUND", "The endpoint was not found.");

    public async Task<Result<IReadOnlyList<ApprovedProcedure>>> ListProceduresAsync(CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ApprovedProcedure>>.Success((await catalog.GetAsync(fresh: true, cancellationToken).ConfigureAwait(false)).Values.OrderBy(p => p.Name, StringComparer.Ordinal).ToList());

    public async Task<Result<IReadOnlyList<EndpointSummary>>> ListAsync(CancellationToken cancellationToken) =>
        Result<IReadOnlyList<EndpointSummary>>.Success(await endpoints.ListAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<EndpointDetails>> GetAsync(string endpointCode, CancellationToken cancellationToken)
    {
        if (!EndpointCodes.TryNormalize(endpointCode, out var code))
        {
            return NotFound;
        }

        var endpoint = await endpoints.GetAsync(code, cancellationToken).ConfigureAwait(false);
        return endpoint is null ? NotFound : endpoint;
    }

    public async Task<Result<EndpointVersionDefinition>> GetDraftAsync(string endpointCode, CancellationToken cancellationToken)
    {
        if (!EndpointCodes.TryNormalize(endpointCode, out var code))
        {
            return NotFound;
        }

        var draft = await endpoints.GetVersionAsync(code, VersionSelector.Draft, null, cancellationToken).ConfigureAwait(false);
        return draft is null ? Error.NotFound("NO_DRAFT", "This endpoint has no draft. Saving changes starts a new one.") : draft;
    }

    public async Task<Result<EndpointVersionDefinition>> CreateAsync(CreateEndpointRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await endpoints.CreateAsync(request.Code, request.Name.Trim(), request.Description?.Trim(), (request.Definition ?? EndpointDefinition.Empty).ToJson(), cancellationToken).ConfigureAwait(false);
        return (await endpoints.GetVersionAsync(request.Code, VersionSelector.Draft, null, cancellationToken).ConfigureAwait(false))!;
    }

    public async Task<Result<DraftSaved>> SaveDraftAsync(string endpointCode, SaveEndpointDraftRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!EndpointCodes.TryNormalize(endpointCode, out var code))
        {
            return NotFound;
        }

        byte[]? expected = null;
        if (request.RowVersion is not null)
        {
            if (!RowVersion.TryDecode(request.RowVersion, out var decoded))
            {
                return Error.Validation("INVALID_ROW_VERSION", "rowVersion is not valid.", "rowVersion");
            }

            expected = decoded;
        }

        var saved = await endpoints.SaveDraftAsync(code, request.Name.Trim(), request.Description?.Trim(), request.IsActive ?? true, request.Definition.ToJson(), expected, cancellationToken).ConfigureAwait(false);
        ForgetPublished(code); // switching an endpoint off applies at once
        return saved;
    }

    public async Task<Result<PublishedVersion>> PublishAsync(string endpointCode, PublishEndpointRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!EndpointCodes.TryNormalize(endpointCode, out var code))
        {
            return NotFound;
        }

        var draft = await endpoints.GetVersionAsync(code, VersionSelector.Draft, null, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return await endpoints.GetAsync(code, cancellationToken).ConfigureAwait(false) is null
                ? NotFound
                : Error.Conflict("NO_DRAFT", "There is no draft to publish.");
        }

        if (request.RowVersion is not null && request.RowVersion != draft.RowVersion)
        {
            return Error.Conflict("DRAFT_CHANGED", "Someone else changed this draft. Reload it and try again.");
        }

        var registry = await catalog.GetAsync(fresh: true, cancellationToken).ConfigureAwait(false);
        var publishedForms = new HashSet<string>(StringComparer.Ordinal);
        if (draft.Definition.FormCode is { } formCode
            && await forms.GetVersionAsync(formCode, VersionSelector.Published, null, cancellationToken).ConfigureAwait(false) is not null)
        {
            publishedForms.Add(formCode);
        }

        var errors = EndpointDefinitionValidator.Validate(draft.Definition, registry, publishedForms);
        if (errors.Count > 0)
        {
            return Result<PublishedVersion>.Failure(errors);
        }

        RowVersion.TryDecode(draft.RowVersion, out var rowVersion);
        var published = await endpoints.PublishAsync(code, rowVersion, cancellationToken).ConfigureAwait(false);
        ForgetPublished(code);
        if (requestContext.TenantId is int tenantId)
        {
            permissionCache.InvalidateTenant(tenantId); // first publish adds Dyn.{code}.Execute
        }

        return published;
    }

    private void ForgetPublished(string code) => cache.Remove(DynamicApiService.CacheKey(requestContext.TenantId, code));
}
