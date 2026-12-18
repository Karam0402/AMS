using System.Text.Json;
using System.Text.RegularExpressions;
using Ams.Configuration.Application.Abstractions;
using Ams.SharedKernel.Results;

namespace Ams.Configuration.Application.Lookups;

public interface ILookupService
{
    Task<Result<IReadOnlyList<LookupListSummary>>> ListAsync(CancellationToken cancellationToken);

    Task<Result<LookupListDetails>> GetAsync(string listCode, LookupQuery query, CancellationToken cancellationToken);

    Task<Result<LookupListDetails>> SaveAsync(string listCode, SaveLookupListRequest request, CancellationToken cancellationToken);
}

public sealed partial class LookupService(ILookupRepository lookups) : ILookupService
{
    private static readonly Error ListNotFound = Error.NotFound("LIST_NOT_FOUND", "The dropdown list was not found.");

    public async Task<Result<IReadOnlyList<LookupListSummary>>> ListAsync(CancellationToken cancellationToken) =>
        Result<IReadOnlyList<LookupListSummary>>.Success(await lookups.ListAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<LookupListDetails>> GetAsync(string listCode, LookupQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!TryNormalize(listCode, out var code))
        {
            return ListNotFound;
        }

        var list = await lookups.GetAsync(code, query, cancellationToken).ConfigureAwait(false);
        return list is null ? ListNotFound : list;
    }

    public async Task<Result<LookupListDetails>> SaveAsync(string listCode, SaveLookupListRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryNormalize(listCode, out var code))
        {
            return Error.Validation("INVALID_LIST_CODE", "List code: 2 to 50 upper-case letters, digits or underscores, starting with a letter.", "code");
        }

        if (IsSystemCode(code))
        {
            return Error.Validation("RESERVED_LIST_CODE", "Lists starting with SYS_ are master data (locations, departments, asset categories). Change them on their own master screen.", "code");
        }

        var items = request.Items.Select((item, index) => new
        {
            code = item.Code.Trim(),
            label = item.Label.Trim(),
            sortOrder = item.SortOrder ?? (index + 1) * 10,
            isActive = item.IsActive ?? true,
        });
        await lookups.SaveAsync(code, request.Name.Trim(), request.IsActive ?? true, JsonSerializer.Serialize(items), cancellationToken).ConfigureAwait(false);
        return (await lookups.GetAsync(code, LookupQuery.None, cancellationToken).ConfigureAwait(false))!;
    }

    /// <summary>SYS_ codes are reserved for master-data lists served live from their master tables.</summary>
    public static bool IsSystemCode(string code) => code.StartsWith("SYS_", StringComparison.Ordinal);

    private static bool TryNormalize(string? listCode, out string code)
    {
        code = (listCode ?? string.Empty).Trim().ToUpperInvariant();
        return ListCodePattern().IsMatch(code);
    }

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,49}$", RegexOptions.CultureInvariant)]
    private static partial Regex ListCodePattern();
}
