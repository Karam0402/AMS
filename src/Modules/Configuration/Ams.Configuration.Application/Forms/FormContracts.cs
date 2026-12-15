using Ams.Configuration.Domain.Forms;
using FluentValidation;

namespace Ams.Configuration.Application.Forms;

public sealed record CreateFormRequest(string Code, string Name, string? Description, string? Module, FormDefinition? Definition);

public sealed record SaveDraftRequest(string Name, string? Description, string? Module, FormDefinition Definition, string? RowVersion);

public sealed record PublishFormRequest(string? RowVersion);

internal static class FormRules
{
    public const string FormCodePattern = "^[A-Z][A-Z0-9_]{1,29}$";
    public const string ModulePattern = "^[A-Za-z][A-Za-z0-9_]{0,49}$";
}

public sealed class CreateFormRequestValidator : AbstractValidator<CreateFormRequest>
{
    public CreateFormRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Matches(FormRules.FormCodePattern).WithErrorCode("INVALID_FORM_CODE")
            .WithMessage("Form code: 2 to 30 upper-case letters, digits or underscores, starting with a letter (for example LAPTOP).");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_FORM_NAME");
        RuleFor(x => x.Description).MaximumLength(1000).WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.Module).Matches(FormRules.ModulePattern).When(x => x.Module is not null).WithErrorCode("INVALID_MODULE");
    }
}

public sealed class SaveDraftRequestValidator : AbstractValidator<SaveDraftRequest>
{
    public SaveDraftRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithErrorCode("INVALID_FORM_NAME");
        RuleFor(x => x.Description).MaximumLength(1000).WithErrorCode("INVALID_DESCRIPTION");
        RuleFor(x => x.Module).Matches(FormRules.ModulePattern).When(x => x.Module is not null).WithErrorCode("INVALID_MODULE");
        RuleFor(x => x.Definition).NotNull().WithErrorCode("DEFINITION_REQUIRED");
        RuleFor(x => x.Definition.Fields.Count).LessThanOrEqualTo(FormDefinitionValidator.MaxFields).When(x => x.Definition is not null)
            .WithErrorCode("TOO_MANY_FIELDS").WithMessage($"A form can have at most {FormDefinitionValidator.MaxFields} fields.");
        RuleFor(x => x.Definition.Sections.Count).LessThanOrEqualTo(FormDefinitionValidator.MaxSections).When(x => x.Definition is not null)
            .WithErrorCode("TOO_MANY_SECTIONS").WithMessage($"A form can have at most {FormDefinitionValidator.MaxSections} sections.");
    }
}
