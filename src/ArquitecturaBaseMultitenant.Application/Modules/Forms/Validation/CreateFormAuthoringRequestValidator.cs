using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class CreateFormAuthoringRequestValidator : AbstractValidator<CreateFormAuthoringRequest>
{
    public CreateFormAuthoringRequestValidator()
    {
        RuleFor(request => request.TurnId).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.ProposalId).NotEmpty().WithMessage(_ => ValidationTexts.Required);
    }
}
