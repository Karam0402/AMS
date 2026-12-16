using Ams.Reporting.Application;
using Ams.Reporting.Infrastructure.Export;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Reporting.Infrastructure;

public static class ReportingInfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddReportingInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddSingleton<IReportExporter, ExcelExporter>();
        services.AddSingleton<IReportExporter, PdfExporter>();
        services.AddSingleton<IReportExporter, CsvExporter>();
        return services;
    }
}
