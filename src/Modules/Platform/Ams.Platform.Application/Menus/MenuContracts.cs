using FluentValidation;

namespace Ams.Platform.Application.Menus;

/// <summary>One option of the signed-in user's menu. A top-level node is a sidebar section; QUICK is the Quick links section.</summary>
public sealed class MenuNode
{
    public required string Code { get; init; }
    public required string Label { get; init; }
    public string? Route { get; init; }
    public string? Icon { get; init; }
    public bool ExactMatch { get; init; }
    public IReadOnlyList<MenuNode> Children { get; init; } = [];
}

/// <summary>A row of Core.usp_Menu_Tree: an option the user may see, and whether the organisation's products include it.</summary>
public sealed class MenuTreeRow
{
    public required string Code { get; init; }
    public string? ParentCode { get; init; }
    public required string Label { get; init; }
    public string? Route { get; init; }
    public string? Icon { get; init; }
    public int SortOrder { get; init; }
    public bool ExactMatch { get; init; }
    public bool ProductEnabled { get; init; }
}

/// <summary>A menu option on the Menus screen (SYSTEM organisation).</summary>
public sealed class MenuItem
{
    public required string Code { get; init; }
    public string? ParentCode { get; init; }
    public string? ParentLabel { get; init; }
    public required string Label { get; init; }
    public string? Route { get; init; }
    public string? Icon { get; init; }
    public int SortOrder { get; init; }
    public bool ExactMatch { get; init; }
    public bool IsActive { get; init; }

    /// <summary>Comma list from the database; clients see <see cref="PermissionCodes"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Permissions { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string? Products { get; init; }

    public IReadOnlyList<string> PermissionCodes => MenuCodes.Split(Permissions);

    public IReadOnlyList<string> ProductCodes => MenuCodes.Split(Products);

    public string? ChangedBy { get; init; }
    public DateTime? ChangedAt { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);
}

/// <summary>A product on the Products screen, with its menus and the organisations that have it.</summary>
public sealed class ProductItem
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public int SortOrder { get; init; }
    public bool IsActive { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string? MenuCodes { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string? TenantCodes { get; init; }

    public IReadOnlyList<string> Menus => Ams.Platform.Application.Menus.MenuCodes.Split(MenuCodes);

    public IReadOnlyList<string> Tenants => Ams.Platform.Application.Menus.MenuCodes.Split(TenantCodes);

    public string? ChangedBy { get; init; }
    public DateTime? ChangedAt { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public byte[] RowVer { get; init; } = [];

    public string RowVersion => Ams.SharedKernel.Api.RowVersion.Encode(RowVer);

}

public static partial class MenuCodes
{
    [System.Text.RegularExpressions.GeneratedRegex("^[A-Z0-9][A-Z0-9_]{0,49}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex Pattern();

    [System.Text.RegularExpressions.GeneratedRegex("^[a-zA-Z][a-zA-Z0-9]{0,49}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex IconPattern();

    public static bool TryCode(string? value, out string code)
    {
        code = (value ?? string.Empty).Trim().ToUpperInvariant();
        return Pattern().IsMatch(code);
    }

    public static bool IsIcon(string? value) => string.IsNullOrWhiteSpace(value) || IconPattern().IsMatch(value.Trim());

    public static IReadOnlyList<string> Split(string? list) =>
        string.IsNullOrWhiteSpace(list) ? [] : list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

public sealed record SaveMenuRequest(
    string Label, string? ParentCode, string? Route, string? Icon, int SortOrder, bool ExactMatch, bool IsActive,
    IReadOnlyList<string>? Permissions, string? RowVersion);

public sealed class SaveMenuRequestValidator : AbstractValidator<SaveMenuRequest>
{
    public SaveMenuRequestValidator()
    {
        RuleFor(x => x.Label).NotEmpty().MaximumLength(100).WithErrorCode("INVALID_LABEL");
        RuleFor(x => x.ParentCode).Must(c => string.IsNullOrWhiteSpace(c) || MenuCodes.TryCode(c, out _)).WithErrorCode("UNKNOWN_PARENT_MENU");
        RuleFor(x => x.Route).Must(r => string.IsNullOrWhiteSpace(r) || r.Trim().StartsWith('/')).MaximumLength(200)
            .WithMessage("A page address starts with /, for example /assets.").WithErrorCode("INVALID_ROUTE");
        RuleFor(x => x.Icon).Must(MenuCodes.IsIcon).WithErrorCode("INVALID_ICON");
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 100000).WithErrorCode("INVALID_SORT_ORDER");
        RuleFor(x => x.Permissions).Must(p => p is null || p.Count <= 50).WithErrorCode("INVALID_PERMISSIONS");
        RuleForEach(x => x.Permissions).NotEmpty().MaximumLength(150).WithErrorCode("UNKNOWN_PERMISSION");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}

public sealed record SaveProductRequest(
    string Name, string? Description, int SortOrder, bool IsActive, IReadOnlyList<string>? Menus, IReadOnlyList<string>? Tenants, string? RowVersion);

public sealed class SaveProductRequestValidator : AbstractValidator<SaveProductRequest>
{
    public SaveProductRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100).WithErrorCode("INVALID_NAME");
        RuleFor(x => x.Description).MaximumLength(500).WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 100000).WithErrorCode("INVALID_SORT_ORDER");
        RuleFor(x => x.Menus).Must(m => m is null || m.Count <= 1000).WithErrorCode("UNKNOWN_MENU");
        RuleFor(x => x.Tenants).Must(t => t is null || t.Count <= 10000).WithErrorCode("UNKNOWN_TENANT");
        RuleFor(x => x.RowVersion).MaximumLength(20).WithErrorCode("INVALID_ROW_VERSION");
    }
}
