using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Ams.Infrastructure.Logging;

/// <summary>
/// Masks passwords, tokens and other confidential values before anything is logged.
/// A property is masked when its name contains one of the sensitive fragments (case-insensitive).
/// </summary>
public interface ISensitiveDataMasker
{
    string? MaskJson(string? json);

    string? MaskQueryString(string? queryString);
}

public sealed class SensitiveDataMasker : ISensitiveDataMasker
{
    public const string Mask = "***";

    private static readonly string[] BuiltInFragments =
    [
        "password", "pwd", "secret", "token", "authorization", "apikey", "api_key", "pincode", "otpcode",
        "cardnumber", "cvv", "iban", "ssn", "connectionstring",
    ];

    private readonly string[] _fragments;
    private readonly int _maxLength;

    public SensitiveDataMasker(IOptions<LoggingOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _fragments = [.. BuiltInFragments, .. options.Value.AdditionalSensitiveFields.Select(f => f.ToUpperInvariant().ToLowerInvariant())];
        _maxLength = options.Value.MaxPayloadLength;
    }

    public bool IsSensitive(string name)
    {
        var lower = name.ToUpperInvariant().ToLowerInvariant();
        return _fragments.Any(f => lower.Contains(f, StringComparison.Ordinal));
    }

    public string? MaskJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return json;
        }

        string result;
        try
        {
            var node = JsonNode.Parse(json);
            MaskNode(node);
            result = node?.ToJsonString() ?? string.Empty;
        }
        catch (JsonException)
        {
            // Not JSON: never log raw text that might hold secrets.
            result = $"[non-JSON payload, {json.Length} chars]";
        }

        return result.Length > _maxLength ? string.Concat(result.AsSpan(0, _maxLength), "...[truncated]") : result;
    }

    public string? MaskQueryString(string? queryString)
    {
        if (string.IsNullOrEmpty(queryString))
        {
            return queryString;
        }

        var parts = queryString.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        var masked = parts.Select(p =>
        {
            var eq = p.IndexOf('=', StringComparison.Ordinal);
            var name = eq < 0 ? p : p[..eq];
            return eq >= 0 && IsSensitive(Uri.UnescapeDataString(name)) ? $"{name}={Mask}" : p;
        });
        return "?" + string.Join('&', masked);
    }

    private void MaskNode(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var property in obj.ToList())
                {
                    if (IsSensitive(property.Key))
                    {
                        obj[property.Key] = Mask;
                    }
                    else
                    {
                        MaskNode(property.Value);
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    MaskNode(item);
                }

                break;
        }
    }
}
