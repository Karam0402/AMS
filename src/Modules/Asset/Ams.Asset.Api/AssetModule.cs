using Ams.Asset.Api.Endpoints;
using Ams.Asset.Application;
using Ams.Asset.Infrastructure;
using Ams.Infrastructure.Web.Modules;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Asset.Api;

/// <summary>Asset module: categories, types, vendors, the asset register, its lifecycle (allocate, return, transfer, repair, dispose), history and attachments.</summary>
public sealed class AssetModule : IModule
{
    public string Name => "Asset";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddAssetApplication();
        services.AddAssetInfrastructure();
    }

    public void MapEndpoints(IEndpointRouteBuilder versionedApi)
    {
        versionedApi.MapAssetMasterEndpoints();
        versionedApi.MapAssetEndpoints();
    }
}
