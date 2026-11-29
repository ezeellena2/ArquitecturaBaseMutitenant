using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Users;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Auth;

/// <summary>Exige un retorno de autorización seguro y, solo para altas con Google, aceptación de términos.</summary>
internal sealed class ExternalSignInRequestValidator : AbstractValidator<ExternalSignInRequest>
{
    public ExternalSignInRequestValidator()
    {
        RuleFor(request => request.ReturnUrl)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .Must((request, value) => request.IsSignup
                ? ReturnUrls.TryReadAccessSelection(value, out var selection) && selection.Access != Access.Platform
                : ReturnUrls.IsLoginReturn(value))
            .WithMessage(_ => ValidationTexts.ReturnUrlInvalid);
        RuleFor(request => request.AcceptedTerms)
            .Equal(true).When(request => request.IsSignup).WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.RequestedAccess)
            .Must(value => value is Access.Consumer or Access.Business)
            .WithMessage(_ => ValidationTexts.Required);
    }
}
