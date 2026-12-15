using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Infrastructure.Web.Modules;

/// <summary>
/// A business module plugged into the host. Each module registers its own services and endpoints;
/// the host only lists the modules it runs.
/// </summary>
public interface IModule
{
    string Name { get; }

    void RegisterServices(IServiceCollection services, IConfiguration configuration);

    void MapEndpoints(IEndpointRouteBuilder versionedApi);
}
