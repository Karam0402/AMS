using Ams.Asset.Application.Abstractions;
using Ams.Asset.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Asset.Infrastructure;

public static class AssetInfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddAssetInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<IAssetMasterRepository, AssetMasterRepository>();
        services.AddScoped<IAssetRepository, AssetRepository>();
        return services;
    }
}
