using FluentValidation;

namespace Ams.Platform.Application.Roles;

public sealed record SaveRoleRequest(string Name, string? Description, IReadOnlyList<string> Permissions, string? RowVersion);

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
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}
