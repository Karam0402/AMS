using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ams.Maintenance.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.IntegrationTests;

/// <summary>Phase 5: maintenance plans, work orders, tickets with SLA, workflow and escalation.</summary>
[Collection(ApiCollection.Name)]
public class MaintenanceTests(AmsApiFixture fixture)
{
    private async Task<HttpClient> SignInAsync(string user = "admin", string? password = null)
    {
        var client = fixture.Factory.CreateClient();
        return client.WithToken((await client.SignInAsync("MAINT", user, password ?? AmsApiFixture.AdminPassword)).Access);
    }

    /// <summary>A user with exactly these permissions, signed in.</summary>
    private async Task<(HttpClient Client, string UserName)> UserAsync(params string[] permissions)
    {
        var name = "u" + Guid.NewGuid().ToString("N")[..8];
        await fixture.CreateUserWithPermissionsAsync(fixture.Maint.TenantId, name, AmsApiFixture.ReaderPassword, permissions);
        return (await SignInAsync(name, AmsApiFixture.ReaderPassword), name);
    }

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var body = await response.ReadEnvelopeAsync();
        Assert.True(response.IsSuccessStatusCode, body.ToString());
        return body.GetProperty("data");
    }

    private static async Task<string> ErrorAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.ReadEnvelopeAsync();
        Assert.True(expected == response.StatusCode, $"{response.StatusCode}: {body}");
        return body.GetProperty("errors")[0].GetProperty("code").GetString()!;
    }

    private static string Prefix() => "M" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();

    private static async Task<string> AssetAsync(HttpClient c, string p)
    {
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/asset/categories/{p}C", new { name = "Plant " + p, isActive = true }));
        await DataAsync(await c.PutAsJsonAsync($"/api/v1/platform/locations/{p}L", new { name = "Plant room " + p, locationType = "Building", isActive = true }));
        var asset = await DataAsync(await c.PostAsJsonAsync("/api/v1/asset/assets", new { name = "Pump " + p, categoryCode = p + "C", locationCode = p + "L" }));
        return asset.GetProperty("assetTag").GetString()!;
    }

    private async Task<int> RunJobsAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<MaintenanceJobs>().RunAsync(CancellationToken.None)).WorkOrders;
    }

    private static object Step(JsonElement wo, bool[]? done = null, decimal labor = 0, int downtime = 0) => new
    {
        checklist = done?.Select(d => new { done = d, note = (string?)null }),
        laborCost = labor,
        partsCost = 0m,
        otherCost = 0m,
        downtimeMinutes = downtime,
        rowVersion = wo.GetProperty("rowVersion").GetString(),
    };

    [Fact]
    public async Task A_plan_creates_a_work_order_that_its_technician_completes()
    {
        var admin = await SignInAsync();
        var p = Prefix();
        var tag = await AssetAsync(admin, p);
        var (tech, techName) = await UserAsync("Maintenance.WorkOrders.Read", "Maintenance.WorkOrders.Execute");
        var (other, _) = await UserAsync("Maintenance.WorkOrders.Read", "Maintenance.WorkOrders.Execute");

        var saved = await DataAsync(await admin.PutAsJsonAsync($"/api/v1/maintenance/plans/{p}PM", new
        {
            name = "Monthly service " + p,
            assetTag = tag,
            frequency = "Monthly",
            startDate = DateTime.UtcNow.AddDays(10).ToString("yyyy-MM-dd"),
            leadDays = 3,
            assignedUserName = techName,
            checklist = new[] { "Check oil", "Replace filter" },
            isActive = true,
        }));
        Assert.True(saved.GetProperty("created").GetBoolean());
        var plan = await DataAsync(await admin.GetAsync($"/api/v1/maintenance/plans/{p}PM"));
        Assert.Equal(5, plan.GetProperty("upcomingDates").GetString()!.Split(',').Length);

        // Not due yet (10 days away, 3 days lead), so the job leaves it alone; "generate now" creates it.
        await RunJobsAsync();
        var none = await DataAsync(await admin.GetAsync($"/api/v1/maintenance/work-orders?assetTag={tag}"));
        Assert.Equal(0, none.GetProperty("total").GetInt64());
        var generated = await DataAsync(await admin.PostAsync($"/api/v1/maintenance/plans/{p}PM/generate", null));
        var no = Assert.Single(generated.GetProperty("workOrderNumbers").EnumerateArray()).GetString()!;
        Assert.StartsWith("WO-", no, StringComparison.Ordinal);

        var wo = await DataAsync(await tech.GetAsync($"/api/v1/maintenance/work-orders/{no}"));
        Assert.Equal("Preventive", wo.GetProperty("workType").GetString());
        Assert.Contains("Check oil", wo.GetProperty("checklistJson").GetString(), StringComparison.Ordinal);
        Assert.Equal(["Save", "Start"], wo.GetProperty("allowedActions").EnumerateArray().Select(a => a.GetString()));

        // Someone else's work order, and manager-only steps, are refused.
        Assert.Equal("NOT_ASSIGNED", await ErrorAsync(await other.PostAsJsonAsync($"/api/v1/maintenance/work-orders/{no}/start", Step(wo)), HttpStatusCode.Forbidden));
        Assert.Equal("MANAGER_ONLY", await ErrorAsync(await tech.PostAsJsonAsync($"/api/v1/maintenance/work-orders/{no}/cancel", Step(wo)), HttpStatusCode.Forbidden));

        wo = await DataAsync(await tech.PostAsJsonAsync($"/api/v1/maintenance/work-orders/{no}/start", Step(wo)));
        Assert.Equal("InProgress", wo.GetProperty("status").GetString());
        Assert.Equal("CHECKLIST_INCOMPLETE", await ErrorAsync(await tech.PostAsJsonAsync($"/api/v1/maintenance/work-orders/{no}/complete", Step(wo, [true, false])), HttpStatusCode.Conflict));

        wo = await DataAsync(await tech.PostAsJsonAsync($"/api/v1/maintenance/work-orders/{no}/complete", Step(wo, [true, true], labor: 1500m, downtime: 90)));
        Assert.Equal("Completed", wo.GetProperty("status").GetString());
        Assert.Equal(1500m, wo.GetProperty("totalCost").GetDecimal());

        var summary = await DataAsync(await admin.GetAsync($"/api/v1/maintenance/assets/{tag}/summary"));
        Assert.Equal(1, summary.GetProperty("completedWorkOrders").GetInt32());
        Assert.Equal(90, summary.GetProperty("downtimeMinutes").GetInt32());
        Assert.Equal(1500m, summary.GetProperty("maintenanceCost").GetDecimal());
        Assert.False(summary.GetProperty("nextPlannedDate").ValueKind == JsonValueKind.Null);

        var dashboard = await DataAsync(await admin.GetAsync("/api/v1/maintenance/dashboard"));
        Assert.True(dashboard.GetProperty("totals").GetProperty("completedThisMonth").GetInt32() >= 1);
    }

    [Fact]
    public async Task The_job_creates_due_work_orders_once_and_moves_the_plan_on()
    {
        var admin = await SignInAsync();
        var p = Prefix();
        var tag = await AssetAsync(admin, p);
        await DataAsync(await admin.PutAsJsonAsync($"/api/v1/maintenance/plans/{p}D", new
        {
            name = "Weekly check " + p,
            assetTag = tag,
            frequency = "Weekly",
            startDate = DateTime.UtcNow.ToString("yyyy-MM-dd"),
            isActive = true,
        }));

        await RunJobsAsync();
        await RunJobsAsync();
        var list = await DataAsync(await admin.GetAsync($"/api/v1/maintenance/work-orders?assetTag={tag}"));
        Assert.Equal(1, list.GetProperty("total").GetInt64());
        var plan = await DataAsync(await admin.GetAsync($"/api/v1/maintenance/plans/{p}D"));
        Assert.Equal(DateTime.UtcNow.Date.AddDays(7), plan.GetProperty("nextDueDate").GetDateTime().Date);

        // Corrective work order and the overdue filter.
        var corrective = await DataAsync(await admin.PostAsJsonAsync("/api/v1/maintenance/work-orders", new
        {
            assetTag = tag,
            title = "Leak " + p,
            priority = "High",
            dueDate = DateTime.UtcNow.AddDays(-2).ToString("yyyy-MM-dd"),
        }));
        Assert.True(corrective.GetProperty("isOverdue").GetBoolean());
        var overdue = await DataAsync(await admin.GetAsync($"/api/v1/maintenance/work-orders?assetTag={tag}&overdue=true"));
        Assert.Equal(corrective.GetProperty("workOrderNo").GetString(), Assert.Single(overdue.GetProperty("items").EnumerateArray()).GetProperty("workOrderNo").GetString());
    }

    private static async Task CategoryAsync(HttpClient admin, string code, string? escalateTo = null) =>
        await DataAsync(await admin.PutAsJsonAsync($"/api/v1/tickets/categories/{code}", new { name = "Hardware " + code, defaultPriority = "High", escalationUserName = escalateTo, isActive = true }));

    [Fact]
    public async Task Tickets_follow_the_workflow_with_reporter_and_agent_rights()
    {
        var admin = await SignInAsync();
        var p = Prefix();
        await CategoryAsync(admin, p + "HW");
        var (raiser, raiserName) = await UserAsync("Ticket.Tickets.Raise");
        var (stranger, _) = await UserAsync("Ticket.Tickets.Raise");
        var (agent, agentName) = await UserAsync("Ticket.Tickets.Read", "Ticket.Tickets.Work");

        var ticket = await DataAsync(await raiser.PostAsJsonAsync("/api/v1/tickets", new { title = "Laptop will not boot " + p, categoryCode = p + "HW", severity = "S2" }));
        var no = ticket.GetProperty("ticketNo").GetString()!;
        Assert.StartsWith("TKT-", no, StringComparison.Ordinal);
        Assert.Equal("High", ticket.GetProperty("priority").GetString());
        Assert.Equal("New", ticket.GetProperty("status").GetString());
        Assert.Empty(ticket.GetProperty("nextStatuses").EnumerateArray());

        // Raisers cannot pick an assignee, cannot see other people's tickets, and cannot move tickets along.
        Assert.Equal(HttpStatusCode.Forbidden, (await raiser.PostAsJsonAsync("/api/v1/tickets", new { title = "x", categoryCode = p + "HW", assignedUserName = agentName })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/tickets/{no}")).StatusCode);
        Assert.DoesNotContain((await DataAsync(await stranger.GetAsync("/api/v1/tickets"))).GetProperty("items").EnumerateArray(), t => t.GetProperty("ticketNo").GetString() == no);
        Assert.Equal("AGENT_ONLY", await ErrorAsync(await raiser.PostAsJsonAsync($"/api/v1/tickets/{no}/status", new { status = "InProgress" }), HttpStatusCode.Forbidden));

        ticket = await DataAsync(await agent.PostAsJsonAsync($"/api/v1/tickets/{no}/assign", new { assignedUserName = agentName }));
        Assert.Equal("Assigned", ticket.GetProperty("status").GetString());
        Assert.False(ticket.GetProperty("firstRespondedAt").ValueKind == JsonValueKind.Null);

        await DataAsync(await agent.PostAsJsonAsync($"/api/v1/tickets/{no}/comments", new { body = "Checking the disk", isInternal = true }));
        await DataAsync(await agent.PostAsJsonAsync($"/api/v1/tickets/{no}/comments", new { body = "We are on it", isInternal = false }));
        var seen = await DataAsync(await raiser.GetAsync($"/api/v1/tickets/{no}/activity"));
        Assert.Equal("We are on it", Assert.Single(seen.GetProperty("comments").EnumerateArray()).GetProperty("body").GetString());

        // On hold pauses the SLA: the resolution target moves on when work resumes.
        var due = ticket.GetProperty("resolutionDueAt").GetDateTime();
        ticket = await DataAsync(await agent.PostAsJsonAsync($"/api/v1/tickets/{no}/status", new { status = "OnHold", remarks = "Waiting for part" }));
        await fixture.ExecuteAsOwnerAsync(fixture.Maint.TenantId, $"UPDATE Ticket.Ticket SET OnHoldSince = DATEADD(MINUTE, -120, OnHoldSince) WHERE TicketNo = N'{no}';");
        ticket = await DataAsync(await agent.PostAsJsonAsync($"/api/v1/tickets/{no}/status", new { status = "InProgress" }));
        Assert.InRange((ticket.GetProperty("resolutionDueAt").GetDateTime() - due).TotalMinutes, 119, 121);

        Assert.Equal("RESOLUTION_REQUIRED", await ErrorAsync(await agent.PostAsJsonAsync($"/api/v1/tickets/{no}/status", new { status = "Resolved" }), HttpStatusCode.BadRequest));
        ticket = await DataAsync(await agent.PostAsJsonAsync($"/api/v1/tickets/{no}/status", new { status = "Resolved", resolution = "Replaced the SSD", rootCause = "Disk failure" }));
        Assert.Equal("Resolved", ticket.GetProperty("status").GetString());

        // The reporter may reopen or close their resolved ticket.
        var mine = await DataAsync(await raiser.GetAsync($"/api/v1/tickets/{no}"));
        Assert.Equal(["Closed", "InProgress"], mine.GetProperty("nextStatuses").EnumerateArray().Select(s => s.GetString()!).Order());
        mine = await DataAsync(await raiser.PostAsJsonAsync($"/api/v1/tickets/{no}/status", new { status = "InProgress", remarks = "Still failing" }));
        Assert.Equal(1, mine.GetProperty("reopenCount").GetInt32());
        await DataAsync(await agent.PostAsJsonAsync($"/api/v1/tickets/{no}/status", new { status = "Resolved", resolution = "Replaced the cable as well" }));
        mine = await DataAsync(await raiser.PostAsJsonAsync($"/api/v1/tickets/{no}/status", new { status = "Closed" }));
        Assert.Equal("Closed", mine.GetProperty("status").GetString());

        var activity = await DataAsync(await agent.GetAsync($"/api/v1/tickets/{no}/activity"));
        Assert.Contains(activity.GetProperty("events").EnumerateArray(), e => e.GetProperty("eventType").GetString() == "Reopened");
        Assert.Equal(2, activity.GetProperty("comments").GetArrayLength());
        _ = raiserName;
    }

    [Fact]
    public async Task Late_tickets_are_escalated_and_the_workflow_can_be_configured()
    {
        var admin = await SignInAsync();
        var p = Prefix();
        await CategoryAsync(admin, p + "NET", escalateTo: "admin");
        var ticket = await DataAsync(await admin.PostAsJsonAsync("/api/v1/tickets", new { title = "Network down " + p, categoryCode = p + "NET", priority = "Critical" }));
        var no = ticket.GetProperty("ticketNo").GetString()!;

        await fixture.ExecuteAsOwnerAsync(fixture.Maint.TenantId,
            $"UPDATE Ticket.Ticket SET CreatedAt = DATEADD(HOUR, -10, CreatedAt), ResponseDueAt = DATEADD(HOUR, -10, ResponseDueAt), ResolutionDueAt = DATEADD(HOUR, -10, ResolutionDueAt) WHERE TicketNo = N'{no}';");
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var (_, escalated) = await scope.ServiceProvider.GetRequiredService<MaintenanceJobs>().RunAsync(CancellationToken.None);
            Assert.True(escalated >= 1);
        }

        ticket = await DataAsync(await admin.GetAsync($"/api/v1/tickets/{no}"));
        Assert.Equal(2, ticket.GetProperty("escalationLevel").GetInt32()); // 10 hours past a 4-hour target is more than half again
        Assert.True(ticket.GetProperty("resolutionBreached").GetBoolean());
        Assert.Equal("Administrator", ticket.GetProperty("escalatedToName").GetString());
        var breached = await DataAsync(await admin.GetAsync($"/api/v1/tickets?breached=true&search={no}"));
        Assert.Equal(1, breached.GetProperty("total").GetInt64());

        // A custom workflow without New -> Resolved refuses that step; bad workflows are refused.
        Assert.Equal("CLOSE_FROM_RESOLVED", await ErrorAsync(await admin.PutAsJsonAsync("/api/v1/tickets/settings", new
        {
            workflow = new[] { new { from = "New", to = "Closed" } },
        }), HttpStatusCode.BadRequest));
        var settings = await DataAsync(await admin.PutAsJsonAsync("/api/v1/tickets/settings", new
        {
            sla = new[] { new { priority = "Low", responseMinutes = 600, resolutionMinutes = 6000 } },
            workflow = new[]
            {
                new { from = "New", to = "Assigned" }, new { from = "Assigned", to = "InProgress" }, new { from = "InProgress", to = "Resolved" },
                new { from = "Resolved", to = "Closed" }, new { from = "Resolved", to = "InProgress" },
            },
        }));
        Assert.True(settings.GetProperty("isCustomWorkflow").GetBoolean());
        Assert.Equal(600, settings.GetProperty("sla").EnumerateArray().Single(s => s.GetProperty("priority").GetString() == "Low").GetProperty("responseMinutes").GetInt32());

        var second = await DataAsync(await admin.PostAsJsonAsync("/api/v1/tickets", new { title = "Printer " + p, categoryCode = p + "NET", priority = "Low" }));
        var no2 = second.GetProperty("ticketNo").GetString()!;
        Assert.Equal(["Assigned"], second.GetProperty("nextStatuses").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal("INVALID_TRANSITION", await ErrorAsync(await admin.PostAsJsonAsync($"/api/v1/tickets/{no2}/status", new { status = "Resolved", resolution = "x" }), HttpStatusCode.Conflict));

        // Restore the built-in workflow so other tests are unaffected.
        await DataAsync(await admin.PutAsJsonAsync("/api/v1/tickets/settings", new { workflow = Array.Empty<object>() }));
    }

    [Fact]
    public async Task The_SLA_clock_can_count_only_working_days_and_hours()
    {
        var admin = await SignInAsync();
        var p = Prefix();
        await CategoryAsync(admin, p + "WT");
        var days = Enumerable.Range(1, 7).Select(d => new { day = d, isWorking = d <= 5, startTime = "09:00", endTime = "17:00" }).ToArray();

        Assert.Equal("NO_WORKING_DAY", await ErrorAsync(await admin.PutAsJsonAsync("/api/v1/tickets/settings", new
        {
            clock = new { mode = "Working", days = days.Select(d => new { d.day, isWorking = false, d.startTime, d.endTime }) },
        }), HttpStatusCode.BadRequest));
        Assert.Equal("INVALID_HOURS", await ErrorAsync(await admin.PutAsJsonAsync("/api/v1/tickets/settings", new
        {
            clock = new { mode = "Working", days = days.Select(d => new { d.day, d.isWorking, startTime = "18:00", d.endTime }) },
        }), HttpStatusCode.BadRequest));

        try
        {
            var settings = await DataAsync(await admin.PutAsJsonAsync("/api/v1/tickets/settings", new
            {
                sla = new[] { new { priority = "Medium", responseMinutes = 60, resolutionMinutes = 480 } },
                clock = new { mode = "Working", days, holidays = new[] { new { date = "2027-01-25", name = "Holiday " + p } } },
            }));
            var clock = settings.GetProperty("clock");
            Assert.Equal("Working", clock.GetProperty("mode").GetString());
            Assert.Equal(7, clock.GetProperty("days").GetArrayLength());
            Assert.Equal("17:00", clock.GetProperty("days")[0].GetProperty("endTime").GetString());
            Assert.Equal("2027-01-25", Assert.Single(clock.GetProperty("holidays").EnumerateArray()).GetProperty("date").GetString());

            // Raised Friday 22 Jan 2027 at 16:30 India time (11:00 UTC). Monday is a holiday and the weekend is off, so a
            // 60-minute response is due Tuesday 09:30 and an 8-hour resolution Tuesday 16:30 (30 minutes on Friday + 7.5 hours).
            var ticket = await DataAsync(await admin.PostAsJsonAsync("/api/v1/tickets", new { title = "Working time " + p, categoryCode = p + "WT", priority = "Low" }));
            var no = ticket.GetProperty("ticketNo").GetString()!;
            await fixture.ExecuteAsOwnerAsync(fixture.Maint.TenantId, $"UPDATE Ticket.Ticket SET CreatedAt = '2027-01-22T11:00:00' WHERE TicketNo = N'{no}';");
            ticket = await DataAsync(await admin.GetAsync($"/api/v1/tickets/{no}"));
            ticket = await DataAsync(await admin.PutAsJsonAsync($"/api/v1/tickets/{no}", new
            {
                title = "Working time " + p, categoryCode = p + "WT", priority = "Medium", severity = ticket.GetProperty("severity").GetString(),
                rowVersion = ticket.GetProperty("rowVersion").GetString(),
            }));
            Assert.Equal(new DateTime(2027, 1, 26, 4, 0, 0), ticket.GetProperty("responseDueAt").GetDateTime());
            Assert.Equal(new DateTime(2027, 1, 26, 11, 0, 0), ticket.GetProperty("resolutionDueAt").GetDateTime());
        }
        finally
        {
            // Back to the 24 x 7 clock so the other tests' due times are unaffected.
            await DataAsync(await admin.PutAsJsonAsync("/api/v1/tickets/settings", new { clock = new { mode = "24x7", days, holidays = Array.Empty<object>() } }));
        }
    }

    [Fact]
    public async Task A_ticket_about_an_asset_becomes_a_work_order()
    {
        var admin = await SignInAsync();
        var p = Prefix();
        var tag = await AssetAsync(admin, p);
        await CategoryAsync(admin, p + "MEC");
        var ticket = await DataAsync(await admin.PostAsJsonAsync("/api/v1/tickets", new { title = "Pump noisy " + p, categoryCode = p + "MEC", assetTag = tag }));
        var no = ticket.GetProperty("ticketNo").GetString()!;

        var wo = await DataAsync(await admin.PostAsJsonAsync($"/api/v1/tickets/{no}/work-order", new { title = "Inspect bearing " + p }));
        Assert.Equal(tag, wo.GetProperty("assetTag").GetString());
        Assert.Equal(no, wo.GetProperty("ticketNo").GetString());
        Assert.Equal("Corrective", wo.GetProperty("workType").GetString());

        var summary = await DataAsync(await admin.GetAsync($"/api/v1/maintenance/assets/{tag}/summary"));
        Assert.Equal(1, summary.GetProperty("openTickets").GetInt32());
        Assert.Equal(1, summary.GetProperty("openWorkOrders").GetInt32());

        var activity = await DataAsync(await admin.GetAsync($"/api/v1/tickets/{no}/activity"));
        Assert.Contains(activity.GetProperty("events").EnumerateArray(), e => e.GetProperty("eventType").GetString() == "WorkOrderCreated");

        var board = await DataAsync(await admin.GetAsync("/api/v1/tickets/dashboard"));
        Assert.True(board.GetProperty("totals").GetProperty("openCount").GetInt32() >= 1);
        Assert.Equal(14, board.GetProperty("trend").GetArrayLength());
    }
}
