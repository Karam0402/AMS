using Ams.Maintenance.Domain;

namespace Ams.UnitTests.Maintenance;

public class MaintenanceRulesTests
{
    [Theory]
    [InlineData("Open", "Start", true)]
    [InlineData("Open", "Complete", false)]
    [InlineData("InProgress", "Complete", true)]
    [InlineData("InProgress", "Start", false)]
    [InlineData("OnHold", "Start", true)]
    [InlineData("Completed", "Save", false)]
    [InlineData("Cancelled", "Assign", false)]
    public void Work_order_steps_depend_on_status(string status, string action, bool allowed) =>
        Assert.Equal(allowed, WorkOrderRules.AllowedActions(status).Contains(action));

    [Fact]
    public void Only_managers_assign_or_cancel()
    {
        Assert.True(WorkOrderRules.IsManagerOnly("Assign"));
        Assert.True(WorkOrderRules.IsManagerOnly("Cancel"));
        Assert.False(WorkOrderRules.IsManagerOnly("Complete"));
    }

    [Theory]
    [InlineData("Resolved", "Closed", true)]
    [InlineData("Resolved", "InProgress", true)]
    [InlineData("Closed", "InProgress", true)]
    [InlineData("New", "InProgress", false)]
    [InlineData("InProgress", "Resolved", false)]
    public void Reporters_may_only_close_or_reopen(string from, string to, bool allowed) =>
        Assert.Equal(allowed, TicketRules.ReporterMay(from, to));

    [Theory]
    [InlineData("wo-2026-00001", true)]
    [InlineData("WO/1", false)]
    [InlineData("", false)]
    public void Numbers_are_normalised(string input, bool ok) => Assert.Equal(ok, Codes.TryNumber(input, out _));
}
