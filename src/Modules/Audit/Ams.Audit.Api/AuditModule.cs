using Ams.Audit.Api.Endpoints;
using Ams.Audit.Application;
using Ams.Audit.Infrastructure;
using Ams.Infrastructure.Web.Modules;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Audit.Api;

/// <summary>Asset audit: campaigns, scanning, discrepancies, approval and reconciliation.</summary>
public sealed class AuditModule : IModule
{
    public string Name => "Audit";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuditApplication();
        services.AddAuditInfrastructure();
    }

    public void MapEndpoints(IEndpointRouteBuilder versionedApi) => versionedApi.MapAuditEndpoints();
}
