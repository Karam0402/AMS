using Ams.Platform.Application.Abstractions;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Results;
using FluentValidation;

namespace Ams.Platform.Application.Settings;

public sealed record SaveTenantSettingsRequest(
    string TimeZone,
    string DateFormat,
    string CurrencyCode,
    int PasswordMinLength,
    int PasswordHistoryCount,
    int MaxFailedAttempts,
    int LockoutMinutes,
    int ApiLogRetentionDays,
    int SecurityLogRetentionDays,
    int AuditRetentionDays,
    string? RowVersion,
    string? LanguageCode = null);

public sealed class SaveTenantSettingsRequestValidator : AbstractValidator<SaveTenantSettingsRequest>
{
    private static readonly string[] DateFormats = ["dd-MM-yyyy", "dd/MM/yyyy", "MM/dd/yyyy", "yyyy-MM-dd", "dd MMM yyyy"];

    public SaveTenantSettingsRequestValidator()
    {
        RuleFor(x => x.TimeZone).NotEmpty().MaximumLength(64)
            .Must(RegionalRules.IsKnownTimeZone).WithMessage("Unknown time zone.").WithErrorCode("INVALID_TIME_ZONE");
        RuleFor(x => x.LanguageCode).Matches(RegionalRules.LanguagePattern).When(x => !string.IsNullOrEmpty(x.LanguageCode))
            .WithMessage("Language must be a code such as en or en-IN.").WithErrorCode("INVALID_LANGUAGE");
        RuleFor(x => x.DateFormat).Must(f => DateFormats.Contains(f))
            .WithMessage($"Date format must be one of: {string.Join(", ", DateFormats)}.").WithErrorCode("INVALID_DATE_FORMAT");
        RuleFor(x => x.CurrencyCode).NotEmpty().Matches("^[A-Z]{3}$").WithErrorCode("INVALID_CURRENCY");
        RuleFor(x => x.PasswordMinLength).InclusiveBetween(10, 128).WithErrorCode("INVALID_SETTING");
        RuleFor(x => x.PasswordHistoryCount).InclusiveBetween(5, 24).WithErrorCode("INVALID_SETTING");
        RuleFor(x => x.MaxFailedAttempts).InclusiveBetween(3, 5).WithErrorCode("INVALID_SETTING");
        RuleFor(x => x.LockoutMinutes).InclusiveBetween(15, 1440).WithErrorCode("INVALID_SETTING");
        RuleFor(x => x.ApiLogRetentionDays).InclusiveBetween(7, 3650).WithErrorCode("INVALID_SETTING");
        RuleFor(x => x.SecurityLogRetentionDays).InclusiveBetween(90, 3650).WithErrorCode("INVALID_SETTING");
        RuleFor(x => x.AuditRetentionDays).InclusiveBetween(365, 36500).WithErrorCode("INVALID_SETTING");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public interface ITenantSettingsService
{
    Task<Result<TenantSettings>> GetAsync(CancellationToken cancellationToken);

    Task<Result<TenantSettings>> SaveAsync(SaveTenantSettingsRequest request, CancellationToken cancellationToken);
}

public sealed class TenantSettingsService(ITenantSettingRepository settings) : ITenantSettingsService
{
    public async Task<Result<TenantSettings>> GetAsync(CancellationToken cancellationToken) =>
        await settings.GetAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Result<TenantSettings>> SaveAsync(SaveTenantSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        byte[]? expected = null;
        if (!string.IsNullOrEmpty(request.RowVersion))
        {
            if (!RowVersion.TryDecode(request.RowVersion, out var decoded))
            {
                return Error.Validation("INVALID_ROW_VERSION", "The row version is not valid. Reload and try again.", "rowVersion");
            }

            expected = decoded;
        }

        var values = new TenantSettingsValues(
            request.TimeZone.Trim(), request.DateFormat, request.CurrencyCode,
            request.PasswordMinLength, request.PasswordHistoryCount, request.MaxFailedAttempts, request.LockoutMinutes,
            request.ApiLogRetentionDays, request.SecurityLogRetentionDays, request.AuditRetentionDays,
            string.IsNullOrWhiteSpace(request.LanguageCode) ? "en" : request.LanguageCode.Trim());
        await settings.SaveAsync(values, expected, cancellationToken).ConfigureAwait(false);
        return await settings.GetAsync(cancellationToken).ConfigureAwait(false);
    }
}
