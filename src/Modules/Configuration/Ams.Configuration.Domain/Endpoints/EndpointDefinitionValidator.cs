using Ams.SharedKernel.Results;

namespace Ams.Configuration.Domain.Endpoints;

/// <summary>Checks an endpoint draft against the approved procedure registry before it is published.</summary>
public static class EndpointDefinitionValidator
{
    private static readonly IReadOnlySet<string> Methods = new HashSet<string>(StringComparer.Ordinal) { "GET", "POST", "PUT", "DELETE" };
    private static readonly IReadOnlySet<string> Injected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "TenantId", "UserId", "CorrelationId" };

    /// <param name="registry">Approved procedures by name.</param>
    /// <param name="publishedForms">Codes of the organisation's published forms.</param>
    public static IReadOnlyList<Error> Validate(
        EndpointDefinition definition,
        IReadOnlyDictionary<string, ApprovedProcedure> registry,
        IReadOnlySet<string> publishedForms)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(publishedForms);
        var errors = new List<Error>();

        if (!Methods.Contains(definition.Method))
        {
            errors.Add(Error.Validation("INVALID_METHOD", "Method must be GET, POST, PUT or DELETE.", "method"));
        }

        if (definition.RateLimitPerMinute is < 1 or > 10000)
        {
            errors.Add(Error.Validation("INVALID_RATE_LIMIT", "Rate limit must be between 1 and 10000 calls a minute.", "rateLimitPerMinute"));
        }

        if (definition.FormCode is not null)
        {
            if (!publishedForms.Contains(definition.FormCode))
            {
                errors.Add(Error.Validation("UNKNOWN_FORM", $"Form '{definition.FormCode}' does not exist or is not published.", "formCode"));
            }

            if (definition.Method is not ("POST" or "PUT"))
            {
                errors.Add(Error.Validation("FORM_NEEDS_BODY", "Only POST and PUT endpoints can check a body against a form.", "formCode"));
            }
        }

        if (!registry.TryGetValue(definition.Procedure, out var procedure))
        {
            errors.Add(Error.Validation("PROCEDURE_NOT_APPROVED", $"'{definition.Procedure}' is not an approved procedure.", "procedure"));
            return errors;
        }

        if (!procedure.IsAvailable)
        {
            errors.Add(Error.Validation("PROCEDURE_UNAVAILABLE", $"'{procedure.Name}' is switched off or no longer matches its approval. Ask a DBA to review it.", "procedure"));
        }

        if (procedure.Kind == ApprovedProcedure.Write && definition.Method == "GET")
        {
            errors.Add(Error.Validation("WRITE_NEEDS_POST", $"'{procedure.Name}' changes data, so the endpoint can't use GET.", "method"));
        }

        var parameters = procedure.Parameters.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        var mapped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < definition.Parameters.Count; i++)
        {
            var mapping = definition.Parameters[i];
            var path = $"parameters[{i}]";
            if (Injected.Contains(mapping.Name))
            {
                errors.Add(Error.Validation("INJECTED_PARAMETER", $"{mapping.Name} is always set by AMS from the signed-in user and can't be mapped.", path + ".name"));
                continue;
            }

            if (!parameters.TryGetValue(mapping.Name, out var parameter))
            {
                errors.Add(Error.Validation("UNKNOWN_PARAMETER", $"'{procedure.Name}' has no approved parameter '{mapping.Name}'.", path + ".name"));
                continue;
            }

            if (!mapped.Add(mapping.Name))
            {
                errors.Add(Error.Validation("DUPLICATE_PARAMETER", $"Parameter '{mapping.Name}' is mapped more than once.", path + ".name"));
            }

            ValidateMapping(definition, mapping, parameter, path, errors);
        }

        foreach (var required in procedure.Parameters.Where(p => p.IsRequired && !mapped.Contains(p.Name)))
        {
            errors.Add(Error.Validation("REQUIRED_PARAMETER_UNMAPPED", $"Required parameter '{required.Name}' has no source.", "parameters"));
        }

        return errors;
    }

    private static void ValidateMapping(EndpointDefinition definition, ParameterMapping mapping, ApprovedParameter parameter, string path, List<Error> errors)
    {
        switch (mapping.Source)
        {
            case ParameterSources.Route:
                break;
            case ParameterSources.Query:
                if (string.IsNullOrWhiteSpace(mapping.Key) || mapping.Key.Length > 100)
                {
                    errors.Add(Error.Validation("KEY_REQUIRED", $"Give the query-string name for '{mapping.Name}'.", path + ".key"));
                }

                break;
            case ParameterSources.Body:
            case ParameterSources.BodyJson:
                if (definition.Method is "GET" or "DELETE")
                {
                    errors.Add(Error.Validation("NO_BODY", $"{definition.Method} requests have no body ('{mapping.Name}').", path + ".source"));
                }
                else if (mapping.Source == ParameterSources.Body && (string.IsNullOrWhiteSpace(mapping.Key) || mapping.Key.Length > 100))
                {
                    errors.Add(Error.Validation("KEY_REQUIRED", $"Give the body property for '{mapping.Name}'.", path + ".key"));
                }
                else if (mapping.Source == ParameterSources.BodyJson && (parameter.SqlType != "nvarchar" || parameter.MaxLength is not null))
                {
                    errors.Add(Error.Validation("BODY_JSON_NEEDS_TEXT", $"The whole body can only go to an nvarchar(max) parameter ('{mapping.Name}').", path + ".source"));
                }

                break;
            case ParameterSources.Constant:
                if (mapping.Value is null || !ParameterBinder.TryConvert(parameter, mapping.Value, out _, out _))
                {
                    errors.Add(Error.Validation("INVALID_CONSTANT", $"The fixed value for '{mapping.Name}' is not a valid {parameter.SqlType}.", path + ".value"));
                }

                break;
            default:
                errors.Add(Error.Validation("UNKNOWN_SOURCE", $"Source must be one of: {string.Join(", ", ParameterSources.All)}.", path + ".source"));
                break;
        }
    }
}
