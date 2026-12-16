using Ams.Maintenance.Application;
using Ams.Maintenance.Application.Abstractions;
using Ams.Maintenance.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Maintenance.Infrastructure;

public static class MaintenanceInfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddMaintenanceInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IPlanRepository, PlanRepository>();
        services.AddScoped<IWorkOrderRepository, WorkOrderRepository>();
        services.AddScoped<TicketRepository>();
        services.AddScoped<ITicketRepository>(sp => sp.GetRequiredService<TicketRepository>());
        services.AddScoped<IMaintenanceJobRepository>(sp => sp.GetRequiredService<TicketRepository>());
        services.Configure<MaintenanceJobOptions>(configuration.GetSection(MaintenanceJobOptions.SectionName));
        services.AddHostedService<MaintenanceJobsHostedService>();
        return services;
    }
}
