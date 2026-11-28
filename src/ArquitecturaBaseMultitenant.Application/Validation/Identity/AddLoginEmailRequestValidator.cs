using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Identity;

/// <summary>Exige un correo válido antes de iniciar el alta de otro método de ingreso.</summary>
internal sealed class AddLoginEmailRequestValidator : AbstractValidator<AddLoginEmailRequest>
{
    public AddLoginEmailRequestValidator() =>
        RuleFor(request => request.Email).ValidEmail();
}
