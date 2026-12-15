using Ams.Configuration.Application.Forms;
using Ams.Configuration.Application.Lookups;
using Ams.Configuration.Application.Records;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Configuration.Application;

public static class ConfigurationApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddConfigurationApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<CreateFormRequestValidator>(ServiceLifetime.Singleton);
        services.AddScoped<IFormService, FormService>();
        services.AddScoped<ILookupService, LookupService>();
        services.AddScoped<IRecordService, RecordService>();
        return services;
    }
}
