using System.Text.Json;
using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Application.Organization;
using Ams.SharedKernel.Api;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class OrganizationRepository(IStoredProcedureExecutor sp) : IOrganizationRepository
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<OrganizationItem>> ListOrganizationsAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        var rows = await sp.QueryAsync<OrganizationRow>(new SpCommand("Core.usp_Organization_List", new { IncludeInactive = includeInactive }), cancellationToken).ConfigureAwait(false);
        return rows.Select(r => new OrganizationItem
        {
            Code = r.Code,
            Name = r.Name,
            IsActive = r.IsActive,
            ExtraJson = r.ExtraJson,
            DepartmentCount = r.DepartmentCount,
            LocationCount = r.LocationCount,
            RowVersion = RowVersion.Encode(r.RowVer),
        }).ToList();
    }

    public async Task<bool> SaveOrganizationAsync(string code, string name, bool isActive, string? extraJson, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Core.usp_Organization_Save", new { Code = code, Name = name, IsActive = isActive, ExtraJson = extraJson, ExpectedRowVer = expectedRowVersion }),
            cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<StatusTypeItem>> ListStatusTypesAsync(CancellationToken cancellationToken) =>
        sp.QueryAsync<StatusTypeItem>(new SpCommand("Core.usp_StatusType_List"), cancellationToken);

    public async Task<IReadOnlyList<StatusItem>> ListStatusesAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        var rows = await sp.QueryAsync<StatusRow>(new SpCommand("Core.usp_Status_List", new { IncludeInactive = includeInactive }), cancellationToken).ConfigureAwait(false);
        return rows.Select(r => new StatusItem
        {
            Code = r.Code,
            Name = r.Name,
            ParentCode = r.ParentCode,
            ParentName = r.ParentName,
            StatusTypeCode = r.StatusTypeCode,
            StatusTypeName = r.StatusTypeName,
            Description = r.Description,
            SortOrder = r.SortOrder,
            IsActive = r.IsActive,
            CategoryCodes = string.IsNullOrEmpty(r.CategoryCodes) ? [] : r.CategoryCodes.Split(','),
            ChangedBy = r.ChangedBy,
            ChangedAt = r.ChangedAt,
            RowVersion = RowVersion.Encode(r.RowVer),
        }).ToList();
    }

    public async Task<bool> SaveStatusAsync(string code, SaveStatusRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Core.usp_Status_Save", new
            {
                Code = code,
                Name = request.Name.Trim(),
                StatusTypeCode = request.StatusTypeCode,
                ParentCode = string.IsNullOrWhiteSpace(request.ParentCode) ? null : request.ParentCode.Trim().ToUpperInvariant(),
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                SortOrder = request.SortOrder ?? 0,
                request.IsActive,
                CategoryCodesJson = JsonSerializer.Serialize(request.CategoryCodes ?? []),
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<BrandItem>> ListBrandsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        sp.QueryAsync<BrandItem>(new SpCommand("Core.usp_Brand_List", new { IncludeInactive = includeInactive }), cancellationToken);

    public async Task<bool> SaveBrandAsync(string code, SaveBrandRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Core.usp_Brand_Save", new
            {
                Code = code,
                Name = request.Name.Trim(),
                Description = Text(request.Description),
                request.IsActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<ConditionItem>> ListConditionsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        sp.QueryAsync<ConditionItem>(new SpCommand("Core.usp_Condition_List", new { IncludeInactive = includeInactive }), cancellationToken);

    public async Task<bool> SaveConditionAsync(string code, SaveConditionRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Core.usp_Condition_Save", new
            {
                Code = code,
                Name = request.Name.Trim(),
                Description = Text(request.Description),
                request.IsDamaged,
                request.SortOrder,
                request.IsActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<ModelItem>> ListModelsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        sp.QueryAsync<ModelItem>(new SpCommand("Core.usp_Model_List", new { IncludeInactive = includeInactive }), cancellationToken);

    public async Task<bool> SaveModelAsync(string code, SaveModelRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Core.usp_Model_Save", new
            {
                Code = code,
                Name = request.Name.Trim(),
                CategoryCode = Upper(request.CategoryCode),
                BrandCode = Upper(request.BrandCode),
                ModelNumber = Text(request.ModelNumber),
                Description = Text(request.Description),
                request.IsActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<LabelTemplateItem>> ListLabelTemplatesAsync(string? sourceType, string? formCode, bool includeInactive, CancellationToken cancellationToken) =>
        sp.QueryAsync<LabelTemplateItem>(new SpCommand("Core.usp_LabelTemplate_List", new { SourceType = sourceType, FormCode = formCode, IncludeInactive = includeInactive }), cancellationToken);

    public async Task<bool> SaveLabelTemplateAsync(string code, SaveLabelTemplateRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Core.usp_LabelTemplate_Save", new
            {
                Code = code,
                Name = request.Name.Trim(),
                request.SourceType,
                FormCode = Upper(request.FormCode),
                request.Unit,
                request.Width,
                request.Height,
                LayoutJson = Text(request.LayoutJson),
                DesignJson = Text(request.DesignJson),
                request.IsDefault,
                request.IsActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<TaxGroupItem>> ListTaxGroupsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        sp.QueryAsync<TaxGroupItem>(new SpCommand("Core.usp_TaxGroup_List", new { IncludeInactive = includeInactive }), cancellationToken);

    public async Task<bool> SaveTaxGroupAsync(string code, SaveTaxGroupRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Core.usp_TaxGroup_Save", new
            {
                Code = code,
                Name = request.Name.Trim(),
                request.IsActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<TaxRateItem>> ListTaxRatesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        sp.QueryAsync<TaxRateItem>(new SpCommand("Core.usp_TaxRate_List", new { IncludeInactive = includeInactive }), cancellationToken);

    public async Task<bool> SaveTaxRateAsync(string code, SaveTaxRateRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        await sp.QuerySingleOrDefaultAsync<bool>(
            new SpCommand("Core.usp_TaxRate_Save", new
            {
                Code = code,
                Name = request.Name.Trim(),
                request.RatePercent,
                TaxGroupCode = Upper(request.TaxGroupCode),
                request.IsActive,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken).ConfigureAwait(false);

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Upper(string? value) => Text(value)?.ToUpperInvariant();

    public Task<PagedList<TreeTableRow>> TableAsync(TreeMaster master, string? search, bool includeInactive, int page, int pageSize, string sortBy, bool sortDesc, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand(Proc(master, "Table"), new { Search = search, IncludeInactive = includeInactive, PageNumber = page, PageSize = pageSize, SortBy = sortBy, SortDesc = sortDesc }),
            async grid =>
            {
                var items = (await grid.ReadAsync<TreeTableRow>().ConfigureAwait(false)).ToList();
                var total = await grid.ReadSingleAsync<long>().ConfigureAwait(false);
                return new PagedList<TreeTableRow>(items, page, pageSize, total);
            },
            cancellationToken);

    public Task<PagedList<TreeNode>> ChildrenAsync(TreeMaster master, string? parentCode, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand(Proc(master, "Children"), new { ParentCode = parentCode, IncludeInactive = includeInactive, PageNumber = page, PageSize = pageSize }),
            async grid =>
            {
                var items = (await grid.ReadAsync<TreeNode>().ConfigureAwait(false)).ToList();
                var total = await grid.ReadSingleAsync<long>().ConfigureAwait(false);
                return new PagedList<TreeNode>(items, page, pageSize, total);
            },
            cancellationToken);

    public Task<IReadOnlyList<TreeNode>> SearchAsync(TreeMaster master, string search, bool includeInactive, int top, CancellationToken cancellationToken) =>
        sp.QueryAsync<TreeNode>(new SpCommand(Proc(master, "Search"), new { Search = search, IncludeInactive = includeInactive, Top = top }), cancellationToken);

    public async Task<TreeNodeDetails> GetAsync(TreeMaster master, string code, CancellationToken cancellationToken)
    {
        var r = await sp.QuerySingleOrDefaultAsync<TreeNodeRow>(new SpCommand(Proc(master, "Get"), new { Code = code }), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The procedure returned no row.");
        return new TreeNodeDetails
        {
            Code = r.Code,
            Name = r.Name,
            Depth = r.Depth,
            IsActive = r.IsActive,
            LocationType = r.LocationType,
            Address = r.Address,
            ParentCode = r.ParentCode,
            ParentName = r.ParentName,
            OrganizationCode = r.OrganizationCode,
            OrganizationName = r.OrganizationName,
            ExtraJson = r.ExtraJson,
            HasChildren = r.HasChildren,
            CreatedAt = r.CreatedAt,
            ModifiedAt = r.ModifiedAt,
            RowVersion = RowVersion.Encode(r.RowVer),
        };
    }

    public async Task<bool> SaveAsync(TreeMaster master, string code, TreeNodeChanges changes, byte[]? expectedRowVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        object parameters = master == TreeMaster.Location
            ? new
            {
                Code = code,
                changes.Name,
                changes.ParentCode,
                changes.OrganizationCode,
                changes.LocationType,
                changes.Address,
                changes.IsActive,
                changes.ExtraJson,
                ExpectedRowVer = expectedRowVersion,
            }
            : new
            {
                Code = code,
                changes.Name,
                changes.ParentCode,
                changes.OrganizationCode,
                changes.IsActive,
                changes.ExtraJson,
                ExpectedRowVer = expectedRowVersion,
            };
        return await sp.QuerySingleOrDefaultAsync<bool>(new SpCommand(Proc(master, "Save"), parameters), cancellationToken).ConfigureAwait(false);
    }

    public Task<ImportResult> ImportAsync(TreeMaster master, IReadOnlyList<ImportRow> rows, bool validateOnly, CancellationToken cancellationToken) =>
        sp.QueryMultipleAsync(
            new SpCommand(Proc(master, "Import"), new { RowsJson = JsonSerializer.Serialize(rows, Json), ValidateOnly = validateOnly }) { TimeoutSeconds = 300 },
            async grid =>
            {
                var problems = (await grid.ReadAsync<ImportProblem>().ConfigureAwait(false)).ToList();
                var summary = await grid.ReadSingleAsync<ImportSummaryRow>().ConfigureAwait(false);
                return new ImportResult(summary.Inserted, summary.Updated, summary.Saved, problems);
            },
            cancellationToken);

    public Task<IReadOnlyList<MasterFormLink>> ListMasterFormsAsync(CancellationToken cancellationToken) =>
        sp.QueryAsync<MasterFormLink>(new SpCommand("Core.usp_MasterForm_List"), cancellationToken);

    public Task SaveMasterFormAsync(string masterType, string? formCode, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Core.usp_MasterForm_Save", new { MasterType = masterType, FormCode = formCode }), cancellationToken);

    private static string Proc(TreeMaster master, string action) => master switch
    {
        TreeMaster.Location => $"Core.usp_Location_{action}",
        TreeMaster.Department => $"Core.usp_Department_{action}",
        _ => throw new ArgumentOutOfRangeException(nameof(master)),
    };

    private sealed class StatusRow
    {
        public string Code { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string StatusTypeCode { get; init; } = string.Empty;
        public string StatusTypeName { get; init; } = string.Empty;
        public string? Description { get; init; }
        public int SortOrder { get; init; }
        public bool IsActive { get; init; }
        public string? CategoryCodes { get; init; }
        public string? ParentCode { get; init; }
        public string? ParentName { get; init; }
        public string? ChangedBy { get; init; }
        public DateTime? ChangedAt { get; init; }
        public byte[] RowVer { get; init; } = [];
    }

    private sealed class OrganizationRow
    {
        public string Code { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public bool IsActive { get; init; }
        public string? ExtraJson { get; init; }
        public int DepartmentCount { get; init; }
        public int LocationCount { get; init; }
        public byte[] RowVer { get; init; } = [];
    }

    private sealed class TreeNodeRow
    {
        public string Code { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public byte Depth { get; init; }
        public bool IsActive { get; init; }
        public string? LocationType { get; init; }
        public string? Address { get; init; }
        public string? ParentCode { get; init; }
        public string? ParentName { get; init; }
        public string? OrganizationCode { get; init; }
        public string? OrganizationName { get; init; }
        public string? ExtraJson { get; init; }
        public bool HasChildren { get; init; }
        public DateTime CreatedAt { get; init; }
        public DateTime? ModifiedAt { get; init; }
        public byte[] RowVer { get; init; } = [];
    }

    private sealed class ImportSummaryRow
    {
        public int Inserted { get; init; }
        public int Updated { get; init; }
        public bool Saved { get; init; }
    }
}
