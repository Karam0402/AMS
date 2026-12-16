using Ams.Maintenance.Application.Abstractions;
using Ams.Maintenance.Application.Plans;
using Ams.Maintenance.Application.Tickets;
using Ams.Maintenance.Application.WorkOrders;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Maintenance.Application;

public static class MaintenanceApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddMaintenanceApplication(this IServiceCollection services)
    {
        services.AddScoped<ICallerAccess, CallerAccess>();
        services.AddScoped<IPlanService, PlanService>();
        services.AddScoped<IWorkOrderService, WorkOrderService>();
        services.AddScoped<ITicketService, TicketService>();
        services.AddScoped<MaintenanceJobs>();
        services.AddValidatorsFromAssemblyContaining<SavePlanRequestValidator>(ServiceLifetime.Singleton);
        return services;
    }
}
