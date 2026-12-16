using Ams.Audit.Application.Abstractions;
using Ams.Audit.Application.Campaigns;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Audit.Application;

public static class AuditApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddAuditApplication(this IServiceCollection services)
    {
        services.AddScoped<ICallerAccess, CallerAccess>();
        services.AddScoped<ICampaignService, CampaignService>();
        services.AddValidatorsFromAssemblyContaining<SaveCampaignRequestValidator>(ServiceLifetime.Singleton);
        return services;
    }
}
