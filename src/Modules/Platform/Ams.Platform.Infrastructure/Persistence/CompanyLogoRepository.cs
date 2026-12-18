using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Settings;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class CompanyLogoRepository(IStoredProcedureExecutor sp) : ICompanyLogoRepository
{
    public async Task<CompanyLogoFile?> GetAsync(CancellationToken cancellationToken)
    {
        var row = await sp.QuerySingleOrDefaultAsync<LogoRow>(new SpCommand("Core.usp_TenantLogo_Get"), cancellationToken).ConfigureAwait(false);
        return row is null || row.Content.Length == 0 ? null : new CompanyLogoFile(row.FileName, row.ContentType, row.Content, row.ModifiedAt);
    }

    public Task SaveAsync(string fileName, string contentType, byte[] content, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Core.usp_TenantLogo_Save", new { FileName = fileName, ContentType = contentType, Content = content }), cancellationToken);

    public Task DeleteAsync(CancellationToken cancellationToken) =>
        sp.ExecuteAsync(new SpCommand("Core.usp_TenantLogo_Delete"), cancellationToken);

    private sealed class LogoRow
    {
        public string FileName { get; init; } = string.Empty;
        public string ContentType { get; init; } = string.Empty;
        public byte[] Content { get; init; } = [];
        public DateTime ModifiedAt { get; init; }
    }
}
