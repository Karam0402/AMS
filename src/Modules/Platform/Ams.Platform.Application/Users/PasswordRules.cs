using Ams.Platform.Domain.Users;
using Ams.SharedKernel.Results;

namespace Ams.Platform.Application.Users;

internal static class PasswordRules
{
    /// <summary>Checks a new password against the policy and returns one validation error per broken rule.</summary>
    public static IReadOnlyList<Error> Check(string password, string userName, int minimumLength, string field) =>
        PasswordPolicy.Check(password, userName, minimumLength)
            .Select(v => Error.Validation("WEAK_PASSWORD", PasswordPolicy.Describe(v, minimumLength), field))
            .ToList();
}
