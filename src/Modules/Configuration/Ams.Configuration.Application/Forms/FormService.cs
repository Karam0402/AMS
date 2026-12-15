using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Domain.Forms;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Ams.SharedKernel.Security;

namespace Ams.Configuration.Application.Forms;

public interface IFormService
{
    Task<Result<IReadOnlyList<FieldTypeInfo>>> ListFieldTypesAsync(CancellationToken cancellationToken);

    Task<Result<PagedList<FormSummary>>> ListAsync(string? search, int page, int pageSize, CancellationToken cancellationToken);

    Task<Result<FormDetails>> GetAsync(string formCode, CancellationToken cancellationToken);

    Task<Result<FormVersionDefinition>> GetDraftAsync(string formCode, CancellationToken cancellationToken);

    Task<Result<FormVersionDefinition>> GetVersionAsync(string formCode, int versionNo, CancellationToken cancellationToken);

    Task<Result<FormVersionDefinition>> CreateAsync(CreateFormRequest request, CancellationToken cancellationToken);

    Task<Result<DraftSaved>> SaveDraftAsync(string formCode, SaveDraftRequest request, CancellationToken cancellationToken);

    Task<Result<PublishedVersion>> PublishAsync(string formCode, PublishFormRequest request, CancellationToken cancellationToken);
}

public sealed class FormService(IFormRepository forms, ILookupRepository lookups, IPermissionCache permissionCache, IRequestContext requestContext) : IFormService
{
    /// <summary>Largest definition accepted, in characters of JSON.</summary>
    public const int MaxDefinitionLength = 1_000_000;

    private static readonly Error FormNotFound = Error.NotFound("FORM_NOT_FOUND", "The form was not found.");

    public async Task<Result<IReadOnlyList<FieldTypeInfo>>> ListFieldTypesAsync(CancellationToken cancellationToken) =>
        Result<IReadOnlyList<FieldTypeInfo>>.Success(await forms.ListFieldTypesAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<PagedList<FormSummary>>> ListAsync(string? search, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (search?.Length > 100)
        {
            return Error.Validation("SEARCH_TOO_LONG", "Search text can be at most 100 characters.", "search");
        }

        return await forms.ListAsync(search, Math.Max(page, 1), Math.Clamp(pageSize, 1, 200), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<FormDetails>> GetAsync(string formCode, CancellationToken cancellationToken)
    {
        if (!FormCodes.TryNormalize(formCode, out var code))
        {
            return FormNotFound;
        }

        var form = await forms.GetAsync(code, cancellationToken).ConfigureAwait(false);
        return form is null ? FormNotFound : form;
    }

    public async Task<Result<FormVersionDefinition>> GetDraftAsync(string formCode, CancellationToken cancellationToken)
    {
        if (!FormCodes.TryNormalize(formCode, out var code))
        {
            return FormNotFound;
        }

        var draft = await forms.GetVersionAsync(code, VersionSelector.Draft, null, cancellationToken).ConfigureAwait(false);
        return draft is null ? Error.NotFound("NO_DRAFT", "This form has no draft. Saving changes starts a new one.") : draft;
    }

    public async Task<Result<FormVersionDefinition>> GetVersionAsync(string formCode, int versionNo, CancellationToken cancellationToken)
    {
        if (!FormCodes.TryNormalize(formCode, out var code))
        {
            return FormNotFound;
        }

        var version = await forms.GetVersionAsync(code, VersionSelector.Number, versionNo, cancellationToken).ConfigureAwait(false);
        return version is null ? Error.NotFound("VERSION_NOT_FOUND", "That version of the form was not found.") : version;
    }

    public async Task<Result<FormVersionDefinition>> CreateAsync(CreateFormRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var json = (request.Definition ?? FormDefinition.Empty).ToJson();
        if (json.Length > MaxDefinitionLength)
        {
            return Error.Validation("DEFINITION_TOO_LARGE", "The form definition is too large.", "definition");
        }

        await forms.CreateAsync(request.Code, request.Name.Trim(), request.Description?.Trim(), request.Module ?? "General", json, cancellationToken).ConfigureAwait(false);
        var draft = await forms.GetVersionAsync(request.Code, VersionSelector.Draft, null, cancellationToken).ConfigureAwait(false);
        return draft!;
    }

    public async Task<Result<DraftSaved>> SaveDraftAsync(string formCode, SaveDraftRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!FormCodes.TryNormalize(formCode, out var code))
        {
            return FormNotFound;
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

        var json = request.Definition.ToJson();
        if (json.Length > MaxDefinitionLength)
        {
            return Error.Validation("DEFINITION_TOO_LARGE", "The form definition is too large.", "definition");
        }

        return await forms.SaveDraftAsync(code, request.Name.Trim(), request.Description?.Trim(), request.Module ?? "General", json, expected, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PublishedVersion>> PublishAsync(string formCode, PublishFormRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!FormCodes.TryNormalize(formCode, out var code))
        {
            return FormNotFound;
        }

        var draft = await forms.GetVersionAsync(code, VersionSelector.Draft, null, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return await forms.GetAsync(code, cancellationToken).ConfigureAwait(false) is null
                ? FormNotFound
                : Error.Conflict("NO_DRAFT", "There is no draft to publish.");
        }

        if (request.RowVersion is not null && request.RowVersion != draft.RowVersion)
        {
            return Error.Conflict("DRAFT_CHANGED", "Someone else changed this draft. Reload it and try again.");
        }

        var published = await forms.GetVersionAsync(code, VersionSelector.Published, null, cancellationToken).ConfigureAwait(false);
        var lists = (await lookups.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(l => l.IsActive)
            .Select(l => l.Code)
            .ToHashSet(StringComparer.Ordinal);

        var errors = FormDefinitionValidator.Validate(draft.Definition, lists, published?.Definition);
        if (errors.Count > 0)
        {
            return Result<PublishedVersion>.Failure(errors);
        }

        // The draft's row version pins exactly the definition validated above.
        RowVersion.TryDecode(draft.RowVersion, out var rowVersion);
        var result = await forms.PublishAsync(code, rowVersion, cancellationToken).ConfigureAwait(false);

        // The first publish adds the form's record permissions; administrators should get them straight away.
        if (requestContext.TenantId is int tenantId)
        {
            permissionCache.InvalidateTenant(tenantId);
        }

        return result;
    }
}

/// <summary>Form codes are upper-case in storage; URLs may use any case.</summary>
public static class FormCodes
{
    public static bool TryNormalize(string? formCode, out string code)
    {
        code = (formCode ?? string.Empty).Trim().ToUpperInvariant();
        return System.Text.RegularExpressions.Regex.IsMatch(code, FormRules.FormCodePattern);
    }
}
