using Ams.Platform.Application.Account;
using Ams.Platform.Application.Auth;
using Ams.Platform.Application.Logs;
using Ams.Platform.Application.Organization;
using Ams.Platform.Application.Retention;
using Ams.Platform.Application.Roles;
using Ams.Platform.Application.Settings;
using Ams.Platform.Application.Tenants;
using Ams.Platform.Application.Users;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ams.Platform.Application;

public static class PlatformApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddPlatformApplication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthOptions>().Bind(configuration.GetSection(AuthOptions.SectionName));
        services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>(ServiceLifetime.Singleton);
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserQueries, UserQueries>();
        services.AddScoped<ILogQueries, LogQueries>();
        services.AddScoped<IUserAdminService, UserAdminService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IRoleService, RoleService>();
        services.AddScoped<ITenantSettingsService, TenantSettingsService>();
        services.AddScoped<ICompanyLogoService, CompanyLogoService>();
        services.AddScoped<IOrganizationService, OrganizationService>();
        services.AddScoped<ITenantAdminService, TenantAdminService>();
        services.AddScoped<Menus.IMenuService, Menus.MenuService>();
        services.AddScoped<Translations.ITranslationService, Translations.TranslationService>();
        services.AddScoped<Currencies.ICurrencyService, Currencies.CurrencyService>();
        services.AddScoped<Account.IMyProfileService, Account.MyProfileService>();
        services.AddOptions<RetentionOptions>().Bind(configuration.GetSection(RetentionOptions.SectionName));
        services.AddScoped<RetentionCleanup>();
        return services;
    }
}
