using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class UseFormTemplateRequestValidator : AbstractValidator<UseFormTemplateRequest>
{
    public UseFormTemplateRequestValidator()
    {
        RuleFor(request => request.Name).NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .MaximumLength(FormsTextLimits.FormName).WithMessage(_ => ValidationTexts.MaxLength);
    }
}
