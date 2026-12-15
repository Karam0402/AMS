using Ams.Platform.Domain.Users;

namespace Ams.UnitTests.Platform;

public class PasswordPolicyTests
{
    [Theory]
    [InlineData("Kettle-Moon-42")]
    [InlineData("blue river 9 stones")]
    [InlineData("ZXq7#mPl2v")]
    public void Strong_passwords_pass(string password) =>
        Assert.Empty(PasswordPolicy.Check(password, "jsmith"));

    [Fact]
    public void Short_password_is_refused() =>
        Assert.Contains(PasswordRuleViolation.TooShort, PasswordPolicy.Check("Ab1!xyz", "jsmith"));

    [Fact]
    public void Tenant_minimum_raises_the_length() =>
        Assert.Contains(PasswordRuleViolation.TooShort, PasswordPolicy.Check("Kettle-Moon-42", "jsmith", minimumLength: 16));

    [Fact]
    public void Tenant_minimum_cannot_go_below_ten() =>
        Assert.Contains(PasswordRuleViolation.TooShort, PasswordPolicy.Check("Ab1!xyzQ", "jsmith", minimumLength: 6));

    [Fact]
    public void Two_character_kinds_are_not_enough() =>
        Assert.Contains(PasswordRuleViolation.TooFewCharacterKinds, PasswordPolicy.Check("kettlemoonriver42", "jsmith"));

    [Fact]
    public void User_name_inside_the_password_is_refused() =>
        Assert.Contains(PasswordRuleViolation.ContainsUserName, PasswordPolicy.Check("My-JSmith-2025", "jsmith"));

    [Theory]
    [InlineData("Password123!")]
    [InlineData("Qwerty2025!!")]
    [InlineData("1234567890")]
    public void Common_passwords_and_common_words_with_a_suffix_are_refused(string password) =>
        Assert.Contains(PasswordRuleViolation.Common, PasswordPolicy.Check(password, "jsmith"));

    [Fact]
    public void Over_128_characters_is_refused() =>
        Assert.Contains(PasswordRuleViolation.TooLong, PasswordPolicy.Check(new string('a', 120) + "BCDE12345", "jsmith"));

    [Fact]
    public void Every_violation_has_a_message()
    {
        foreach (var v in Enum.GetValues<PasswordRuleViolation>())
        {
            Assert.False(string.IsNullOrWhiteSpace(PasswordPolicy.Describe(v)));
        }
    }
}
