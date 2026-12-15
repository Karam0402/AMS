using System.Text.Json;
using System.Text.Json.Nodes;
using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Application.Forms;
using Ams.Configuration.Domain.Forms;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Results;
using Ams.SharedKernel.Security;

namespace Ams.Configuration.Application.Records;

public interface IRecordService
{
    Task<Result<FormVersionDefinition>> GetPublishedDefinitionAsync(string formCode, CancellationToken cancellationToken);

    Task<Result<PagedList<FormRecord>>> ListAsync(string formCode, string? search, int page, int pageSize, CancellationToken cancellationToken);

    Task<Result<FormRecord>> GetAsync(string formCode, Guid recordId, CancellationToken cancellationToken);

    Task<Result<FormRecord>> CreateAsync(string formCode, SaveRecordRequest request, CancellationToken cancellationToken);

    Task<Result<FormRecord>> UpdateAsync(string formCode, Guid recordId, SaveRecordRequest request, CancellationToken cancellationToken);

    Task<Result> DeleteAsync(string formCode, Guid recordId, string? rowVersion, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<FormRecordChange>>> HistoryAsync(string formCode, Guid recordId, CancellationToken cancellationToken);
}

/// <summary>
/// Records of published forms. Each form has its own permissions (Form.{CODE}.View, Create, Edit, Delete),
/// created when it is first published, so access can be granted form by form.
/// </summary>
public sealed class RecordService(
    IFormRepository forms,
    ILookupRepository lookups,
    IRecordRepository records,
    IPermissionProvider permissions,
    IRequestContext requestContext) : IRecordService
{
    private static readonly Error FormNotFound = Error.NotFound("FORM_NOT_FOUND", "The form was not found or has not been published yet.");
    private static readonly Error RecordNotFound = Error.NotFound("RECORD_NOT_FOUND", "The record was not found.");

    public async Task<Result<FormVersionDefinition>> GetPublishedDefinitionAsync(string formCode, CancellationToken cancellationToken)
    {
        if (!FormCodes.TryNormalize(formCode, out var code))
        {
            return FormNotFound;
        }

        // Designers and anyone who may view the form's records can load its layout.
        var granted = await GrantedAsync(cancellationToken).ConfigureAwait(false);
        if (!granted.Contains("Configuration.Forms.View") && !granted.Contains(Permission(code, "View")))
        {
            return await DeniedAsync(code, cancellationToken).ConfigureAwait(false);
        }

        var definition = await forms.GetVersionAsync(code, VersionSelector.Published, null, cancellationToken).ConfigureAwait(false);
        return definition is null ? FormNotFound : definition;
    }

    public async Task<Result<PagedList<FormRecord>>> ListAsync(string formCode, string? search, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (!FormCodes.TryNormalize(formCode, out var code))
        {
            return FormNotFound;
        }

        if (search?.Length > 100)
        {
            return Error.Validation("SEARCH_TOO_LONG", "Search text can be at most 100 characters.", "search");
        }

        if (!await HasAsync(code, "View", cancellationToken).ConfigureAwait(false))
        {
            return await DeniedAsync(code, cancellationToken).ConfigureAwait(false);
        }

        return await records.ListAsync(code, search, Math.Max(page, 1), Math.Clamp(pageSize, 1, 200), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<FormRecord>> GetAsync(string formCode, Guid recordId, CancellationToken cancellationToken)
    {
        if (!FormCodes.TryNormalize(formCode, out var code))
        {
            return FormNotFound;
        }

        if (!await HasAsync(code, "View", cancellationToken).ConfigureAwait(false))
        {
            return await DeniedAsync(code, cancellationToken).ConfigureAwait(false);
        }

        var record = await records.GetAsync(code, recordId, cancellationToken).ConfigureAwait(false);
        return record is null ? RecordNotFound : record;
    }

    public async Task<Result<FormRecord>> CreateAsync(string formCode, SaveRecordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!FormCodes.TryNormalize(formCode, out var code))
        {
            return FormNotFound;
        }

        if (!await HasAsync(code, "Create", cancellationToken).ConfigureAwait(false))
        {
            return await DeniedAsync(code, cancellationToken).ConfigureAwait(false);
        }

        var form = await forms.GetVersionAsync(code, VersionSelector.Published, null, cancellationToken).ConfigureAwait(false);
        if (form is null)
        {
            return FormNotFound;
        }

        var checkedData = RecordDataValidator.Validate(form.Definition, request.Data, await LoadLookupsAsync(form.Definition, cancellationToken).ConfigureAwait(false), null);
        if (!checkedData.IsValid)
        {
            return Result<FormRecord>.Failure(checkedData.Errors);
        }

        return await records.CreateAsync(code, form.VersionNo, checkedData.Data.ToJsonString(), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<FormRecord>> UpdateAsync(string formCode, Guid recordId, SaveRecordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!FormCodes.TryNormalize(formCode, out var code))
        {
            return FormNotFound;
        }

        if (!await HasAsync(code, "Edit", cancellationToken).ConfigureAwait(false))
        {
            return await DeniedAsync(code, cancellationToken).ConfigureAwait(false);
        }

        if (!RowVersion.TryDecode(request.RowVersion, out var expected))
        {
            return Error.Validation("ROW_VERSION_REQUIRED", "Send the rowVersion of the record you loaded.", "rowVersion");
        }

        var existing = await records.GetAsync(code, recordId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return RecordNotFound;
        }

        var form = await forms.GetVersionAsync(code, VersionSelector.Published, null, cancellationToken).ConfigureAwait(false);
        if (form is null)
        {
            return FormNotFound;
        }

        var checkedData = RecordDataValidator.Validate(form.Definition, request.Data, await LoadLookupsAsync(form.Definition, cancellationToken).ConfigureAwait(false), existing.Data);
        if (!checkedData.IsValid)
        {
            return Result<FormRecord>.Failure(checkedData.Errors);
        }

        return await records.UpdateAsync(code, recordId, form.VersionNo, checkedData.Data.ToJsonString(), expected, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result> DeleteAsync(string formCode, Guid recordId, string? rowVersion, CancellationToken cancellationToken)
    {
        if (!FormCodes.TryNormalize(formCode, out var code))
        {
            return Result.Failure(FormNotFound);
        }

        if (!await HasAsync(code, "Delete", cancellationToken).ConfigureAwait(false))
        {
            return Result.Failure(await DeniedAsync(code, cancellationToken).ConfigureAwait(false));
        }

        if (!RowVersion.TryDecode(rowVersion, out var expected))
        {
            return Result.Failure(Error.Validation("ROW_VERSION_REQUIRED", "Send the rowVersion of the record you loaded.", "rowVersion"));
        }

        await records.DeleteAsync(code, recordId, expected, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<FormRecordChange>>> HistoryAsync(string formCode, Guid recordId, CancellationToken cancellationToken)
    {
        if (!FormCodes.TryNormalize(formCode, out var code))
        {
            return FormNotFound;
        }

        if (!await HasAsync(code, "View", cancellationToken).ConfigureAwait(false))
        {
            return await DeniedAsync(code, cancellationToken).ConfigureAwait(false);
        }

        var history = await records.HistoryAsync(code, recordId, cancellationToken).ConfigureAwait(false);
        return history.Count == 0 ? RecordNotFound : Result<IReadOnlyList<FormRecordChange>>.Success(history);
    }

    private static string Permission(string formCode, string action) => $"Form.{formCode}.{action}";

    /// <summary>
    /// Refusal for a missing permission. A form that does not exist in the caller's organisation is reported as not found,
    /// whatever the caller's permissions, so nothing about other organisations' forms can be inferred.
    /// </summary>
    private async Task<Error> DeniedAsync(string formCode, CancellationToken cancellationToken) =>
        await forms.GetAsync(formCode, cancellationToken).ConfigureAwait(false) is null
            ? FormNotFound
            : Error.Forbidden("PERMISSION_DENIED", "You do not have permission for this action.");

    private async Task<IReadOnlySet<string>> GrantedAsync(CancellationToken cancellationToken) =>
        requestContext.TenantId is int tenantId && requestContext.UserId is long userId
            ? await permissions.GetPermissionsAsync(tenantId, userId, cancellationToken).ConfigureAwait(false)
            : new HashSet<string>();

    private async Task<bool> HasAsync(string formCode, string action, CancellationToken cancellationToken) =>
        (await GrantedAsync(cancellationToken).ConfigureAwait(false)).Contains(Permission(formCode, action));

    private async Task<IReadOnlyDictionary<string, IReadOnlySet<string>>> LoadLookupsAsync(FormDefinition definition, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (var listCode in definition.Fields.Where(f => !f.Hidden && f.LookupList is not null).Select(f => f.LookupList!).Distinct(StringComparer.Ordinal))
        {
            var list = await lookups.GetAsync(listCode, cancellationToken).ConfigureAwait(false);
            result[listCode] = list is { IsActive: true }
                ? list.Items.Where(i => i.IsActive).Select(i => i.Code).ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>();
        }

        return result;
    }
}
