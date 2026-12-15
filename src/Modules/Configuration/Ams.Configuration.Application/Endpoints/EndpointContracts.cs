using Ams.Configuration.Domain.Endpoints;
using FluentValidation;

namespace Ams.Configuration.Application.Endpoints;

public sealed record CreateEndpointRequest(string Code, string Name, string? Description, EndpointDefinition? Definition);

public sealed record SaveEndpointDraftRequest(string Name, string? Description, bool? IsActive, EndpointDefinition Definition, string? RowVersion);

public sealed record PublishEndpointRequest(string? RowVersion);

public sealed class CreateEndpointRequestValidator : AbstractValidator<CreateEndpointRequest>
{
    public CreateEndpointRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Matches(EndpointCodes.Pattern).WithErrorCode("INVALID_ENDPOINT_CODE")
            .WithMessage("Endpoint code: 2 to 50 lower-case letters, digits or hyphens, starting with a letter (for example laptop-list).");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_ENDPOINT_NAME");
        RuleFor(x => x.Description).MaximumLength(1000).WithErrorCode("INVALID_DESCRIPTION");
    }
}

public sealed class SaveEndpointDraftRequestValidator : AbstractValidator<SaveEndpointDraftRequest>
{
    public SaveEndpointDraftRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_ENDPOINT_NAME");
        RuleFor(x => x.Description).MaximumLength(1000).WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.Definition).NotNull().WithErrorCode("DEFINITION_REQUIRED");
        RuleFor(x => x.Definition.Parameters.Count).LessThanOrEqualTo(50).When(x => x.Definition is not null)
            .WithErrorCode("TOO_MANY_PARAMETERS").WithMessage("An endpoint can map at most 50 parameters.");
    }
}

public static class EndpointCodes
{
    public const string Pattern = "^[a-z][a-z0-9-]{1,49}$";

    public static bool TryNormalize(string? endpointCode, out string code)
    {
        code = (endpointCode ?? string.Empty).Trim().ToLowerInvariant();
        return System.Text.RegularExpressions.Regex.IsMatch(code, Pattern);
    }
}
