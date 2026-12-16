using Ams.Infrastructure.Web.Modules;
using Ams.Reporting.Api.Endpoints;
using Ams.Reporting.Application;
using Ams.Reporting.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Reporting.Api;

/// <summary>Reporting: the home dashboard and the report catalog with Excel, PDF and CSV export.</summary>
public sealed class ReportingModule : IModule
{
    public string Name => "Reporting";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddReportingApplication();
        services.AddReportingInfrastructure();
    }

    public void MapEndpoints(IEndpointRouteBuilder versionedApi) => versionedApi.MapReportEndpoints();
}
