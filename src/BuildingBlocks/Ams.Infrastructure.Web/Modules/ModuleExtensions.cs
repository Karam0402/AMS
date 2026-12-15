using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Infrastructure.Web.Modules;

public static class ModuleExtensions
{
    public static IServiceCollection AddAmsModules(this IServiceCollection services, IConfiguration configuration, params IModule[] modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        foreach (var module in modules)
        {
            module.RegisterServices(services, configuration);
            services.AddSingleton(module);
        }

        return services;
    }

    /// <summary>Maps every module under /api/v{version}, tagged with its module name for logging.</summary>
    public static IEndpointRouteBuilder MapAmsModules(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        ApiVersionSet versions = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1, 0)).ReportApiVersions().Build();
        foreach (var module in app.Services.GetServices<IModule>())
        {
            var group = app.MapGroup("/api/v{version:apiVersion}")
                .WithApiVersionSet(versions)
                .WithMetadata(new ModuleMetadata(module.Name))
                .WithTags(module.Name);
            module.MapEndpoints(group);
        }

        return app;
    }
}
