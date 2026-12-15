using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Ams.IntegrationTests;

/// <summary>Phase 3 step 1: users, roles, password rules, sessions and settings, through the real API and database.</summary>
[Collection(ApiCollection.Name)]
public class UserAdministrationTests(AmsApiFixture fixture)
{
    private const string Temp = "Temp-Pass-2026x";

    private async Task<HttpClient> AdminAsync()
    {
        var client = fixture.Factory.CreateClient();
        return client.WithToken((await client.SignInAsync("PEOPLE", "admin", AmsApiFixture.AdminPassword)).Access);
    }

    private static string Unique(string prefix) => prefix + Guid.NewGuid().ToString("N")[..6];

    private static async Task<Guid> CreateUserAsync(HttpClient admin, string userName, string[] roles, string password = Temp)
    {
        var response = await admin.PostAsJsonAsync("/api/v1/platform/users", new { userName, displayName = userName, temporaryPassword = password, roles });
        var body = await response.ReadEnvelopeAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body.ToString());
        return body.GetProperty("data").GetProperty("userId").GetGuid();
    }

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var body = await response.ReadEnvelopeAsync();
        Assert.True(response.IsSuccessStatusCode, body.ToString());
        return body.GetProperty("data");
    }

    [Fact]
    public async Task New_user_must_change_the_temporary_password_before_anything_else()
    {
        var admin = await AdminAsync();
        var name = Unique("new");
        await CreateUserAsync(admin, name, ["VIEWER"]);

        var user = fixture.Factory.CreateClient();
        var login = await user.LoginAsync("PEOPLE", name, Temp);
        var session = await DataAsync(login);
        Assert.True(session.GetProperty("user").GetProperty("mustChangePassword").GetBoolean());
        user.WithToken(session.GetProperty("accessToken").GetString()!);

        var blocked = await user.GetAsync("/api/v1/platform/roles");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal("PASSWORD_CHANGE_REQUIRED", (await blocked.ReadEnvelopeAsync()).ErrorCode());
        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/v1/me")).StatusCode);

        var weak = await user.PostAsJsonAsync("/api/v1/me/password", new { currentPassword = Temp, newPassword = "password" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal("WEAK_PASSWORD", (await weak.ReadEnvelopeAsync()).ErrorCode());

        var same = await user.PostAsJsonAsync("/api/v1/me/password", new { currentPassword = Temp, newPassword = Temp });
        Assert.Equal("PASSWORD_REUSED", (await same.ReadEnvelopeAsync()).ErrorCode());

        var changed = await user.PostAsJsonAsync("/api/v1/me/password", new { currentPassword = Temp, newPassword = "Kettle-Moon-42" });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        // The refresh token of this session still works and gives a token without the flag.
        var refreshed = await DataAsync(await user.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.GetProperty("refreshToken").GetString() }));
        Assert.False(refreshed.GetProperty("user").GetProperty("mustChangePassword").GetBoolean());
        user.WithToken(refreshed.GetProperty("accessToken").GetString()!);
        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/v1/platform/roles")).StatusCode);
    }

    [Fact]
    public async Task Expired_temporary_password_is_refused_at_sign_in()
    {
        var admin = await AdminAsync();
        var name = Unique("exp");
        var id = await CreateUserAsync(admin, name, ["VIEWER"]);
        await fixture.ExecuteAsOwnerAsync(fixture.People.TenantId,
            $"UPDATE Security.UserAccount SET TempPasswordExpiresAt = DATEADD(MINUTE, -1, SYSUTCDATETIME()) WHERE PublicId = '{id}';");

        var response = await fixture.Factory.CreateClient().LoginAsync("PEOPLE", name, Temp);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("TEMP_PASSWORD_EXPIRED", (await response.ReadEnvelopeAsync()).ErrorCode());
    }

    [Fact]
    public async Task Weak_temporary_password_and_duplicate_user_name_are_refused()
    {
        var admin = await AdminAsync();
        var name = Unique("dup");

        var weak = await admin.PostAsJsonAsync("/api/v1/platform/users", new { userName = name, displayName = name, temporaryPassword = "abc", roles = Array.Empty<string>() });
        Assert.Equal("WEAK_PASSWORD", (await weak.ReadEnvelopeAsync()).ErrorCode());

        await CreateUserAsync(admin, name, []);
        var again = await admin.PostAsJsonAsync("/api/v1/platform/users", new { userName = name.ToUpperInvariant(), displayName = name, temporaryPassword = Temp, roles = Array.Empty<string>() });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("USER_NAME_TAKEN", (await again.ReadEnvelopeAsync()).ErrorCode());
    }

    [Fact]
    public async Task List_filters_by_role_and_status()
    {
        var admin = await AdminAsync();
        var name = Unique("flt");
        var id = await CreateUserAsync(admin, name, ["VIEWER"]);

        var byRole = await DataAsync(await admin.GetAsync($"/api/v1/platform/users?role=viewer&search={name}"));
        Assert.Equal(id, byRole.GetProperty("items")[0].GetProperty("publicId").GetGuid());
        Assert.Equal("Viewer", byRole.GetProperty("items")[0].GetProperty("roles").GetString());

        var inactive = await DataAsync(await admin.GetAsync($"/api/v1/platform/users?status=inactive&search={name}"));
        Assert.Equal(0, inactive.GetProperty("items").GetArrayLength());

        var bad = await admin.GetAsync("/api/v1/platform/users?status=sleeping");
        Assert.Equal("INVALID_STATUS", (await bad.ReadEnvelopeAsync()).ErrorCode());
    }

    [Fact]
    public async Task Deactivating_a_user_ends_their_sessions_and_stale_edits_are_refused()
    {
        var admin = await AdminAsync();
        var name = Unique("off");
        var id = await CreateUserAsync(admin, name, ["VIEWER"]);
        var user = fixture.Factory.CreateClient();
        var session = await DataAsync(await user.LoginAsync("PEOPLE", name, Temp));

        var details = await DataAsync(await admin.GetAsync($"/api/v1/platform/users/{id}"));
        var rowVersion = details.GetProperty("rowVersion").GetString();
        var updated = await DataAsync(await admin.PutAsJsonAsync($"/api/v1/platform/users/{id}", new { displayName = "Gone", isActive = false, rowVersion }));
        Assert.False(updated.GetProperty("isActive").GetBoolean());

        var stale = await admin.PutAsJsonAsync($"/api/v1/platform/users/{id}", new { displayName = "Again", isActive = true, rowVersion });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("USER_CHANGED", (await stale.ReadEnvelopeAsync()).ErrorCode());

        var refresh = await user.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.GetProperty("refreshToken").GetString() });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Administrators_cannot_change_their_own_roles_or_deactivate_themselves()
    {
        var admin = await AdminAsync();
        var me = await DataAsync(await admin.GetAsync("/api/v1/me"));
        var myId = me.GetProperty("profile").GetProperty("publicId").GetGuid();

        var roles = await admin.PutAsJsonAsync($"/api/v1/platform/users/{myId}/roles", new { roles = new[] { "VIEWER" } });
        Assert.Equal("OWN_ROLES", (await roles.ReadEnvelopeAsync()).ErrorCode());

        var off = await admin.PutAsJsonAsync($"/api/v1/platform/users/{myId}", new { displayName = "Admin", isActive = false });
        Assert.Equal("OWN_ACCOUNT", (await off.ReadEnvelopeAsync()).ErrorCode());
    }

    [Fact]
    public async Task User_manager_without_admin_rights_cannot_grant_more_than_they_hold()
    {
        var admin = await AdminAsync();
        var roleCode = Unique("UM_").ToUpperInvariant();
        await DataAsync(await admin.PutAsJsonAsync($"/api/v1/platform/roles/{roleCode}",
            new { name = "User manager", permissions = new[] { "Platform.Users.Read", "Platform.Users.Manage" } }));
        var managerName = Unique("mgr");
        await CreateUserAsync(admin, managerName, [roleCode]);
        var target = await CreateUserAsync(admin, Unique("tgt"), []);

        var manager = fixture.Factory.CreateClient();
        var session = await DataAsync(await manager.LoginAsync("PEOPLE", managerName, Temp));
        manager.WithToken(session.GetProperty("accessToken").GetString()!);
        await DataAsync(await manager.PostAsJsonAsync("/api/v1/me/password", new { currentPassword = Temp, newPassword = "Kettle-Moon-42" }));
        var fresh = await DataAsync(await manager.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.GetProperty("refreshToken").GetString() }));
        manager.WithToken(fresh.GetProperty("accessToken").GetString()!);

        var toAdmin = await manager.PutAsJsonAsync($"/api/v1/platform/users/{target}/roles", new { roles = new[] { "ADMIN" } });
        Assert.Equal(HttpStatusCode.Forbidden, toAdmin.StatusCode);
        Assert.Equal("ROLE_ESCALATION", (await toAdmin.ReadEnvelopeAsync()).ErrorCode());

        var toViewer = await manager.PutAsJsonAsync($"/api/v1/platform/users/{target}/roles", new { roles = new[] { "VIEWER" } });
        Assert.Equal("ROLE_ESCALATION", (await toViewer.ReadEnvelopeAsync()).ErrorCode());

        var ok = await manager.PutAsJsonAsync($"/api/v1/platform/users/{target}/roles", new { roles = new[] { roleCode } });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Fact]
    public async Task Roles_can_be_created_edited_and_deleted_with_guards()
    {
        var admin = await AdminAsync();
        var code = Unique("R_").ToUpperInvariant();

        var created = await DataAsync(await admin.PutAsJsonAsync($"/api/v1/platform/roles/{code}",
            new { name = "Auditor", description = "Reads logs", permissions = new[] { "Platform.Logs.Read", "Platform.Audit.Read" } }));
        Assert.Equal(2, created.GetProperty("permissions").GetArrayLength());

        var unknown = await admin.PutAsJsonAsync($"/api/v1/platform/roles/{code}", new { name = "Auditor", permissions = new[] { "System.Tenants.Manage" } });
        Assert.Equal("UNKNOWN_PERMISSION", (await unknown.ReadEnvelopeAsync()).ErrorCode());

        var adminRole = await admin.PutAsJsonAsync("/api/v1/platform/roles/ADMIN", new { name = "Admin", permissions = Array.Empty<string>() });
        Assert.Equal("ADMIN_ROLE_LOCKED", (await adminRole.ReadEnvelopeAsync()).ErrorCode());

        var holder = await CreateUserAsync(admin, Unique("hold"), [code]);
        var inUse = await admin.DeleteAsync($"/api/v1/platform/roles/{code}");
        Assert.Equal("ROLE_IN_USE", (await inUse.ReadEnvelopeAsync()).ErrorCode());

        await DataAsync(await admin.PutAsJsonAsync($"/api/v1/platform/users/{holder}/roles", new { roles = Array.Empty<string>() }));
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/v1/platform/roles/{code}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/platform/roles/{code}")).StatusCode);

        var system = await admin.DeleteAsync("/api/v1/platform/roles/VIEWER");
        Assert.Equal("SYSTEM_ROLE", (await system.ReadEnvelopeAsync()).ErrorCode());
    }

    [Fact]
    public async Task Permission_catalogue_hides_system_permissions_and_other_tenants_forms()
    {
        var admin = await AdminAsync();
        var codes = (await DataAsync(await admin.GetAsync("/api/v1/platform/permissions")))
            .EnumerateArray().Select(p => p.GetProperty("code").GetString()!).ToList();

        Assert.Contains("Platform.Users.Manage", codes);
        Assert.DoesNotContain(codes, c => c.StartsWith("System.", StringComparison.Ordinal));
        Assert.DoesNotContain(codes, c => c.StartsWith("Form.", StringComparison.Ordinal) || c.StartsWith("Dyn.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Admin_reset_unlocks_ends_sessions_and_forces_a_change()
    {
        var admin = await AdminAsync();
        var name = Unique("rst");
        var id = await CreateUserAsync(admin, name, ["VIEWER"]);
        var user = fixture.Factory.CreateClient();
        await DataAsync(await user.LoginAsync("PEOPLE", name, Temp));

        var sessions = await DataAsync(await admin.GetAsync($"/api/v1/platform/users/{id}/sessions"));
        Assert.Equal(1, sessions.GetArrayLength());

        await DataAsync(await admin.PostAsJsonAsync($"/api/v1/platform/users/{id}/reset-password", new { temporaryPassword = "Other-Temp-2026" }));
        Assert.Equal(0, (await DataAsync(await admin.GetAsync($"/api/v1/platform/users/{id}/sessions"))).GetArrayLength());
        Assert.Equal(HttpStatusCode.Unauthorized, (await user.LoginAsync("PEOPLE", name, Temp)).StatusCode);

        var again = await DataAsync(await user.LoginAsync("PEOPLE", name, "Other-Temp-2026"));
        Assert.True(again.GetProperty("user").GetProperty("mustChangePassword").GetBoolean());
    }

    [Fact]
    public async Task Users_see_and_end_their_own_sessions()
    {
        var admin = await AdminAsync();
        var first = await DataAsync(await admin.GetAsync("/api/v1/me/sessions"));
        Assert.Contains(first.EnumerateArray(), s => s.GetProperty("isCurrent").GetBoolean());

        var other = fixture.Factory.CreateClient();
        await other.SignInAsync("PEOPLE", "admin", AmsApiFixture.AdminPassword);
        var list = await DataAsync(await admin.GetAsync("/api/v1/me/sessions"));
        var notCurrent = list.EnumerateArray().First(s => !s.GetProperty("isCurrent").GetBoolean()).GetProperty("sessionId").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/v1/me/sessions/{notCurrent}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/v1/me/sessions/{notCurrent}")).StatusCode);
    }

    [Fact]
    public async Task Settings_save_with_minimums_enforced_and_lockout_follows_them()
    {
        var admin = await AdminAsync();
        var current = await DataAsync(await admin.GetAsync("/api/v1/platform/settings"));
        Assert.Equal(10, current.GetProperty("values").GetProperty("passwordMinLength").GetInt32());

        var tooLow = await admin.PutAsJsonAsync("/api/v1/platform/settings", Settings(minLength: 6, maxFailed: 5, rowVersion: null));
        Assert.Equal(HttpStatusCode.BadRequest, tooLow.StatusCode);

        var saved = await DataAsync(await admin.PutAsJsonAsync("/api/v1/platform/settings",
            Settings(minLength: 12, maxFailed: 3, rowVersion: current.GetProperty("rowVersion").GetString())));
        Assert.Equal(12, saved.GetProperty("values").GetProperty("passwordMinLength").GetInt32());

        var stale = await admin.PutAsJsonAsync("/api/v1/platform/settings", Settings(12, 3, current.GetProperty("rowVersion").GetString()));
        Assert.Equal("SETTINGS_CHANGED", (await stale.ReadEnvelopeAsync()).ErrorCode());

        // Now a 10-character temporary password is too short, and three wrong passwords lock the account.
        var name = Unique("lck");
        var shortTemp = await admin.PostAsJsonAsync("/api/v1/platform/users", new { userName = name, displayName = name, temporaryPassword = Temp[..10], roles = Array.Empty<string>() });
        Assert.Equal("WEAK_PASSWORD", (await shortTemp.ReadEnvelopeAsync()).ErrorCode());
        var id = await CreateUserAsync(admin, name, []);
        var client = fixture.Factory.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            await client.LoginAsync("PEOPLE", name, "wrong-password");
        }

        Assert.Equal("ACCOUNT_LOCKED", (await (await client.LoginAsync("PEOPLE", name, Temp)).ReadEnvelopeAsync()).ErrorCode());
        await DataAsync(await admin.PostAsync($"/api/v1/platform/users/{id}/unlock", null));
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync("PEOPLE", name, Temp)).StatusCode);

        var latest = await DataAsync(await admin.GetAsync("/api/v1/platform/settings"));
        await DataAsync(await admin.PutAsJsonAsync("/api/v1/platform/settings", Settings(10, 5, latest.GetProperty("rowVersion").GetString())));
    }

    private static object Settings(int minLength, int maxFailed, string? rowVersion) => new
    {
        timeZone = "India Standard Time",
        dateFormat = "dd-MM-yyyy",
        currencyCode = "INR",
        passwordMinLength = minLength,
        passwordHistoryCount = 5,
        maxFailedAttempts = maxFailed,
        lockoutMinutes = 15,
        apiLogRetentionDays = 90,
        securityLogRetentionDays = 365,
        auditRetentionDays = 2555,
        rowVersion,
    };
}
