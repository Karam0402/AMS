using System.Text.Json;
using Ams.Configuration.Domain.Forms;

namespace Ams.Configuration.Domain.Endpoints;

/// <summary>
/// A tenant-designed API endpoint: one HTTP method that calls one approved stored procedure,
/// with each procedure parameter taken from the route, query string, body or a fixed value.
/// </summary>
public sealed record EndpointDefinition
{
    public static EndpointDefinition Empty { get; } = new();

    /// <summary>GET, POST, PUT or DELETE.</summary>
    public string Method { get; init; } = "GET";

    /// <summary>Approved procedure, as Schema.Name.</summary>
    public string Procedure { get; init; } = string.Empty;

    public IReadOnlyList<ParameterMapping> Parameters { get; init; } = [];

    /// <summary>Optional published form: the request body is checked against it before the procedure runs.</summary>
    public string? FormCode { get; init; }

    /// <summary>Optional calls allowed per minute for each organisation.</summary>
    public int? RateLimitPerMinute { get; init; }

    public static EndpointDefinition Parse(string json) =>
        JsonSerializer.Deserialize<EndpointDefinition>(json, FormDefinition.JsonOptions) ?? Empty;

    public string ToJson() => JsonSerializer.Serialize(this, FormDefinition.JsonOptions);
}

public sealed record ParameterMapping
{
    /// <summary>Procedure parameter name, without @.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>One of <see cref="ParameterSources"/>.</summary>
    public string Source { get; init; } = ParameterSources.Query;

    /// <summary>Query-string name or body property for query and body sources.</summary>
    public string? Key { get; init; }

    /// <summary>The fixed value for the constant source, written as text.</summary>
    public string? Value { get; init; }
}

public static class ParameterSources
{
    /// <summary>The optional id segment: /dyn/{code}/{id}.</summary>
    public const string Route = "route";
    public const string Query = "query";
    public const string Body = "body";

    /// <summary>The whole JSON body, for an nvarchar(max) parameter.</summary>
    public const string BodyJson = "bodyJson";
    public const string Constant = "constant";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Route, Query, Body, BodyJson, Constant };
}

/// <summary>A procedure in the approved registry.</summary>
public sealed record ApprovedProcedure(
    string Name,
    string Description,
    string Kind,
    string ResultShape,
    bool IsAvailable,
    IReadOnlyList<ApprovedParameter> Parameters)
{
    public const string Read = "Read";
    public const string Write = "Write";
}

public sealed class ApprovedParameter
{
    public string Name { get; init; } = string.Empty;
    public string SqlType { get; init; } = string.Empty;
    public int? MaxLength { get; init; }
    public byte? Precision { get; init; }
    public byte? Scale { get; init; }
    public bool IsRequired { get; init; }
}

public static class ResultShapes
{
    public const string None = "None";
    public const string Single = "Single";
    public const string List = "List";
    public const string Paged = "Paged";
}
