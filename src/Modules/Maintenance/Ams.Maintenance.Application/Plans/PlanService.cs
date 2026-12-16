using System.Text.Json;
using Ams.Maintenance.Application.Abstractions;
using Ams.Maintenance.Domain;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Results;
using FluentValidation;

namespace Ams.Maintenance.Application.Plans;

/// <summary>A preventive maintenance plan. Checklist items are plain text, in order.</summary>
public sealed record SavePlanRequest(
    string Name,
    string AssetTag,
    string Frequency,
    int? IntervalCount,
    DateOnly StartDate,
    int? LeadDays,
    string? Priority,
    string? AssignedUserName,
    int? EstimatedMinutes,
    decimal? EstimatedCost,
    string? Instructions,
    IReadOnlyList<string>? Checklist,
    bool IsActive,
    string? RowVersion);

public sealed record PlanSaved(string Code, bool Created);

public sealed record WorkOrdersGenerated(IReadOnlyList<string> WorkOrderNumbers);

public sealed class SavePlanRequestValidator : AbstractValidator<SavePlanRequest>
{
    public SavePlanRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithName("name").WithErrorCode("INVALID_NAME");
        RuleFor(x => x.AssetTag).NotEmpty().MaximumLength(60).WithName("assetTag").WithMessage("Choose the asset this plan maintains.").WithErrorCode("ASSET_REQUIRED");
        RuleFor(x => x.Frequency).Must(f => Frequencies.All.Contains(f)).WithName("frequency")
            .WithMessage($"Frequency must be one of: {string.Join(", ", Frequencies.All)}.").WithErrorCode("INVALID_FREQUENCY");
        RuleFor(x => x.IntervalCount).InclusiveBetween(1, 365).When(x => x.IntervalCount.HasValue).WithName("intervalCount").WithErrorCode("INVALID_INTERVAL");
        RuleFor(x => x.LeadDays).InclusiveBetween(0, 90).When(x => x.LeadDays.HasValue).WithName("leadDays").WithErrorCode("INVALID_LEAD_DAYS");
        RuleFor(x => x.Priority).Must(p => p is null || Priorities.All.Contains(p)).WithName("priority").WithErrorCode("INVALID_PRIORITY");
        RuleFor(x => x.EstimatedMinutes).InclusiveBetween(1, 100_000).When(x => x.EstimatedMinutes.HasValue).WithName("estimatedMinutes").WithErrorCode("INVALID_ESTIMATE");
        RuleFor(x => x.EstimatedCost).GreaterThanOrEqualTo(0).When(x => x.EstimatedCost.HasValue).WithName("estimatedCost").WithErrorCode("INVALID_COST");
        RuleFor(x => x.Instructions).MaximumLength(2000).WithName("instructions");
        RuleFor(x => x.Checklist).Must(c => c is null || c.Count <= 100).WithName("checklist").WithMessage("A checklist can have up to 100 items.").WithErrorCode("CHECKLIST_TOO_LONG");
        RuleForEach(x => x.Checklist).NotEmpty().MaximumLength(300).WithName("checklist").WithErrorCode("INVALID_CHECKLIST_ITEM");
    }
}

public interface IPlanService
{
    Task<Result<PagedList<PlanListItem>>> ListAsync(string? search, string? assetTag, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken);

    Task<Result<PlanDetails>> GetAsync(string code, CancellationToken cancellationToken);

    Task<Result<PlanSaved>> SaveAsync(string code, SavePlanRequest request, CancellationToken cancellationToken);

    Task<Result<WorkOrdersGenerated>> GenerateNowAsync(string code, CancellationToken cancellationToken);
}

public sealed class PlanService(IPlanRepository repository) : IPlanService
{
    private static readonly Error NotFound = Error.NotFound("PLAN_NOT_FOUND", "The maintenance plan does not exist.");

    public async Task<Result<PagedList<PlanListItem>>> ListAsync(string? search, string? assetTag, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken) =>
        await repository.ListAsync(Text.Clean(search), Text.Upper(assetTag), includeInactive, Math.Max(1, page), Math.Clamp(pageSize, 1, 200), cancellationToken).ConfigureAwait(false);

    public async Task<Result<PlanDetails>> GetAsync(string code, CancellationToken cancellationToken)
    {
        if (!Codes.TryCode(code, out var c))
        {
            return NotFound;
        }

        var plan = await repository.GetAsync(c, cancellationToken).ConfigureAwait(false);
        return plan is null ? NotFound : plan;
    }

    public async Task<Result<PlanSaved>> SaveAsync(string code, SavePlanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Codes.TryCode(code, out var c))
        {
            return Error.Validation("INVALID_CODE", "Use letters, digits and . _ - (up to 50).", "code");
        }

        if (!Text.TryRowVersion(request.RowVersion, out var expected))
        {
            return Text.InvalidRowVersion;
        }

        var items = request.Checklist?.Select(i => i.Trim()).Where(i => i.Length > 0).ToList();
        var fields = new PlanFields(
            request.Name.Trim(), request.AssetTag.Trim().ToUpperInvariant(), request.Frequency, request.IntervalCount ?? 1, request.StartDate,
            request.LeadDays ?? 0, request.Priority ?? "Medium", Text.Clean(request.AssignedUserName), request.EstimatedMinutes, request.EstimatedCost,
            Text.Clean(request.Instructions), items is { Count: > 0 } ? JsonSerializer.Serialize(items) : null, request.IsActive);
        var created = await repository.SaveAsync(c, fields, expected, cancellationToken).ConfigureAwait(false);
        return new PlanSaved(c, created);
    }

    public async Task<Result<WorkOrdersGenerated>> GenerateNowAsync(string code, CancellationToken cancellationToken)
    {
        if (!Codes.TryCode(code, out var c))
        {
            return NotFound;
        }

        return new WorkOrdersGenerated(await repository.GenerateDueAsync(c, null, cancellationToken).ConfigureAwait(false));
    }
}
