using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Configuration.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Validation.Auth;

/// <summary>Exige correo o teléfono, código numérico con longitud configurada y aceptación de términos para confirmar el registro.</summary>
internal sealed class VerifySignupRequestValidator : AbstractValidator<VerifySignupRequest>
{
    public VerifySignupRequestValidator(IOptions<LoginCodeOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var length = options.Value.Length;

        this.ContactEmailOrPhone(request => request.Email, request => request.Phone, request => request.Phone is not null);
        RuleFor(request => request.Code)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .Must(code => code!.Length == length && code.All(char.IsAsciiDigit))
            .WithMessage(_ => ValidationTexts.LoginCodeFormat);
        RuleFor(request => request.AcceptedTerms).Equal(true).WithMessage(_ => ValidationTexts.Required);
    }
}
