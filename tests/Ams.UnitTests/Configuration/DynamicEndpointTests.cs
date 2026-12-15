using System.Text.Json;
using Ams.Configuration.Domain.Endpoints;

namespace Ams.UnitTests.Configuration;

public class DynamicEndpointTests
{
    private static readonly ApprovedProcedure Lookup = new(
        "Data.usp_Thing_Get",
        "Get a thing",
        ApprovedProcedure.Read,
        ResultShapes.Single,
        IsAvailable: true,
        [
            new ApprovedParameter { Name = "Id", SqlType = "uniqueidentifier", IsRequired = true },
            new ApprovedParameter { Name = "Code", SqlType = "nvarchar", MaxLength = 5 },
            new ApprovedParameter { Name = "Amount", SqlType = "decimal", Precision = 6, Scale = 2 },
            new ApprovedParameter { Name = "Since", SqlType = "date" },
            new ApprovedParameter { Name = "Active", SqlType = "bit" },
        ]);

    private static readonly IReadOnlyDictionary<string, ApprovedProcedure> Registry = new Dictionary<string, ApprovedProcedure> { [Lookup.Name] = Lookup };

    private static readonly Dictionary<string, string?> NoQuery = [];

    [Fact]
    public void Values_are_bound_with_their_declared_types()
    {
        var definition = new EndpointDefinition
        {
            Procedure = Lookup.Name,
            Parameters =
            [
                new ParameterMapping { Name = "Id", Source = ParameterSources.Route },
                new ParameterMapping { Name = "Amount", Source = ParameterSources.Query, Key = "amount" },
                new ParameterMapping { Name = "Since", Source = ParameterSources.Query, Key = "since" },
                new ParameterMapping { Name = "Active", Source = ParameterSources.Constant, Value = "1" },
            ],
        };
        var id = Guid.NewGuid();

        var (parameters, errors) = ParameterBinder.Bind(definition, Lookup, id.ToString(), new Dictionary<string, string?> { ["amount"] = "1234.50", ["since"] = "2026-01-31" }, null);

        Assert.Empty(errors);
        Assert.Equal(id, parameters.Single(p => p.Name == "Id").Value);
        Assert.Equal(1234.50m, parameters.Single(p => p.Name == "Amount").Value);
        Assert.Equal(new DateTime(2026, 1, 31), parameters.Single(p => p.Name == "Since").Value);
        Assert.Equal(true, parameters.Single(p => p.Name == "Active").Value);
    }

    [Theory]
    [InlineData("amount", "12345.67")]   // more digits than decimal(6,2)
    [InlineData("amount", "1.234")]      // more decimals than the scale
    [InlineData("code", "TOOLONG")]      // longer than nvarchar(5)
    [InlineData("since", "31/01/2026")]
    public void Values_that_do_not_fit_are_refused(string key, string value)
    {
        var definition = new EndpointDefinition
        {
            Procedure = Lookup.Name,
            Parameters =
            [
                new ParameterMapping { Name = "Id", Source = ParameterSources.Constant, Value = Guid.Empty.ToString() },
                new ParameterMapping { Name = "Amount", Source = ParameterSources.Query, Key = "amount" },
                new ParameterMapping { Name = "Code", Source = ParameterSources.Query, Key = "code" },
                new ParameterMapping { Name = "Since", Source = ParameterSources.Query, Key = "since" },
            ],
        };

        var (_, errors) = ParameterBinder.Bind(definition, Lookup, null, new Dictionary<string, string?> { [key] = value }, null);

        Assert.Equal(key, Assert.Single(errors).Field);
    }

    [Fact]
    public void Missing_required_values_are_reported()
    {
        var definition = new EndpointDefinition { Procedure = Lookup.Name, Parameters = [new ParameterMapping { Name = "Id", Source = ParameterSources.Route }] };

        var (_, errors) = ParameterBinder.Bind(definition, Lookup, null, NoQuery, null);

        Assert.Equal("REQUIRED", Assert.Single(errors).Code);
    }

    [Fact]
    public void Body_values_are_read_by_property_name()
    {
        var definition = new EndpointDefinition
        {
            Method = "POST",
            Procedure = Lookup.Name,
            Parameters = [new ParameterMapping { Name = "Id", Source = ParameterSources.Body, Key = "id" }, new ParameterMapping { Name = "Active", Source = ParameterSources.Body, Key = "on" }],
        };
        var id = Guid.NewGuid();
        using var body = JsonDocument.Parse($$"""{"id":"{{id}}","on":false}""");

        var (parameters, errors) = ParameterBinder.Bind(definition, Lookup, null, NoQuery, body.RootElement);

        Assert.Empty(errors);
        Assert.Equal(false, parameters.Single(p => p.Name == "Active").Value);
    }

    [Fact]
    public void Validator_refuses_unsafe_or_incomplete_endpoints()
    {
        var definition = new EndpointDefinition
        {
            Method = "PATCH",
            Procedure = Lookup.Name,
            RateLimitPerMinute = 0,
            Parameters =
            [
                new ParameterMapping { Name = "UserId", Source = ParameterSources.Query, Key = "u" },
                new ParameterMapping { Name = "Nope", Source = ParameterSources.Query, Key = "n" },
                new ParameterMapping { Name = "Code", Source = "header" },
                new ParameterMapping { Name = "Amount", Source = ParameterSources.Constant, Value = "abc" },
            ],
        };

        var codes = EndpointDefinitionValidator.Validate(definition, Registry, new HashSet<string>()).Select(e => e.Code).ToList();

        Assert.Contains("INVALID_METHOD", codes);
        Assert.Contains("INVALID_RATE_LIMIT", codes);
        Assert.Contains("INJECTED_PARAMETER", codes);
        Assert.Contains("UNKNOWN_PARAMETER", codes);
        Assert.Contains("UNKNOWN_SOURCE", codes);
        Assert.Contains("INVALID_CONSTANT", codes);
        Assert.Contains("REQUIRED_PARAMETER_UNMAPPED", codes);
    }

    [Fact]
    public void Unavailable_or_unapproved_procedures_cannot_be_published()
    {
        var unavailable = Lookup with { IsAvailable = false };
        var registry = new Dictionary<string, ApprovedProcedure> { [unavailable.Name] = unavailable };
        var mapped = new EndpointDefinition { Procedure = unavailable.Name, Parameters = [new ParameterMapping { Name = "Id", Source = ParameterSources.Route }] };

        Assert.Contains("PROCEDURE_UNAVAILABLE", EndpointDefinitionValidator.Validate(mapped, registry, new HashSet<string>()).Select(e => e.Code));
        Assert.Contains("PROCEDURE_NOT_APPROVED", EndpointDefinitionValidator.Validate(mapped with { Procedure = "Admin.usp_Anything" }, registry, new HashSet<string>()).Select(e => e.Code));
    }
}
