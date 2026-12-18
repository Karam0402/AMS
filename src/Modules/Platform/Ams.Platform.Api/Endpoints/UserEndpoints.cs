using System.Security.Claims;
using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.Platform.Application.Abstractions;
using Ams.Platform.Application.Account;
using Ams.Platform.Application.Users;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Platform.Api.Endpoints;

internal static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder api)
    {
        MapAccount(api);
        MapAdministration(api);
    }

    /// <summary>The session id (refresh-token family) of the access token, if it has one.</summary>
    internal static Guid? SessionId(HttpContext http) =>
        Guid.TryParse(http.User.FindFirstValue(AmsClaimTypes.SessionId), out var id) && id != Guid.Empty ? id : null;

    private static void MapAccount(IEndpointRouteBuilder api)
    {
        var me = api.MapGroup("/me").WithTags("My account");

        me.MapGet("", async (IUserQueries queries, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await queries.GetCurrentUserAsync(ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .AllowWhilePasswordChangeRequired()
            .WithName("Platform.Me.Get")
            .WithSummary("The signed-in user's profile, roles and permissions.")
            .Produces<ApiResponse<CurrentUserResponse>>();

        me.MapGet("/profile", async (IMyProfileService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.Me.Profile.Get")
            .WithSummary("My Profile: your own name, email, phone, language, currency, primary location and default screen as you saved them.")
            .Produces<ApiResponse<MyProfile>>();

        me.MapPut("/profile", async (SaveMyProfileRequest request, IMyProfileService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveAsync(request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveMyProfileRequest>()
            .RequireAuthorization()
            .WithName("Platform.Me.Profile.Save")
            .WithSummary("Save My Profile. Empty language or currency goes back to the organisation's. No Users permission is needed.")
            .Produces<ApiResponse<MyProfile>>();

        me.MapPost("/password", async (ChangePasswordRequest request, IAccountService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ChangePasswordAsync(request, SessionId(http), ct)).ToHttpResult(http, ctx))
            .Validate<ChangePasswordRequest>()
            .RequireAuthorization()
            .AllowWhilePasswordChangeRequired()
            .RequireRateLimiting(WebServiceCollectionExtensions.LoginRateLimitPolicy)
            .WithName("Platform.Me.ChangePassword")
            .WithSummary("Change your password. Your other sessions end; refresh to get a token without the change-password flag.");

        me.MapGet("/sessions", async (IAccountService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListSessionsAsync(SessionId(http), ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.Me.Sessions.List")
            .WithSummary("Where you are signed in.")
            .Produces<ApiResponse<IReadOnlyList<SessionInfo>>>();

        me.MapDelete("/sessions/{sessionId:guid}", async (Guid sessionId, IAccountService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.RevokeSessionAsync(sessionId, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithName("Platform.Me.Sessions.Revoke")
            .WithSummary("Sign out one of your sessions.");
    }

    private static void MapAdministration(IEndpointRouteBuilder api)
    {
        var users = api.MapGroup("/platform/users").WithTags("Users");

        users.MapGet("", async (string? search, string? role, string? status, string? department, int? page, int? pageSize,
                IUserAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListAsync(new UserListFilter(search, role, status, department), page ?? 1, pageSize ?? 25, ct))
                    .ToHttpResult(http, ctx, list => list.PageInfo))
            .RequirePermission("Platform.Users.Read")
            .WithName("Platform.Users.List")
            .WithSummary("Users in your organisation, paged. Filters: search, role, status (active, inactive, locked), department.")
            .Produces<ApiResponse<PagedList<UserListItem>>>();

        users.MapGet("/{userId:guid}", async (Guid userId, IUserAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.GetAsync(userId, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Users.Read")
            .WithName("Platform.Users.Get")
            .WithSummary("One user with roles.")
            .Produces<ApiResponse<UserDetails>>();

        users.MapPost("", async (CreateUserRequest request, IUserAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.CreateAsync(request, ct)).ToHttpResult(http, ctx))
            .Validate<CreateUserRequest>()
            .RequirePermission("Platform.Users.Manage")
            .WithName("Platform.Users.Create")
            .WithSummary("Create a user with a temporary password (valid 72 hours, must be changed at first sign-in).")
            .Produces<ApiResponse<UserCreated>>();

        users.MapPut("/{userId:guid}", async (Guid userId, UpdateUserRequest request, IUserAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.UpdateAsync(userId, request, ct)).ToHttpResult(http, ctx))
            .Validate<UpdateUserRequest>()
            .RequirePermission("Platform.Users.Manage")
            .WithName("Platform.Users.Update")
            .WithSummary("Change a user's details or deactivate them. Deactivating ends their sessions.")
            .Produces<ApiResponse<UserDetails>>();

        users.MapPut("/{userId:guid}/roles", async (Guid userId, SetUserRolesRequest request, IUserAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SetRolesAsync(userId, request, ct)).ToHttpResult(http, ctx))
            .Validate<SetUserRolesRequest>()
            .RequirePermission("Platform.Users.Manage")
            .WithName("Platform.Users.SetRoles")
            .WithSummary("Replace a user's roles.")
            .Produces<ApiResponse<UserDetails>>();

        users.MapPost("/{userId:guid}/reset-password", async (Guid userId, ResetPasswordRequest request, IUserAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ResetPasswordAsync(userId, request, ct)).ToHttpResult(http, ctx))
            .Validate<ResetPasswordRequest>()
            .RequirePermission("Platform.Users.Manage")
            .WithName("Platform.Users.ResetPassword")
            .WithSummary("Set a temporary password (valid 72 hours). The user's sessions end and they must change it at next sign-in.");

        users.MapPost("/{userId:guid}/unlock", async (Guid userId, IUserAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.UnlockAsync(userId, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Users.Manage")
            .WithName("Platform.Users.Unlock")
            .WithSummary("Clear a lockout after too many failed sign-ins.");

        users.MapGet("/{userId:guid}/sessions", async (Guid userId, IUserAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListSessionsAsync(userId, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Sessions.Manage")
            .WithName("Platform.Users.Sessions.List")
            .WithSummary("Where a user is signed in.")
            .Produces<ApiResponse<IReadOnlyList<SessionInfo>>>();

        users.MapDelete("/{userId:guid}/sessions", async (Guid userId, Guid? sessionId, IUserAdminService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.RevokeSessionsAsync(userId, sessionId, ct)).ToHttpResult(http, ctx))
            .RequirePermission("Platform.Sessions.Manage")
            .WithName("Platform.Users.Sessions.Revoke")
            .WithSummary("Sign a user out: one session (?sessionId=) or all.")
            .Produces<ApiResponse<SessionsRevoked>>();
    }
}
