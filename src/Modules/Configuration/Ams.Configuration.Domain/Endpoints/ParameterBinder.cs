using System.Globalization;
using System.Text.Json;
using Ams.SharedKernel.Results;

namespace Ams.Configuration.Domain.Endpoints;

/// <summary>A procedure parameter with its value converted to the procedure's declared SQL type.</summary>
public sealed record BoundParameter(string Name, string SqlType, int? MaxLength, byte? Precision, byte? Scale, object? Value);

/// <summary>Takes each mapped parameter from the request and converts it to the approved SQL type. Nothing is ever turned into SQL text.</summary>
public static class ParameterBinder
{
    public static (IReadOnlyList<BoundParameter> Parameters, IReadOnlyList<Error> Errors) Bind(
        EndpointDefinition definition,
        ApprovedProcedure procedure,
        string? routeId,
        IReadOnlyDictionary<string, string?> query,
        JsonElement? body)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(procedure);
        ArgumentNullException.ThrowIfNull(query);
        var parameters = procedure.Parameters.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        var bound = new List<BoundParameter>();
        var errors = new List<Error>();

        foreach (var mapping in definition.Parameters)
        {
            if (!parameters.TryGetValue(mapping.Name, out var parameter))
            {
                continue; // Validated at publish; a registry change since then is caught by IsAvailable.
            }

            var field = mapping.Source switch
            {
                ParameterSources.Route => "id",
                ParameterSources.Query or ParameterSources.Body => mapping.Key ?? mapping.Name,
                _ => mapping.Name,
            };

            string? text = null;
            var present = false;
            switch (mapping.Source)
            {
                case ParameterSources.Route:
                    text = routeId;
                    present = !string.IsNullOrEmpty(routeId);
                    break;
                case ParameterSources.Query:
                    present = query.TryGetValue(mapping.Key ?? string.Empty, out text) && !string.IsNullOrEmpty(text);
                    break;
                case ParameterSources.Body:
                    if (body is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty(mapping.Key ?? string.Empty, out var element) && element.ValueKind != JsonValueKind.Null)
                    {
                        present = true;
                        text = element.ValueKind switch
                        {
                            JsonValueKind.String => element.GetString(),
                            JsonValueKind.True => "true",
                            JsonValueKind.False => "false",
                            _ => element.GetRawText(),
                        };
                    }

                    break;
                case ParameterSources.BodyJson:
                    present = body is not null && body.Value.ValueKind != JsonValueKind.Undefined;
                    text = present ? body!.Value.GetRawText() : null;
                    break;
                case ParameterSources.Constant:
                    present = mapping.Value is not null;
                    text = mapping.Value;
                    break;
            }

            if (!present)
            {
                if (parameter.IsRequired)
                {
                    errors.Add(Error.Validation("REQUIRED", $"'{field}' is required.", field));
                }

                continue;
            }

            if (TryConvert(parameter, text!, out var value, out var problem))
            {
                bound.Add(new BoundParameter(parameter.Name, parameter.SqlType, parameter.MaxLength, parameter.Precision, parameter.Scale, value));
            }
            else
            {
                errors.Add(Error.Validation("INVALID_VALUE", $"'{field}': {problem}", field));
            }
        }

        return (bound, errors);
    }

    public static bool TryConvert(ApprovedParameter parameter, string text, out object? value, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        ArgumentNullException.ThrowIfNull(text);
        value = null;
        problem = null;
        var invariant = CultureInfo.InvariantCulture;
        switch (parameter.SqlType)
        {
            case "int" when int.TryParse(text, NumberStyles.Integer, invariant, out var i):
                value = i;
                return true;
            case "bigint" when long.TryParse(text, NumberStyles.Integer, invariant, out var l):
                value = l;
                return true;
            case "decimal" when decimal.TryParse(text, NumberStyles.Number, invariant, out var d):
                if (!FitsDecimal(d, parameter.Precision ?? 18, parameter.Scale ?? 0))
                {
                    problem = $"too many digits for decimal({parameter.Precision ?? 18},{parameter.Scale ?? 0}).";
                    return false;
                }

                value = d;
                return true;
            case "nvarchar":
                if (parameter.MaxLength is int max && text.Length > max)
                {
                    problem = $"use at most {max} characters.";
                    return false;
                }

                value = text;
                return true;
            case "bit" when bool.TryParse(text, out var b):
                value = b;
                return true;
            case "bit" when text is "0" or "1":
                value = text == "1";
                return true;
            case "date" when DateOnly.TryParseExact(text, "yyyy-MM-dd", invariant, DateTimeStyles.None, out var day):
                value = day.ToDateTime(TimeOnly.MinValue);
                return true;
            case "datetime2" when DateTimeOffset.TryParse(text, invariant, DateTimeStyles.AssumeUniversal, out var moment):
                value = moment.UtcDateTime;
                return true;
            case "uniqueidentifier" when Guid.TryParse(text, out var id):
                value = id;
                return true;
            default:
                problem = parameter.SqlType switch
                {
                    "int" or "bigint" => "enter a whole number.",
                    "decimal" => "enter a number.",
                    "bit" => "enter true or false.",
                    "date" => "enter a date as YYYY-MM-DD.",
                    "datetime2" => "enter a date and time in ISO 8601 format.",
                    "uniqueidentifier" => "enter a valid id.",
                    _ => "this type is not supported.",
                };
                return false;
        }
    }

    private static bool FitsDecimal(decimal value, int precision, int scale)
    {
        var rounded = Math.Round(value, scale);
        if (rounded != value)
        {
            return false;
        }

        var integerDigits = Math.Truncate(Math.Abs(value)).ToString(CultureInfo.InvariantCulture).TrimStart('0').Length;
        return integerDigits <= precision - scale;
    }
}
