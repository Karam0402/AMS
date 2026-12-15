using Ams.Platform.Domain.Users;
using FluentValidation;

namespace Ams.Platform.Application.Account;

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(256).WithErrorCode("INVALID_PASSWORD");
        RuleFor(x => x.NewPassword).NotEmpty().MaximumLength(PasswordPolicy.MaximumLength).WithErrorCode("INVALID_PASSWORD");
    }
}
