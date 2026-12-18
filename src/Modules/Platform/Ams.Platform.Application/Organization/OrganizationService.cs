using System.Text.RegularExpressions;
using Ams.Platform.Application.Abstractions;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Results;

namespace Ams.Platform.Application.Organization;

public interface IOrganizationService
{
    Task<Result<IReadOnlyList<OrganizationItem>>> ListOrganizationsAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Result<Saved>> SaveOrganizationAsync(string code, SaveOrganizationRequest request, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<StatusTypeItem>>> ListStatusTypesAsync(CancellationToken cancellationToken);

    Task<Result<PagedList<TreeTableRow>>> TableAsync(TreeMaster master, string? search, bool includeInactive, int page, int pageSize, string? sortBy, bool sortDesc, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<StatusItem>>> ListStatusesAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Result<Saved>> SaveStatusAsync(string code, SaveStatusRequest request, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<BrandItem>>> ListBrandsAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Result<Saved>> SaveBrandAsync(string code, SaveBrandRequest request, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<ConditionItem>>> ListConditionsAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Result<Saved>> SaveConditionAsync(string code, SaveConditionRequest request, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<LabelTemplateItem>>> ListLabelTemplatesAsync(string? sourceType, string? formCode, bool includeInactive, CancellationToken cancellationToken);

    Task<Result<Saved>> SaveLabelTemplateAsync(string code, SaveLabelTemplateRequest request, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<TaxGroupItem>>> ListTaxGroupsAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Result<Saved>> SaveTaxGroupAsync(string code, SaveTaxGroupRequest request, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<TaxRateItem>>> ListTaxRatesAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Result<Saved>> SaveTaxRateAsync(string code, SaveTaxRateRequest request, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<ModelItem>>> ListModelsAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Result<Saved>> SaveModelAsync(string code, SaveModelRequest request, CancellationToken cancellationToken);

    Task<Result<PagedList<TreeNode>>> ChildrenAsync(TreeMaster master, string? parentCode, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<TreeNode>>> SearchAsync(TreeMaster master, string? search, bool includeInactive, int top, CancellationToken cancellationToken);

    Task<Result<TreeNodeDetails>> GetAsync(TreeMaster master, string code, CancellationToken cancellationToken);

    Task<Result<TreeNodeDetails>> SaveAsync(TreeMaster master, string code, SaveTreeNodeRequest request, CancellationToken cancellationToken);

    Task<Result<ImportResult>> ImportAsync(TreeMaster master, ImportRequest request, bool validateOnly, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<MasterFormLink>>> ListMasterFormsAsync(CancellationToken cancellationToken);

    Task<Result> SaveMasterFormAsync(string masterType, SaveMasterFormRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Organisations (flat), departments and locations (trees of at most 10 levels). Cycle, depth and
/// active-children rules live in the stored procedures; this service checks codes and input shape.
/// </summary>
public sealed partial class OrganizationService(IOrganizationRepository repository) : IOrganizationService
{
    private static readonly string[] MasterTypes = ["Organization", "Department", "Location"];

    public async Task<Result<IReadOnlyList<OrganizationItem>>> ListOrganizationsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<OrganizationItem>>.Success(await repository.ListOrganizationsAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<Saved>> SaveOrganizationAsync(string code, SaveOrganizationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryCode(code, out var normalized))
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var created = await repository.SaveOrganizationAsync(normalized, request.Name.Trim(), request.IsActive, OrganizationRules.ToJson(request.ExtraFields), expected, cancellationToken).ConfigureAwait(false);
        return new Saved(normalized, created);
    }

    private static readonly string[] TableSorts = ["code", "name", "parent", "type", "active", "changed"];

    private static string TableSort(string? sortBy) =>
        TableSorts.FirstOrDefault(s => string.Equals(s, sortBy?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "code";

    public async Task<Result<PagedList<TreeTableRow>>> TableAsync(TreeMaster master, string? search, bool includeInactive, int page, int pageSize, string? sortBy, bool sortDesc, CancellationToken cancellationToken) =>
        Result<PagedList<TreeTableRow>>.Success(await repository.TableAsync(master, search?.Trim(), includeInactive, Math.Max(page, 1), Math.Clamp(pageSize, 1, 500), TableSort(sortBy), sortDesc, cancellationToken).ConfigureAwait(false));

    public async Task<Result<IReadOnlyList<StatusTypeItem>>> ListStatusTypesAsync(CancellationToken cancellationToken) =>
        Result<IReadOnlyList<StatusTypeItem>>.Success(await repository.ListStatusTypesAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<IReadOnlyList<StatusItem>>> ListStatusesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<StatusItem>>.Success(await repository.ListStatusesAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<Saved>> SaveStatusAsync(string code, SaveStatusRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryCode(code, out var normalized))
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var created = await repository.SaveStatusAsync(normalized, request, expected, cancellationToken).ConfigureAwait(false);
        return new Saved(normalized, created);
    }

    public async Task<Result<IReadOnlyList<BrandItem>>> ListBrandsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<BrandItem>>.Success(await repository.ListBrandsAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<Saved>> SaveBrandAsync(string code, SaveBrandRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryCode(code, out var normalized))
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var created = await repository.SaveBrandAsync(normalized, request, expected, cancellationToken).ConfigureAwait(false);
        return new Saved(normalized, created);
    }

    public async Task<Result<IReadOnlyList<ConditionItem>>> ListConditionsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ConditionItem>>.Success(await repository.ListConditionsAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<Saved>> SaveConditionAsync(string code, SaveConditionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // Condition codes are stored on every asset (Asset.Asset.Condition), which holds at most 20 characters.
        if (!TryCode(code, out var normalized) || normalized.Length > 20)
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var created = await repository.SaveConditionAsync(normalized, request, expected, cancellationToken).ConfigureAwait(false);
        return new Saved(normalized, created);
    }

    public async Task<Result<IReadOnlyList<LabelTemplateItem>>> ListLabelTemplatesAsync(string? sourceType, string? formCode, bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<LabelTemplateItem>>.Success(await repository.ListLabelTemplatesAsync(
            string.IsNullOrWhiteSpace(sourceType) ? null : sourceType.Trim(),
            string.IsNullOrWhiteSpace(formCode) ? null : formCode.Trim().ToUpperInvariant(),
            includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<Saved>> SaveLabelTemplateAsync(string code, SaveLabelTemplateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryCode(code, out var normalized))
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var created = await repository.SaveLabelTemplateAsync(normalized, request, expected, cancellationToken).ConfigureAwait(false);
        return new Saved(normalized, created);
    }

    public async Task<Result<IReadOnlyList<TaxGroupItem>>> ListTaxGroupsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<TaxGroupItem>>.Success(await repository.ListTaxGroupsAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<Saved>> SaveTaxGroupAsync(string code, SaveTaxGroupRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryCode(code, out var normalized))
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var created = await repository.SaveTaxGroupAsync(normalized, request, expected, cancellationToken).ConfigureAwait(false);
        return new Saved(normalized, created);
    }

    public async Task<Result<IReadOnlyList<TaxRateItem>>> ListTaxRatesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<TaxRateItem>>.Success(await repository.ListTaxRatesAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<Saved>> SaveTaxRateAsync(string code, SaveTaxRateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryCode(code, out var normalized))
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var created = await repository.SaveTaxRateAsync(normalized, request, expected, cancellationToken).ConfigureAwait(false);
        return new Saved(normalized, created);
    }

    public async Task<Result<IReadOnlyList<ModelItem>>> ListModelsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ModelItem>>.Success(await repository.ListModelsAsync(includeInactive, cancellationToken).ConfigureAwait(false));

    public async Task<Result<Saved>> SaveModelAsync(string code, SaveModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryCode(code, out var normalized))
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var created = await repository.SaveModelAsync(normalized, request, expected, cancellationToken).ConfigureAwait(false);
        return new Saved(normalized, created);
    }

    public async Task<Result<PagedList<TreeNode>>> ChildrenAsync(TreeMaster master, string? parentCode, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken)
    {
        string? parent = null;
        if (!string.IsNullOrWhiteSpace(parentCode))
        {
            if (!TryCode(parentCode, out var normalized))
            {
                return NotFound(master);
            }

            parent = normalized;
        }

        return await repository.ChildrenAsync(master, parent, includeInactive, Math.Max(page, 1), Math.Clamp(pageSize, 1, 500), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<TreeNode>>> SearchAsync(TreeMaster master, string? search, bool includeInactive, int top, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return Error.Validation("SEARCH_REQUIRED", "Type part of a code or name to search.", "q");
        }

        if (search.Length > 100)
        {
            return Error.Validation("SEARCH_TOO_LONG", "Search text can be at most 100 characters.", "q");
        }

        return Result<IReadOnlyList<TreeNode>>.Success(
            await repository.SearchAsync(master, search.Trim(), includeInactive, Math.Clamp(top, 1, 200), cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<TreeNodeDetails>> GetAsync(TreeMaster master, string code, CancellationToken cancellationToken) =>
        TryCode(code, out var normalized)
            ? await repository.GetAsync(master, normalized, cancellationToken).ConfigureAwait(false)
            : NotFound(master);

    public async Task<Result<TreeNodeDetails>> SaveAsync(TreeMaster master, string code, SaveTreeNodeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryCode(code, out var normalized))
        {
            return InvalidCode;
        }

        string? parent = null;
        if (!string.IsNullOrWhiteSpace(request.ParentCode))
        {
            if (!TryCode(request.ParentCode, out var p))
            {
                return Error.Validation("UNKNOWN_PARENT", "The parent code is not valid.", "parentCode");
            }

            parent = p;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var changes = new TreeNodeChanges(
            request.Name.Trim(),
            parent,
            Clean(request.OrganizationCode)?.ToUpperInvariant(),
            master == TreeMaster.Location ? Clean(request.LocationType) ?? "Site" : null,
            master == TreeMaster.Location ? Clean(request.Address) : null,
            request.IsActive,
            OrganizationRules.ToJson(request.ExtraFields));
        await repository.SaveAsync(master, normalized, changes, expected, cancellationToken).ConfigureAwait(false);
        return await repository.GetAsync(master, normalized, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<ImportResult>> ImportAsync(TreeMaster master, ImportRequest request, bool validateOnly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var rows = request.Rows
            .Select(r => new ImportRow(
                Clean(r.Code)?.ToUpperInvariant(),
                Clean(r.Name),
                Clean(r.ParentCode)?.ToUpperInvariant(),
                master == TreeMaster.Location ? Clean(r.LocationType) : null,
                master == TreeMaster.Location ? Clean(r.Address) : null))
            .ToList();
        return await repository.ImportAsync(master, rows, validateOnly, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<MasterFormLink>>> ListMasterFormsAsync(CancellationToken cancellationToken) =>
        Result<IReadOnlyList<MasterFormLink>>.Success(await repository.ListMasterFormsAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result> SaveMasterFormAsync(string masterType, SaveMasterFormRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = MasterTypes.FirstOrDefault(t => string.Equals(t, masterType, StringComparison.OrdinalIgnoreCase));
        if (type is null)
        {
            return Result.Failure(Error.Validation("INVALID_MASTER", "The master must be Organization, Department or Location.", "masterType"));
        }

        var form = Clean(request.FormCode)?.ToUpperInvariant();
        if (form is { Length: > 30 })
        {
            return Result.Failure(Error.Validation("FORM_NOT_PUBLISHED", "The form code is not valid.", "formCode"));
        }

        await repository.SaveMasterFormAsync(type, form, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Codes are 1 to 50 characters: letters, digits, dot, underscore, hyphen or slash, stored upper-case.</summary>
    internal static bool TryCode(string? code, out string normalized)
    {
        normalized = code?.Trim().ToUpperInvariant() ?? string.Empty;
        return CodePattern().IsMatch(normalized);
    }

    private static readonly Error InvalidCode = Error.Validation("INVALID_CODE", "Codes use 1 to 50 letters, digits, dot, underscore, hyphen or slash.", "code");
    private static readonly Error InvalidRowVersion = Error.Validation("INVALID_ROW_VERSION", "The row version is not valid. Reload and try again.", "rowVersion");

    private static Error NotFound(TreeMaster master) => master == TreeMaster.Location
        ? Error.NotFound("LOCATION_NOT_FOUND", "The location was not found.")
        : Error.NotFound("DEPARTMENT_NOT_FOUND", "The department was not found.");

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool TryRowVersion(string? text, out byte[]? value)
    {
        value = null;
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        if (!RowVersion.TryDecode(text, out var decoded))
        {
            return false;
        }

        value = decoded;
        return true;
    }

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9._/\-]{0,49}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
