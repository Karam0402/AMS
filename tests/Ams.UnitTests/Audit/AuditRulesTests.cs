using Ams.Audit.Domain;

namespace Ams.UnitTests.Audit;

public class AuditRulesTests
{
    [Theory]
    [InlineData("Planned", true, false, false, "Start,Cancel")]
    [InlineData("Planned", false, true, true, "")]
    [InlineData("InProgress", false, true, false, "Submit")]
    [InlineData("InProgress", true, false, false, "Submit,Cancel")]
    [InlineData("Verified", false, false, true, "Approve,Recount")]
    [InlineData("DiscrepancyFound", true, false, false, "Review,Recount")]
    [InlineData("UnderReview", true, false, false, "Recount")]
    [InlineData("UnderReview", false, false, true, "Approve,Recount")]
    [InlineData("Approved", false, false, true, "Close")]
    [InlineData("Closed", true, true, true, "")]
    public void Next_steps_depend_on_status_and_role(string status, bool manage, bool auditor, bool approve, string expected) =>
        Assert.Equal(expected, string.Join(',', AuditRules.NextSteps(status, manage, auditor, approve)));

    [Theory]
    [InlineData(" fy26-hq ", true, "FY26-HQ")]
    [InlineData("A/B", false, "A/B")]
    [InlineData("", false, "")]
    public void Codes_are_upper_case_without_slashes(string input, bool ok, string code)
    {
        Assert.Equal(ok, AuditRules.TryCode(input, out var c));
        Assert.Equal(code, c);
    }
}
