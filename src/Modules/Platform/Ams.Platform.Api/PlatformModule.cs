using Ams.Infrastructure.Web.Modules;
using Ams.Platform.Api.Endpoints;
using Ams.Platform.Application;
using Ams.Platform.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Platform.Api;

/// <summary>Platform module: tenants, users, roles, permissions, authentication and log access.</summary>
public sealed class PlatformModule : IModule
{
    public string Name => "Platform";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddPlatformApplication(configuration);
        services.AddPlatformInfrastructure();
    }

    public void MapEndpoints(IEndpointRouteBuilder versionedApi)
    {
        versionedApi.MapAuthEndpoints();
        versionedApi.MapWebAuthEndpoints();
        versionedApi.MapUserEndpoints();
        versionedApi.MapRoleEndpoints();
        versionedApi.MapOrganizationEndpoints();
        versionedApi.MapLogEndpoints();
        versionedApi.MapMenuEndpoints();
        versionedApi.MapTranslationEndpoints();
        versionedApi.MapCurrencyEndpoints();
    }
}
