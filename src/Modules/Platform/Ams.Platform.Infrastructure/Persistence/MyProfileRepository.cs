using Ams.Infrastructure.Data.Sql;
using Ams.Platform.Application.Account;

namespace Ams.Platform.Infrastructure.Persistence;

internal sealed class MyProfileRepository(IStoredProcedureExecutor sp) : IMyProfileRepository
{
    public Task<MyProfile?> GetAsync(CancellationToken cancellationToken) =>
        sp.QuerySingleOrDefaultAsync<MyProfile>(new SpCommand("Security.usp_User_GetMyProfile"), cancellationToken);

    public Task SaveAsync(SaveMyProfileRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
        sp.ExecuteAsync(
            new SpCommand("Security.usp_User_SaveMyProfile", new
            {
                request.DisplayName,
                request.Email,
                request.Phone,
                request.LanguageCode,
                request.CurrencyCode,
                request.LocationCode,
                request.DefaultScreen,
                ExpectedRowVer = expectedRowVersion,
            }),
            cancellationToken);
}
