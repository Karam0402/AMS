using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Abstractions;
using Ams.SharedKernel.Api;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class TenantSettingRepository(IStoredProcedureExecutor sp) : ITenantSettingRepository
{
    public async Task<TenantSettings> GetAsync(CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<SettingsRow>(new SpCommand("Core.usp_TenantSetting_Get"), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Tenant settings were not returned.");
        var values = new TenantSettingsValues(
            row.TimeZone, row.DateFormat, row.CurrencyCode.Trim(), row.PasswordMinLength, row.PasswordHistoryCount,
            row.MaxFailedAttempts, row.LockoutMinutes, row.ApiLogRetentionDays, row.SecurityLogRetentionDays, row.AuditRetentionDays,
            string.IsNullOrWhiteSpace(row.LanguageCode) ? "en" : row.LanguageCode.Trim());
        return new TenantSettings(values, RowVersion.Encode(row.RowVer));
    }

    public Task SaveAsync(TenantSettingsValues values, byte[]? expectedRowVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        return sp.ExecuteAsync(
            new SpCommand("Core.usp_TenantSetting_Save", new
            {
                values.TimeZone,
                values.DateFormat,
                values.CurrencyCode,
                values.LanguageCode,
                values.PasswordMinLength,
                values.PasswordHistoryCount,
                values.MaxFailedAttempts,
                values.LockoutMinutes,
                values.ApiLogRetentionDays,
                values.SecurityLogRetentionDays,
                values.AuditRetentionDays,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken);
    }

    private sealed class SettingsRow
    {
        public string TimeZone { get; init; } = string.Empty;
        public string DateFormat { get; init; } = string.Empty;
        public string CurrencyCode { get; init; } = string.Empty;
        public string? LanguageCode { get; init; }
        public int PasswordMinLength { get; init; }
        public int PasswordHistoryCount { get; init; }
        public int MaxFailedAttempts { get; init; }
        public int LockoutMinutes { get; init; }
        public int ApiLogRetentionDays { get; init; }
        public int SecurityLogRetentionDays { get; init; }
        public int AuditRetentionDays { get; init; }
        public byte[] RowVer { get; init; } = [];
    }
}
