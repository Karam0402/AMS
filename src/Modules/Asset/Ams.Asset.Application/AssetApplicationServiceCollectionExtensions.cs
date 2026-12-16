using Ams.Asset.Application.Assets;
using Ams.Asset.Application.Masters;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Asset.Application;

public static class AssetApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddAssetApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<RegisterAssetRequestValidator>(ServiceLifetime.Singleton);
        services.AddScoped<IAssetMasterService, AssetMasterService>();
        services.AddScoped<IAssetService, AssetService>();
        return services;
    }
}
