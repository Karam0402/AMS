using System.Text.Json;
using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Domain.Forms;

namespace Ams.Configuration.Application.Lookups;

/// <summary>
/// Loads, for each dropdown list a form uses, which of the codes in the submitted data (and field defaults) are active.
/// Only those codes are asked for, so a list with hundreds of thousands of items (locations) is never loaded whole.
/// </summary>
public static class LookupChoices
{
    public static async Task<IReadOnlyDictionary<string, IReadOnlySet<string>>> LoadAsync(
        ILookupRepository lookups, FormDefinition definition, JsonElement data, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lookups);
        ArgumentNullException.ThrowIfNull(definition);
        var result = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (var group in definition.Fields.Where(f => !f.Hidden && f.LookupList is not null).GroupBy(f => f.LookupList!, StringComparer.Ordinal))
        {
            var candidates = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in group)
            {
                if (!string.IsNullOrWhiteSpace(field.DefaultValue))
                {
                    AddCandidates(candidates, field.DefaultValue);
                }

                if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty(field.Code, out var value))
                {
                    AddCandidates(candidates, value);
                }
            }

            if (candidates.Count == 0)
            {
                result[group.Key] = new HashSet<string>();
                continue;
            }

            var list = await lookups.GetAsync(group.Key, new LookupQuery(Codes: candidates.Take(500).ToList()), cancellationToken).ConfigureAwait(false);
            result[group.Key] = list is { IsActive: true }
                ? list.Items.Where(i => i.IsActive).Select(i => i.Code).ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>();
        }

        return result;
    }

    private static void AddCandidates(HashSet<string> into, string defaultValue)
    {
        try
        {
            using var document = JsonDocument.Parse(defaultValue);
            AddCandidates(into, document.RootElement);
        }
        catch (JsonException)
        {
            into.Add(defaultValue.Trim());
        }
    }

    private static void AddCandidates(HashSet<string> into, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString()!.Trim();
            if (text.Length > 0)
            {
                into.Add(text);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String))
            {
                AddCandidates(into, item);
            }
        }
    }
}
