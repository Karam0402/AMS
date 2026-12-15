using FluentValidation;

namespace Ams.Configuration.Application.Lookups;

public sealed record LookupItemInput(string Code, string Label, int? SortOrder, bool? IsActive);

public sealed record SaveLookupListRequest(string Name, bool? IsActive, IReadOnlyList<LookupItemInput> Items);

public sealed class SaveLookupListRequestValidator : AbstractValidator<SaveLookupListRequest>
{
    public const int MaxItems = 1000;

    public SaveLookupListRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_LIST_NAME");
        RuleFor(x => x.Items).NotNull().WithErrorCode("ITEMS_REQUIRED");
        RuleFor(x => x.Items.Count).LessThanOrEqualTo(MaxItems).When(x => x.Items is not null)
            .WithErrorCode("TOO_MANY_ITEMS").WithMessage($"A list can have at most {MaxItems} items.");
        RuleFor(x => x.Items).Must(items => items.Select(i => i.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count() == items.Count)
            .When(x => x.Items is not null).WithErrorCode("DUPLICATE_ITEM_CODE").WithMessage("Each item code must be unique.");
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.Code).NotEmpty().Matches("^[A-Za-z0-9_-]{1,50}$").WithErrorCode("INVALID_ITEM_CODE")
                .WithMessage("Item codes use 1 to 50 letters, digits, '-' or '_'.");
            item.RuleFor(i => i.Label).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_ITEM_LABEL");
        });
    }
}
