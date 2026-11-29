using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Identity;

/// <summary>Exige el método de correo y un código numérico antes de completar su verificación.</summary>
internal sealed class VerifyLoginMethodRequestValidator : AbstractValidator<VerifyLoginMethodRequest>
{
    public VerifyLoginMethodRequestValidator()
    {
        RuleFor(request => request.MethodId).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Code).LoginCode(6);
    }
}
