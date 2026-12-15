using System.Text;
using System.Threading.RateLimiting;
using Ams.Infrastructure.Web.Context;
using Ams.Infrastructure.Web.Errors;
using Ams.Infrastructure.Web.Middleware;
using Ams.Infrastructure.Web.Security;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Logging;
using Ams.SharedKernel.Results;
using Ams.SharedKernel.Security;
using Asp.Versioning;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Ams.Infrastructure.Web;

public static class WebServiceCollectionExtensions
{
    public const string LoginRateLimitPolicy = "login";

    /// <summary>Request context, error handling, JWT authentication, permission authorization, versioning and rate limiting.</summary>
    public static IServiceCollection AddAmsWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<RequestContext>();
        services.AddScoped<IRequestContext>(sp => sp.GetRequiredService<RequestContext>());
        services.AddScoped<IRequestContextSetter>(sp => sp.GetRequiredService<RequestContext>());
        services.AddScoped<IApiCallInfo>(sp => sp.GetRequiredService<RequestContext>());

        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails();

        var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => Encoding.UTF8.GetByteCount(o.SigningKey) >= 32, "Jwt:SigningKey must be at least 32 bytes.")
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = AmsClaimTypes.UserName,
                };
                options.Events = new JwtBearerEvents
                {
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        await WriteErrorAsync(context.HttpContext, StatusCodes.Status401Unauthorized, Error.Unauthorized("UNAUTHENTICATED", "Sign in to continue.")).ConfigureAwait(false);
                    },
                    OnForbidden = context => WriteErrorAsync(context.HttpContext, StatusCodes.Status403Forbidden, Error.Forbidden("PERMISSION_DENIED", "You do not have permission for this action.")),
                };
            });

        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddAuthorization(options =>
        {
            // Secure by default: an endpoint without an explicit policy still needs a signed-in user.
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        });

        services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new ApiVersion(1, 0);
            options.ReportApiVersions = true;
            options.ApiVersionReader = new UrlSegmentApiVersionReader();
        });

        var loginPerMinute = configuration.GetValue("RateLimiting:LoginPerMinute", 10);
        var requestsPerMinute = configuration.GetValue("RateLimiting:RequestsPerMinute", 600);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, ct) => new ValueTask(WriteErrorAsync(
                context.HttpContext, StatusCodes.Status429TooManyRequests, Error.Failure("TOO_MANY_REQUESTS", "Too many requests. Try again shortly.")));
            options.AddPolicy(LoginRateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = loginPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http => RateLimitPartition.GetFixedWindowLimiter(
                http.User.FindFirst(AmsClaimTypes.UserId)?.Value ?? http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = requestsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });

        return services;
    }

    /// <summary>The AMS request pipeline, in order. See the architecture document, "Cross-cutting pipeline".</summary>
    public static WebApplication UseAmsPipeline(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseExceptionHandler();
        app.UseRouting();
        app.UseAuthentication();
        app.UseMiddleware<RequestContextMiddleware>();
        app.UseMiddleware<ApiLoggingMiddleware>();
        app.UseRateLimiter();
        app.UseMiddleware<PasswordChangeGateMiddleware>();
        app.UseAuthorization();
        return app;
    }

    private static async Task WriteErrorAsync(HttpContext httpContext, int status, Error error)
    {
        var correlationId = httpContext.RequestServices.GetService<IRequestContext>()?.CorrelationId;
        httpContext.Features.Set(new ApiErrorFeature(error.Code, error.Message, null));
        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(ApiResponse.Fail([error], correlationId)).ConfigureAwait(false);
    }
}
