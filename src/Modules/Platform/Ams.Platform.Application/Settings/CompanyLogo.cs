using System.Text;
using System.Text.RegularExpressions;
using Ams.SharedKernel.Results;

namespace Ams.Platform.Application.Settings;

/// <summary>The organisation's company logo. <see cref="DataUrl"/> is null when none is set.</summary>
public sealed record CompanyLogo(string? DataUrl, string? FileName, string? ContentType, int SizeBytes, DateTime? ModifiedAt)
{
    public static readonly CompanyLogo None = new(null, null, null, 0, null);
}

/// <summary>The stored logo file as the database holds it.</summary>
public sealed record CompanyLogoFile(string FileName, string ContentType, byte[] Content, DateTime ModifiedAt);

/// <summary>A new logo: the file's bytes in base64 (a data: URL is accepted as well).</summary>
public sealed record SaveCompanyLogoRequest(string? FileName, string? ContentType, string? Content);

public interface ICompanyLogoRepository
{
    Task<CompanyLogoFile?> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(string fileName, string contentType, byte[] content, CancellationToken cancellationToken);

    Task DeleteAsync(CancellationToken cancellationToken);
}

public interface ICompanyLogoService
{
    Task<Result<CompanyLogo>> GetAsync(CancellationToken cancellationToken);

    Task<Result<CompanyLogo>> SaveAsync(SaveCompanyLogoRequest request, CancellationToken cancellationToken);

    Task<Result<CompanyLogo>> DeleteAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Checks a logo before it is stored: PNG, JPEG or SVG, judged by the file's own bytes rather than its name,
/// at most 512 KB, and an SVG may hold no scripts, event handlers, external links or embedded HTML.
/// </summary>
public static partial class CompanyLogoRules
{
    public const int MaxBytes = 512 * 1024;

    public static readonly string[] ContentTypes = ["image/png", "image/jpeg", "image/svg+xml"];

    [GeneratedRegex(@"<\s*script|<\s*foreignObject|\son[a-z]+\s*=|javascript:|<\s*iframe|<\s*embed|<\s*object|xlink:href\s*=\s*[""'](?!#|data:image/)|\shref\s*=\s*[""'](?!#|data:image/)", RegexOptions.IgnoreCase)]
    private static partial Regex UnsafeSvg();

    [GeneratedRegex(@"<svg[\s>]", RegexOptions.IgnoreCase)]
    private static partial Regex SvgRoot();

    /// <summary>The content type the bytes really are, or null when they are not a PNG, JPEG or SVG.</summary>
    public static string? Sniff(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A)
        {
            return "image/png";
        }

        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
        {
            return "image/jpeg";
        }

        var head = Encoding.UTF8.GetString(b[..Math.Min(b.Length, 4096)]).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return head.StartsWith('<') && SvgRoot().IsMatch(head) ? "image/svg+xml" : null;
    }

    public static Result<(string FileName, string ContentType, byte[] Content)> Check(SaveCompanyLogoRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var raw = request.Content?.Trim() ?? string.Empty;
        var comma = raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? raw.IndexOf(',', StringComparison.Ordinal) : -1;
        if (comma >= 0)
        {
            raw = raw[(comma + 1)..];
        }

        if (raw.Length == 0)
        {
            return Error.Validation("LOGO_REQUIRED", "Choose a logo file.", "content");
        }

        // Base64 is 4/3 of the file: refuse anything clearly too big before decoding it.
        if (raw.Length > (MaxBytes / 3 * 4) + 8)
        {
            return Error.Validation("LOGO_TOO_LARGE", "The logo must be 512 KB or smaller.", "content");
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(raw);
        }
        catch (FormatException)
        {
            return Error.Validation("LOGO_INVALID", "The logo file could not be read.", "content");
        }

        if (bytes.Length == 0)
        {
            return Error.Validation("LOGO_REQUIRED", "Choose a logo file.", "content");
        }

        if (bytes.Length > MaxBytes)
        {
            return Error.Validation("LOGO_TOO_LARGE", "The logo must be 512 KB or smaller.", "content");
        }

        var type = Sniff(bytes);
        if (type is null)
        {
            return Error.Validation("LOGO_INVALID_TYPE", "The logo must be a PNG, JPG or SVG image.", "content");
        }

        if (type == "image/svg+xml" && UnsafeSvg().IsMatch(Encoding.UTF8.GetString(bytes)))
        {
            return Error.Validation("LOGO_UNSAFE_SVG", "This SVG contains scripts or links. Export it again as a plain SVG, or use a PNG.", "content");
        }

        var name = Path.GetFileName((request.FileName ?? string.Empty).Trim());
        if (name.Length == 0)
        {
            name = type switch { "image/png" => "logo.png", "image/jpeg" => "logo.jpg", _ => "logo.svg" };
        }

        return (name.Length > 200 ? name[..200] : name, type, bytes);
    }

    public static CompanyLogo ToLogo(CompanyLogoFile? file) => file is null
        ? CompanyLogo.None
        : new CompanyLogo($"data:{file.ContentType};base64,{Convert.ToBase64String(file.Content)}", file.FileName, file.ContentType, file.Content.Length, file.ModifiedAt);
}

public sealed class CompanyLogoService(ICompanyLogoRepository repository) : ICompanyLogoService
{
    public async Task<Result<CompanyLogo>> GetAsync(CancellationToken cancellationToken) =>
        CompanyLogoRules.ToLogo(await repository.GetAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<CompanyLogo>> SaveAsync(SaveCompanyLogoRequest request, CancellationToken cancellationToken)
    {
        var checkedFile = CompanyLogoRules.Check(request);
        if (!checkedFile.IsSuccess)
        {
            return Result<CompanyLogo>.Failure(checkedFile.Errors);
        }

        var (name, type, bytes) = checkedFile.Value;
        await repository.SaveAsync(name, type, bytes, cancellationToken).ConfigureAwait(false);
        return await GetAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<CompanyLogo>> DeleteAsync(CancellationToken cancellationToken)
    {
        await repository.DeleteAsync(cancellationToken).ConfigureAwait(false);
        return CompanyLogo.None;
    }
}
