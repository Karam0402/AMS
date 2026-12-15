using Ams.Configuration.Api.Endpoints;
using Ams.Configuration.Application;
using Ams.Configuration.Infrastructure;
using Ams.Infrastructure.Web.Modules;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Configuration.Api;

/// <summary>Configuration module: the Form Builder (forms, versions, dropdown lists), records captured through forms, and the dynamic API engine.</summary>
public sealed class ConfigurationModule : IModule
{
    public string Name => "Configuration";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddConfigurationApplication();
        services.AddConfigurationInfrastructure();
    }

    public void MapEndpoints(IEndpointRouteBuilder versionedApi)
    {
        versionedApi.MapFormEndpoints();
        versionedApi.MapLookupEndpoints();
        versionedApi.MapRecordEndpoints();
        versionedApi.MapEndpointDesignEndpoints();
        versionedApi.MapDynamicEndpoints();
    }
}
