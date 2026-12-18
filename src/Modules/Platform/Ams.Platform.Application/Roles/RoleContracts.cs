using Ams.Platform.Application.Abstractions;
using FluentValidation;

namespace Ams.Platform.Application.Roles;

/// <summary>Products: the role's level in each product (1 View, 2 Use, 3 Manage, 4 Full; leave a product out for none).
/// Permissions: extra permissions on top of the levels. Products null keeps the role's levels unchanged.</summary>
public sealed record SaveRoleRequest(string Name, string? Description, IReadOnlyList<string> Permissions, string? RowVersion, IReadOnlyList<RoleProductLevel>? Products = null);

public sealed record RoleSaved(string Code, bool Created);

public sealed class SaveRoleRequestValidator : AbstractValidator<SaveRoleRequest>
{
    public SaveRoleRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100).WithErrorCode("INVALID_ROLE_NAME");
        RuleFor(x => x.Description).MaximumLength(500).WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.Permissions).NotNull().WithErrorCode("INVALID_PERMISSIONS")
            .Must(p => p is null || p.Count <= 2000).WithMessage("At most 2000 permissions.").WithErrorCode("INVALID_PERMISSIONS")
            .ForEach(p => p.NotEmpty().MaximumLength(150).WithErrorCode("INVALID_PERMISSIONS"));
        RuleForEach(x => x.Products).ChildRules(p =>
        {
            p.RuleFor(x => x.Product).NotEmpty().MaximumLength(50).WithErrorCode("INVALID_PRODUCTS");
            p.RuleFor(x => x.Level).InclusiveBetween(0, 4).WithMessage("A level is 0 (none) to 4 (Full).").WithErrorCode("INVALID_LEVEL");
        });
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}
