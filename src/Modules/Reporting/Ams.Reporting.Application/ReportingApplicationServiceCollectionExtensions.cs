using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ams.Reporting.Application;

public static class ReportingApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddReportingApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ICallerAccess, CallerAccess>();
        services.AddScoped<IReportService, ReportService>();
        return services;
    }
}
