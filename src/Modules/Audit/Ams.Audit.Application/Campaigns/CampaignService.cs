using System.Text.Json;
using Ams.Audit.Application.Abstractions;
using Ams.Audit.Domain;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Results;
using FluentValidation;

namespace Ams.Audit.Application.Campaigns;

/// <summary>
/// Creates or changes a campaign. Scope: All, Location, Department, Category (scopeCode is the code; everything below it is
/// included), Employee (scopeCode is the user name), Assets (scopeTags). Checklist questions are asked for each asset scanned.
/// </summary>
public sealed record SaveCampaignRequest(
    string Name,
    string ScopeType,
    string? ScopeCode,
    IReadOnlyList<string>? ScopeTags,
    DateOnly PlannedStart,
    DateOnly PlannedEnd,
    string? Instructions,
    IReadOnlyList<string>? Checklist,
    IReadOnlyList<string>? Auditors,
    string? RowVersion);

public sealed record CampaignStepRequest(string? Remarks, string? RowVersion);

public sealed record ChecklistAnswer(string Item, bool Done);

/// <summary>
/// One scan. code is what the scanner read (tag, serial number or the label's QR address). locationCode and foundUserName
/// record where and with whom it was found; leave them empty to skip those checks. Set confirmDuplicate to count a second
/// physical item carrying a tag that was already scanned.
/// </summary>
public sealed record ScanRequest(
    string Code, string? Condition, string? LocationCode, string? FoundUserName, string? Notes, IReadOnlyList<ChecklistAnswer>? Checklist, string? Description, bool ConfirmDuplicate);

/// <summary>Sets a result by hand: Found, Missing or Pending.</summary>
public sealed record SetItemRequest(string Result, string? Condition, string? LocationCode, string? FoundUserName, string? Notes, IReadOnlyList<ChecklistAnswer>? Checklist);

/// <summary>Reconciles a discrepancy: Accepted, AssetUpdated, SentToRepair, MarkedLost, or Registered (with assetTag).</summary>
public sealed record ResolveItemRequest(string Resolution, string? Notes, string? AssetTag);

public sealed record CampaignSaved(string Code, bool Created);

public sealed class SaveCampaignRequestValidator : AbstractValidator<SaveCampaignRequest>
{
    public SaveCampaignRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithName("name").WithErrorCode("INVALID_NAME");
        RuleFor(x => x.ScopeType).Must(s => AuditRules.ScopeTypes.Contains(s)).WithName("scopeType").WithErrorCode("INVALID_SCOPE")
            .WithMessage("Scope must be All, Location, Department, Category, Employee or Assets.");
        RuleFor(x => x.ScopeCode).NotEmpty().When(x => x.ScopeType is "Location" or "Department" or "Category" or "Employee")
            .WithName("scopeCode").WithErrorCode("SCOPE_REQUIRED").WithMessage("Choose what to audit.");
        RuleFor(x => x.ScopeCode).MaximumLength(100).WithName("scopeCode");
        RuleFor(x => x.ScopeTags).Must(t => t is { Count: > 0 and <= 5000 }).When(x => x.ScopeType == "Assets")
            .WithName("scopeTags").WithErrorCode("SCOPE_REQUIRED").WithMessage("List between 1 and 5,000 asset tags.");
        RuleFor(x => x.PlannedEnd).GreaterThanOrEqualTo(x => x.PlannedStart).WithName("plannedEnd").WithErrorCode("INVALID_DATES")
            .WithMessage("The end date must be on or after the start date.");
        RuleFor(x => x.Instructions).MaximumLength(2000).WithName("instructions");
        RuleFor(x => x.Checklist).Must(c => c is null || (c.Count <= 30 && c.All(i => i.Length <= 200))).WithName("checklist").WithErrorCode("INVALID_CHECKLIST")
            .WithMessage("Up to 30 checklist questions of up to 200 characters.");
        RuleFor(x => x.Auditors).Must(a => a is null || a.Count <= 100).WithName("auditors").WithErrorCode("TOO_MANY_AUDITORS");
    }
}

public sealed class CampaignStepRequestValidator : AbstractValidator<CampaignStepRequest>
{
    public CampaignStepRequestValidator() => RuleFor(x => x.Remarks).MaximumLength(1000).WithName("remarks");
}

public sealed class ScanRequestValidator : AbstractValidator<ScanRequest>
{
    public ScanRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(400).WithName("code").WithErrorCode("INVALID_CODE").WithMessage("Scan or type an asset tag or serial number.");
        RuleFor(x => x.Condition).Must(c => c is null || AuditRules.Conditions.Contains(c)).WithName("condition").WithErrorCode("INVALID_CONDITION");
        RuleFor(x => x.Notes).MaximumLength(1000).WithName("notes");
        RuleFor(x => x.Description).MaximumLength(200).WithName("description");
        RuleFor(x => x.Checklist).Must(c => c is null || c.Count <= 30).WithName("checklist").WithErrorCode("INVALID_CHECKLIST");
    }
}

public sealed class SetItemRequestValidator : AbstractValidator<SetItemRequest>
{
    public SetItemRequestValidator()
    {
        RuleFor(x => x.Result).Must(r => AuditRules.ManualResults.Contains(r)).WithName("result").WithErrorCode("INVALID_RESULT")
            .WithMessage("Result must be Found, Missing or Pending.");
        RuleFor(x => x.Condition).Must(c => c is null || AuditRules.Conditions.Contains(c)).WithName("condition").WithErrorCode("INVALID_CONDITION");
        RuleFor(x => x.Notes).MaximumLength(1000).WithName("notes");
        RuleFor(x => x.Checklist).Must(c => c is null || c.Count <= 30).WithName("checklist").WithErrorCode("INVALID_CHECKLIST");
    }
}

public sealed class ResolveItemRequestValidator : AbstractValidator<ResolveItemRequest>
{
    public ResolveItemRequestValidator()
    {
        RuleFor(x => x.Resolution).Must(r => AuditRules.Resolutions.Contains(r)).WithName("resolution").WithErrorCode("INVALID_RESOLUTION")
            .WithMessage("Resolution must be Accepted, AssetUpdated, SentToRepair, MarkedLost or Registered.");
        RuleFor(x => x.AssetTag).NotEmpty().When(x => x.Resolution == "Registered").WithName("assetTag").WithErrorCode("ASSET_REQUIRED")
            .WithMessage("Enter the tag of the asset you registered.");
        RuleFor(x => x.Notes).MaximumLength(1000).WithName("notes");
    }
}

public interface ICampaignService
{
    Task<Result<PagedList<CampaignListItem>>> ListAsync(string? search, string? status, bool mine, int page, int pageSize, CancellationToken cancellationToken);

    Task<Result<CampaignDetails>> GetAsync(string code, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(string code, CancellationToken cancellationToken);

    Task<Result<CampaignDetails>> SaveAsync(string code, SaveCampaignRequest request, CancellationToken cancellationToken);

    Task<Result<CampaignDetails>> ActAsync(string code, string action, CampaignStepRequest request, CancellationToken cancellationToken);

    Task<Result<PagedList<AuditItem>>> ItemsAsync(string code, string? filter, string? search, int page, int pageSize, CancellationToken cancellationToken);

    Task<Result<ScanOutcome>> ScanAsync(string code, ScanRequest request, CancellationToken cancellationToken);

    Task<Result<AuditItem>> SetItemAsync(string code, long itemId, SetItemRequest request, CancellationToken cancellationToken);

    Task<Result<AuditItem>> ResolveAsync(string code, long itemId, ResolveItemRequest request, CancellationToken cancellationToken);

    Task<Result<AuditDashboard>> DashboardAsync(CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<AssetAuditHistoryItem>>> AssetHistoryAsync(string assetTag, CancellationToken cancellationToken);
}

public sealed class CampaignService(ICampaignRepository repository, ICallerAccess access) : ICampaignService
{
    private static readonly Error NotFound = Error.NotFound("CAMPAIGN_NOT_FOUND", "The audit campaign does not exist.");
    private static readonly Error ItemNotFound = Error.NotFound("ITEM_NOT_FOUND", "The item is not part of this campaign.");

    private Task<bool> Can(string permission, CancellationToken ct) => access.HasAsync(permission, ct);

    /// <summary>Auditors without the read permission see only the campaigns they audit.</summary>
    private async Task<bool> OnlyMineAsync(CancellationToken ct) =>
        !await Can(AuditPermissions.Read, ct).ConfigureAwait(false)
        && !await Can(AuditPermissions.Manage, ct).ConfigureAwait(false)
        && !await Can(AuditPermissions.Approve, ct).ConfigureAwait(false);

    public async Task<Result<PagedList<CampaignListItem>>> ListAsync(string? search, string? status, bool mine, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (status is not null && status != "Open" && !AuditRules.Statuses.Contains(status))
        {
            return Error.Validation("INVALID_STATUS", "Unknown campaign status.", "status");
        }

        var onlyMine = mine || await OnlyMineAsync(cancellationToken).ConfigureAwait(false);
        return await repository.ListAsync(new CampaignSearch(Text.Clean(search), status, onlyMine), Math.Max(1, page), Math.Clamp(pageSize, 1, 200), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<CampaignDetails>> GetAsync(string code, CancellationToken cancellationToken)
    {
        if (!AuditRules.TryCode(code, out var c))
        {
            return NotFound;
        }

        var campaign = await repository.GetAsync(c, cancellationToken).ConfigureAwait(false);
        if (campaign is null || (!campaign.IsAuditor && await OnlyMineAsync(cancellationToken).ConfigureAwait(false)))
        {
            return NotFound;
        }

        var canManage = await Can(AuditPermissions.Manage, cancellationToken).ConfigureAwait(false);
        var canApprove = await Can(AuditPermissions.Approve, cancellationToken).ConfigureAwait(false);
        var isAuditor = campaign.IsAuditor && await Can(AuditPermissions.Conduct, cancellationToken).ConfigureAwait(false);
        campaign.NextSteps = AuditRules.NextSteps(campaign.Status, canManage, isAuditor, canApprove);
        campaign.CanCount = campaign.Status == "InProgress" && (canManage || isAuditor);
        campaign.CanReconcile = campaign.Status == "UnderReview" && canManage;
        campaign.CanEdit = campaign.Status is "Planned" or "InProgress" && canManage;
        return campaign;
    }

    public async Task<bool> ExistsAsync(string code, CancellationToken cancellationToken) => (await GetAsync(code, cancellationToken).ConfigureAwait(false)).IsSuccess;

    public async Task<Result<CampaignDetails>> SaveAsync(string code, SaveCampaignRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!AuditRules.TryCode(code, out var c))
        {
            return Error.Validation("INVALID_CODE", "Use up to 50 letters, digits, dots, dashes or underscores.", "code");
        }

        if (!Text.TryRowVersion(request.RowVersion, out var rowVersion))
        {
            return Text.InvalidRowVersion;
        }

        var tags = request.ScopeType == "Assets" && request.ScopeTags is not null
            ? JsonSerializer.Serialize(request.ScopeTags.Select(t => t.Trim().ToUpperInvariant()).Where(t => t.Length > 0).Distinct())
            : null;
        var checklist = request.Checklist is { Count: > 0 } ? JsonSerializer.Serialize(request.Checklist.Select(i => i.Trim()).Where(i => i.Length > 0)) : null;
        var auditors = request.Auditors is null ? null : JsonSerializer.Serialize(request.Auditors.Select(a => a.Trim()).Where(a => a.Length > 0));
        var scopeCode = request.ScopeType == "Employee" ? Text.Clean(request.ScopeCode) : Text.Upper(request.ScopeCode);
        await repository.SaveAsync(
            new CampaignInput(c, request.Name.Trim(), request.ScopeType, scopeCode, tags, request.PlannedStart, request.PlannedEnd, Text.Clean(request.Instructions),
                checklist, auditors, rowVersion),
            cancellationToken).ConfigureAwait(false);
        return await GetAsync(c, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<CampaignDetails>> ActAsync(string code, string action, CampaignStepRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!AuditRules.Actions.TryGetValue(action, out var step))
        {
            return Error.Validation("INVALID_ACTION", "Unknown step.", "action");
        }

        if (!AuditRules.TryCode(code, out var c))
        {
            return NotFound;
        }

        if (!Text.TryRowVersion(request.RowVersion, out var rowVersion))
        {
            return Text.InvalidRowVersion;
        }

        var canManage = await Can(AuditPermissions.Manage, cancellationToken).ConfigureAwait(false);
        var canApprove = await Can(AuditPermissions.Approve, cancellationToken).ConfigureAwait(false);
        await repository.ActAsync(c, step, Text.Clean(request.Remarks), canManage, canApprove, rowVersion, cancellationToken).ConfigureAwait(false);
        return await GetAsync(c, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PagedList<AuditItem>>> ItemsAsync(string code, string? filter, string? search, int page, int pageSize, CancellationToken cancellationToken)
    {
        var campaign = await GetAsync(code, cancellationToken).ConfigureAwait(false);
        if (!campaign.IsSuccess)
        {
            return Result<PagedList<AuditItem>>.Failure(campaign.Errors);
        }

        var f = filter ?? "All";
        if (!AuditRules.ItemFilters.Contains(f))
        {
            return Error.Validation("INVALID_FILTER", "Unknown filter.", "filter");
        }

        return await repository.ItemsAsync(campaign.Value.Code, f, Text.Clean(search), Math.Max(1, page), Math.Clamp(pageSize, 1, 500), cancellationToken).ConfigureAwait(false);
    }

    private static string? Checklist(IReadOnlyList<ChecklistAnswer>? answers) =>
        answers is null ? null : JsonSerializer.Serialize(answers.Select(a => new { item = a.Item, done = a.Done }));

    public async Task<Result<ScanOutcome>> ScanAsync(string code, ScanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!AuditRules.TryCode(code, out var c))
        {
            return NotFound;
        }

        var canManage = await Can(AuditPermissions.Manage, cancellationToken).ConfigureAwait(false);
        var outcome = await repository.ScanAsync(
            c,
            new ScanInput(request.Code.Trim(), request.Condition, Text.Upper(request.LocationCode), Text.Clean(request.FoundUserName), Text.Clean(request.Notes),
                Checklist(request.Checklist), Text.Clean(request.Description), request.ConfirmDuplicate, canManage),
            cancellationToken).ConfigureAwait(false);
        outcome.Item = await repository.ItemAsync(c, outcome.ItemId, cancellationToken).ConfigureAwait(false);
        return outcome;
    }

    public async Task<Result<AuditItem>> SetItemAsync(string code, long itemId, SetItemRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!AuditRules.TryCode(code, out var c))
        {
            return NotFound;
        }

        var canManage = await Can(AuditPermissions.Manage, cancellationToken).ConfigureAwait(false);
        await repository.SetItemAsync(
            c,
            itemId,
            new ItemResultInput(request.Result, request.Condition, Text.Upper(request.LocationCode), Text.Clean(request.FoundUserName), Text.Clean(request.Notes),
                Checklist(request.Checklist), canManage),
            cancellationToken).ConfigureAwait(false);
        var item = await repository.ItemAsync(c, itemId, cancellationToken).ConfigureAwait(false);
        return item is null ? ItemNotFound : item;
    }

    public async Task<Result<AuditItem>> ResolveAsync(string code, long itemId, ResolveItemRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!AuditRules.TryCode(code, out var c))
        {
            return NotFound;
        }

        await repository.ResolveAsync(c, itemId, request.Resolution, Text.Clean(request.Notes), Text.Upper(request.AssetTag), cancellationToken).ConfigureAwait(false);
        var item = await repository.ItemAsync(c, itemId, cancellationToken).ConfigureAwait(false);
        return item is null ? ItemNotFound : item;
    }

    public async Task<Result<AuditDashboard>> DashboardAsync(CancellationToken cancellationToken) =>
        await repository.DashboardAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Result<IReadOnlyList<AssetAuditHistoryItem>>> AssetHistoryAsync(string assetTag, CancellationToken cancellationToken)
    {
        var tag = Text.Upper(assetTag);
        if (tag is null)
        {
            return Error.Validation("INVALID_TAG", "Give an asset tag.", "tag");
        }

        return Result<IReadOnlyList<AssetAuditHistoryItem>>.Success(await repository.AssetHistoryAsync(tag, cancellationToken).ConfigureAwait(false));
    }
}
