using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Validation;

internal sealed class ListIntegrationFeedbackRequestValidator() : PagedRequestValidator<ListIntegrationFeedbackRequest>([]);

internal sealed class SubmitIntegrationFeedbackRequestValidator : AbstractValidator<SubmitIntegrationFeedbackRequest>
{
    public SubmitIntegrationFeedbackRequestValidator()
    {
        RuleFor(request => request.Kind).NotNull().WithMessage(_ => ValidationTexts.Required)
            .IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Detail).Required().MaxLength(TextLimits.Description);
        RuleFor(request => request.Tool).MaxLength(IntegrationFeedback.ToolMaxLength)
            .Must(tool => tool is null || tool.All(character => char.IsAsciiLetterLower(character)
                || char.IsAsciiDigit(character) || character == '_')).WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.TraceId).MaxLength(IntegrationFeedback.TraceMaxLength);
    }
}
