using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class CreateFormPublicationRequestValidator : AbstractValidator<CreateFormPublicationRequest>
{
    public CreateFormPublicationRequestValidator()
    {
        RuleFor(request => request.ContentHash).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .Must(hash => hash is null || hash.Length <= FormsTextLimits.ContentHash).WithMessage(_ => ValidationTexts.MaxLength);
    }
}

internal sealed class ResolveFormPublicationRequestValidator : AbstractValidator<ResolveFormPublicationRequest>
{
    public ResolveFormPublicationRequestValidator()
    {
        RuleFor(request => request.Outcome).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .IsInEnum().WithMessage(_ => ValidationTexts.Required);
    }
}
