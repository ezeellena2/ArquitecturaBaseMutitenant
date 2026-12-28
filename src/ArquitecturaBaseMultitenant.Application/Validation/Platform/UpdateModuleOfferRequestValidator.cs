using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Platform;

/// <summary>La oferta exige una decisión explícita, la versión vista y un motivo interno.</summary>
internal sealed class UpdateModuleOfferRequestValidator : AbstractValidator<UpdateModuleOfferRequest>
{
    public UpdateModuleOfferRequestValidator()
    {
        RuleFor(request => request.Offered).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Reason).Required().Description();
    }
}
