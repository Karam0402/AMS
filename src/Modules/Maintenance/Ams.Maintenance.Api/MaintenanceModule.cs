using Ams.Infrastructure.Web.Modules;
using Ams.Maintenance.Api.Endpoints;
using Ams.Maintenance.Application;
using Ams.Maintenance.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Maintenance.Api;

/// <summary>Maintenance and tickets: preventive plans, work orders, the ticket desk with SLA and escalation, and their dashboards.</summary>
public sealed class MaintenanceModule : IModule
{
    public string Name => "Maintenance";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddMaintenanceApplication();
        services.AddMaintenanceInfrastructure(configuration);
    }

    public void MapEndpoints(IEndpointRouteBuilder versionedApi)
    {
        versionedApi.MapMaintenanceEndpoints();
        versionedApi.MapTicketEndpoints();
    }
}
