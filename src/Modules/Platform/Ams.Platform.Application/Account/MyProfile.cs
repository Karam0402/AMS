using Ams.Platform.Application.Settings;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Results;
using FluentValidation;

namespace Ams.Platform.Application.Account;

/// <summary>My Profile: the signed-in user's own details. Language and currency null = the organisation's.</summary>
public sealed class MyProfile
{
    public required string UserName { get; init; }
    public required string DisplayName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? LanguageCode { get; init; }
    public string? CurrencyCode { get; init; }
    public string? LocationCode { get; init; }
    public string? LocationName { get; init; }
    public string? DefaultScreen { get; init; }
    public string? OrganizationLanguageCode { get; init; }
    public string? OrganizationCurrencyCode { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

public sealed record SaveMyProfileRequest(
    string DisplayName,
    string? Email,
    string? Phone,
    string? LanguageCode,
    string? CurrencyCode,
    string? LocationCode,
    string? DefaultScreen,
    string? RowVersion);

public sealed class SaveMyProfileRequestValidator : AbstractValidator<SaveMyProfileRequest>
{
    public SaveMyProfileRequestValidator()
    {
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_DISPLAY_NAME");
        RuleFor(x => x.Email).MaximumLength(256).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email)).WithErrorCode("INVALID_EMAIL");
        RuleFor(x => x.Phone).MaximumLength(50).WithErrorCode("INVALID_PHONE");
        RuleFor(x => x.LanguageCode).Matches(RegionalRules.LanguagePattern).When(x => !string.IsNullOrEmpty(x.LanguageCode)).WithErrorCode("INVALID_LANGUAGE");
        RuleFor(x => x.CurrencyCode).Matches(RegionalRules.CurrencyPattern).When(x => !string.IsNullOrEmpty(x.CurrencyCode)).WithErrorCode("INVALID_CURRENCY");
        RuleFor(x => x.LocationCode).MaximumLength(50).WithErrorCode("INVALID_LOCATION");
        RuleFor(x => x.DefaultScreen).Matches(RegionalRules.ScreenPattern).When(x => !string.IsNullOrEmpty(x.DefaultScreen)).WithErrorCode("INVALID_SCREEN");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public interface IMyProfileRepository
{
    Task<MyProfile?> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(SaveMyProfileRequest request, byte[]? expectedRowVersion, CancellationToken cancellationToken);
}

public interface IMyProfileService
{
    Task<Result<MyProfile>> GetAsync(CancellationToken cancellationToken);

    Task<Result<MyProfile>> SaveAsync(SaveMyProfileRequest request, CancellationToken cancellationToken);
}

internal sealed class MyProfileService(IMyProfileRepository repository) : IMyProfileService
{
    private static readonly Error NotFound = Error.NotFound("USER_NOT_FOUND", "Your user record was not found.");

    public async Task<Result<MyProfile>> GetAsync(CancellationToken cancellationToken) =>
        await repository.GetAsync(cancellationToken).ConfigureAwait(false) is { } profile ? profile : NotFound;

    public async Task<Result<MyProfile>> SaveAsync(SaveMyProfileRequest request, CancellationToken cancellationToken)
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

        static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        var clean = request with
        {
            DisplayName = request.DisplayName.Trim(),
            Email = Clean(request.Email),
            Phone = Clean(request.Phone),
            LanguageCode = Clean(request.LanguageCode),
            CurrencyCode = Clean(request.CurrencyCode)?.ToUpperInvariant(),
            LocationCode = Clean(request.LocationCode),
            DefaultScreen = Clean(request.DefaultScreen),
        };
        await repository.SaveAsync(clean, expected, cancellationToken).ConfigureAwait(false);
        return await GetAsync(cancellationToken).ConfigureAwait(false);
    }
}
