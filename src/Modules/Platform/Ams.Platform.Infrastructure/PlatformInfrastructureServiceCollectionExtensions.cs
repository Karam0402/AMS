using Ams.Platform.Application.Abstractions;
using Ams.Platform.Infrastructure.Persistence;
using Ams.Platform.Infrastructure.Security;
using Ams.SharedKernel.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Platform.Infrastructure;

public static class PlatformInfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddPlatformInfrastructure(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddHttpContextAccessor();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<ITenantSettingRepository, TenantSettingRepository>();
        services.AddScoped<Ams.Platform.Application.Settings.ICompanyLogoRepository, CompanyLogoRepository>();
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<ITenantAdminRepository, TenantAdminRepository>();
        services.AddScoped<Ams.Platform.Application.Menus.IMenuRepository, MenuRepository>();
        services.AddScoped<Ams.Platform.Application.Translations.ITranslationRepository, TranslationRepository>();
        services.AddScoped<Ams.Platform.Application.Currencies.ICurrencyRepository, CurrencyRepository>();
        services.AddScoped<Ams.Platform.Application.Account.IMyProfileRepository, MyProfileRepository>();
        services.AddSingleton<Ams.Platform.Application.Translations.ITranslationSpreadsheet, Translations.TranslationSpreadsheet>();
        services.AddScoped<ILogQueryRepository, LogQueryRepository>();
        services.AddScoped<IRetentionRepository, RetentionRepository>();
        services.AddHostedService<Retention.RetentionHostedService>();
        services.AddScoped<Ams.Platform.Contracts.IUserDirectory, UserDirectory>();
        services.AddScoped<ISecurityEventLogger, SecurityEventLogger>();
        services.AddScoped<PermissionProvider>();
        services.AddScoped<IPermissionProvider>(sp => sp.GetRequiredService<PermissionProvider>());
        services.AddScoped<IPermissionCache>(sp => sp.GetRequiredService<PermissionProvider>());
        services.AddSingleton<IPasswordService, PasswordService>();
        services.AddSingleton<ITokenService, TokenService>();
        return services;
    }
}
