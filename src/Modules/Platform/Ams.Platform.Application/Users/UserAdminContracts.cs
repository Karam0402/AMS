using Ams.Platform.Domain.Users;
using FluentValidation;

namespace Ams.Platform.Application.Users;

/// <summary>A new user. The administrator gives a temporary password; the user must change it at first sign-in, within 72 hours.</summary>
public sealed record CreateUserRequest(
    string UserName,
    string DisplayName,
    string? Email,
    string? Phone,
    string? DepartmentCode,
    string? LocationCode,
    string TemporaryPassword,
    IReadOnlyList<string> Roles);

public sealed record UpdateUserRequest(
    string DisplayName,
    string? Email,
    string? Phone,
    string? DepartmentCode,
    string? LocationCode,
    bool IsActive,
    string? RowVersion);

public sealed record SetUserRolesRequest(IReadOnlyList<string> Roles);

public sealed record ResetPasswordRequest(string TemporaryPassword);

public sealed record UserCreated(Guid UserId);

public sealed record SessionsRevoked(int Revoked);

internal static class UserRules
{
    public const string CodePattern = "^[A-Za-z0-9_-]+$";

    public static void Roles<T>(IRuleBuilder<T, IReadOnlyList<string>> rule) =>
        rule.NotNull().WithErrorCode("INVALID_ROLES")
            .Must(r => r is null || r.Count <= 50).WithMessage("At most 50 roles.").WithErrorCode("INVALID_ROLES")
            .ForEach(code => code.NotEmpty().MaximumLength(50).Matches(CodePattern).WithErrorCode("INVALID_ROLES"));
}

public sealed class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator()
    {
        RuleFor(x => x.UserName).NotEmpty().MaximumLength(100).Matches(@"^[A-Za-z0-9._@-]+$")
            .WithMessage("User names use letters, digits, dot, underscore, hyphen and @.").WithErrorCode("INVALID_USER_NAME");
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_DISPLAY_NAME");
        RuleFor(x => x.Email).MaximumLength(256).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email)).WithErrorCode("INVALID_EMAIL");
        RuleFor(x => x.Phone).MaximumLength(50).WithErrorCode("INVALID_PHONE");
        RuleFor(x => x.DepartmentCode).MaximumLength(50).WithErrorCode("INVALID_DEPARTMENT");
        RuleFor(x => x.LocationCode).MaximumLength(50).WithErrorCode("INVALID_LOCATION");
        RuleFor(x => x.TemporaryPassword).NotEmpty().MaximumLength(PasswordPolicy.MaximumLength).WithErrorCode("INVALID_PASSWORD");
        UserRules.Roles(RuleFor(x => x.Roles));
    }
}

public sealed class UpdateUserRequestValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserRequestValidator()
    {
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_DISPLAY_NAME");
        RuleFor(x => x.Email).MaximumLength(256).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email)).WithErrorCode("INVALID_EMAIL");
        RuleFor(x => x.Phone).MaximumLength(50).WithErrorCode("INVALID_PHONE");
        RuleFor(x => x.DepartmentCode).MaximumLength(50).WithErrorCode("INVALID_DEPARTMENT");
        RuleFor(x => x.LocationCode).MaximumLength(50).WithErrorCode("INVALID_LOCATION");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public sealed class SetUserRolesRequestValidator : AbstractValidator<SetUserRolesRequest>
{
    public SetUserRolesRequestValidator() => UserRules.Roles(RuleFor(x => x.Roles));
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator() =>
        RuleFor(x => x.TemporaryPassword).NotEmpty().MaximumLength(PasswordPolicy.MaximumLength).WithErrorCode("INVALID_PASSWORD");
}
