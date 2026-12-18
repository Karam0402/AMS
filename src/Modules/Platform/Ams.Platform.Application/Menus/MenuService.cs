using System.Text.Json;
using Ams.Platform.Application.Organization;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Results;

namespace Ams.Platform.Application.Menus;

public interface IMenuRepository
{
    Task<IReadOnlyList<MenuTreeRow>> TreeAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<MenuItem>> ListMenusAsync(CancellationToken cancellationToken);

    Task<bool> SaveMenuAsync(string code, SaveMenuRequest request, string permissionsJson, byte[]? expectedRowVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<ProductItem>> ListProductsAsync(CancellationToken cancellationToken);

    Task<bool> SaveProductAsync(string code, SaveProductRequest request, string menusJson, string tenantsJson, byte[]? expectedRowVersion, CancellationToken cancellationToken);
}

public interface IMenuService
{
    /// <summary>The signed-in user's menu: options of the organisation's products the user may open, as a tree.</summary>
    Task<Result<IReadOnlyList<MenuNode>>> MyMenuAsync(CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<MenuItem>>> ListMenusAsync(CancellationToken cancellationToken);

    Task<Result<Saved>> SaveMenuAsync(string code, SaveMenuRequest request, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<ProductItem>>> ListProductsAsync(CancellationToken cancellationToken);

    Task<Result<Saved>> SaveProductAsync(string code, SaveProductRequest request, CancellationToken cancellationToken);
}

internal sealed class MenuService(IMenuRepository repository) : IMenuService
{
    private static readonly Error InvalidCode = Error.Validation("INVALID_CODE", "Codes use capital letters, digits and _ (up to 50).", "code");
    private static readonly Error InvalidRowVersion = Error.Validation("INVALID_ROW_VERSION", "The row version is not valid. Reload and try again.", "rowVersion");

    public async Task<Result<IReadOnlyList<MenuNode>>> MyMenuAsync(CancellationToken cancellationToken)
    {
        var rows = await repository.TreeAsync(cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<MenuNode>>.Success(BuildTree(rows));
    }

    /// <summary>
    /// Keeps a page (an option with an address and nothing below it) only when the organisation's products include it,
    /// and a section or group only when something below it is kept. Rows come parents first, in display order.
    /// </summary>
    public static IReadOnlyList<MenuNode> BuildTree(IReadOnlyList<MenuTreeRow> rows)
    {
        var children = rows.Where(r => r.ParentCode is not null).ToLookup(r => r.ParentCode!, StringComparer.Ordinal);
        return Build(rows.Where(r => r.ParentCode is null));

        List<MenuNode> Build(IEnumerable<MenuTreeRow> level) =>
            level.OrderBy(r => r.SortOrder).ThenBy(r => r.Label, StringComparer.CurrentCulture)
                .Select(r =>
                {
                    var kids = Build(children[r.Code]);
                    var isPage = kids.Count == 0 && !children.Contains(r.Code) && r.Route is not null;
                    return isPage ? (r.ProductEnabled ? Node(r, kids) : null) : (kids.Count > 0 ? Node(r, kids) : null);
                })
                .OfType<MenuNode>()
                .ToList();

        static MenuNode Node(MenuTreeRow r, List<MenuNode> kids) =>
            new() { Code = r.Code, Label = r.Label, Route = r.Route, Icon = r.Icon, ExactMatch = r.ExactMatch, Children = kids };
    }

    public async Task<Result<IReadOnlyList<MenuItem>>> ListMenusAsync(CancellationToken cancellationToken) =>
        Result<IReadOnlyList<MenuItem>>.Success(await repository.ListMenusAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<Saved>> SaveMenuAsync(string code, SaveMenuRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!MenuCodes.TryCode(code, out var normalized))
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        var parent = string.IsNullOrWhiteSpace(request.ParentCode) ? null : request.ParentCode.Trim().ToUpperInvariant();
        if (parent == normalized)
        {
            return Error.Validation("MENU_CYCLE", "A menu cannot be its own parent.", "parentCode");
        }

        var clean = request with
        {
            Label = request.Label.Trim(),
            ParentCode = parent,
            Route = string.IsNullOrWhiteSpace(request.Route) ? null : request.Route.Trim(),
            Icon = string.IsNullOrWhiteSpace(request.Icon) ? null : request.Icon.Trim(),
        };
        var permissions = JsonSerializer.Serialize((request.Permissions ?? []).Select(p => p.Trim()).Where(p => p.Length > 0).Distinct(StringComparer.Ordinal));
        var created = await repository.SaveMenuAsync(normalized, clean, permissions, expected, cancellationToken).ConfigureAwait(false);
        return new Saved(normalized, created);
    }

    public async Task<Result<IReadOnlyList<ProductItem>>> ListProductsAsync(CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ProductItem>>.Success(await repository.ListProductsAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<Saved>> SaveProductAsync(string code, SaveProductRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!MenuCodes.TryCode(code, out var normalized))
        {
            return InvalidCode;
        }

        if (!TryRowVersion(request.RowVersion, out var expected))
        {
            return InvalidRowVersion;
        }

        static string Codes(IReadOnlyList<string>? list) =>
            JsonSerializer.Serialize((list ?? []).Select(c => c.Trim().ToUpperInvariant()).Where(c => c.Length > 0).Distinct(StringComparer.Ordinal));
        var clean = request with { Name = request.Name.Trim(), Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim() };
        var created = await repository.SaveProductAsync(normalized, clean, Codes(request.Menus), Codes(request.Tenants), expected, cancellationToken).ConfigureAwait(false);
        return new Saved(normalized, created);
    }

    private static bool TryRowVersion(string? text, out byte[]? value)
    {
        value = null;
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        if (!RowVersion.TryDecode(text, out var decoded))
        {
            return false;
        }

        value = decoded;
        return true;
    }
}
