using Ams.Api;
using Ams.Asset.Api;
using Ams.Audit.Api;
using Ams.Reporting.Api;
using Ams.Maintenance.Api;
using Ams.Infrastructure.Data;
using Ams.Infrastructure.Logging;
using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Modules;
using Ams.Configuration.Api;
using Ams.Platform.Api;
using HealthChecks.UI.Client;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.AddAmsSerilog();
builder.Services.AddAmsData(builder.Configuration);
builder.Services.AddAmsExecutionLogging(builder.Configuration);
builder.Services.AddAmsWeb(builder.Configuration);

// Modules run inside this one host.
builder.Services.AddAmsModules(builder.Configuration, new PlatformModule(), new ConfigurationModule(), new AssetModule(), new MaintenanceModule(), new AuditModule(), new ReportingModule());

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks()
    .AddSqlServer(sp => builder.Configuration["Database:ConnectionString"]!, name: "sql", tags: ["ready"]);

builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders("X-Correlation-Id")));

var app = builder.Build();
var hasWebApp = app.Environment.HasWebApp();

app.UseAmsSecurityHeaders();

if (app.Environment.IsDevelopment())
{
    // Swagger UI is static middleware, so it must run before authorization: the secure-by-default
    // fallback policy also applies to requests that match no endpoint and would block the page.
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "AMS API v1");
        options.RoutePrefix = "swagger";
    });
}
else
{
    app.UseHsts();
}

// The built web app is served before authentication: its files are public, and the API checks every data request.
if (hasWebApp)
{
    app.UseAmsWebAppFiles();
}

app.UseAmsPipeline();
app.UseCors();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse,
}).AllowAnonymous();

app.MapAmsModules();

if (hasWebApp)
{
    app.MapAmsWebAppFallback();
}

try
{
    await app.RunAsync();
}
finally
{
    await Log.CloseAndFlushAsync();
}

/// <summary>Entry point; public so integration tests can host the API in memory.</summary>
public partial class Program;
