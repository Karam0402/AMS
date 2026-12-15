using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Configuration.Infrastructure;

public static class ConfigurationInfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddConfigurationInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<IFormRepository, FormRepository>();
        services.AddScoped<ILookupRepository, LookupRepository>();
        services.AddScoped<IRecordRepository, RecordRepository>();
        services.AddScoped<IEndpointRepository, EndpointRepository>();
        services.AddScoped<IDynamicProcedureRunner, DynamicProcedureRunner>();
        return services;
    }
}
