using Ams.Audit.Application.Abstractions;
using Ams.Audit.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Audit.Infrastructure;

public static class AuditInfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddAuditInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<ICampaignRepository, CampaignRepository>();
        return services;
    }
}
