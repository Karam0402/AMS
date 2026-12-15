using Ams.SharedKernel.Logging;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Events;

namespace Ams.Infrastructure.Logging;

public static class LoggingServiceCollectionExtensions
{
    /// <summary>Structured logging with Serilog, configured from the "Serilog" section of appsettings.</summary>
    public static WebApplicationBuilder AddAmsSerilog(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddSerilog((services, configuration) => configuration
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Application", "AMS")
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning));
        return builder;
    }

    /// <summary>Masking, the execution log queue and (optionally) the background SQL writer.</summary>
    public static IServiceCollection AddAmsExecutionLogging(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(LoggingOptions.SectionName);
        services.AddOptions<LoggingOptions>().Bind(section);
        services.AddSingleton<ISensitiveDataMasker, SensitiveDataMasker>();
        services.AddSingleton<ExecutionLogQueue>();
        services.AddSingleton<IExecutionLogSink>(sp => sp.GetRequiredService<ExecutionLogQueue>());

        if (section.GetValue(nameof(LoggingOptions.WriteExecutionLogsToDatabase), true))
        {
            services.AddSingleton<ExecutionLogWriter>();
            services.AddHostedService(sp => sp.GetRequiredService<ExecutionLogWriter>());
        }

        return services;
    }
}
