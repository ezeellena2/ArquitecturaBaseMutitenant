using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.OrganizationSettings;

/// <summary>La promesa revisada va completa. Que siga siendo la misma lo comprueba el guardado.</summary>
internal sealed class StartModuleTrialRequestValidator : AbstractValidator<StartModuleTrialRequest>
{
    public StartModuleTrialRequestValidator()
    {
        RuleFor(request => request.Days).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.TimeZoneId).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.EndsOn).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}
