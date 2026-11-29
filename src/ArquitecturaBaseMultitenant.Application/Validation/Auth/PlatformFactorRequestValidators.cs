using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Auth;

/// <summary>
/// Método y formato del código del segundo factor (E9), antes de abrir la transacción: un formato inválido responde
/// Validation.Failed y no consume un intento. Sin método válido el error va en method y el código no se juzga.
/// </summary>
internal sealed class VerifyPlatformFactorRequestValidator : AbstractValidator<VerifyPlatformFactorRequest>
{
    public VerifyPlatformFactorRequestValidator()
    {
        this.PlatformFactorCode(request => request.Method, request => request.Code);
    }
}

/// <summary>«Guardé los códigos»: sólo vale true.</summary>
internal sealed class CompletePlatformFactorRequestValidator : AbstractValidator<CompletePlatformFactorRequest>
{
    public CompletePlatformFactorRequestValidator()
    {
        RuleFor(request => request.SavedRecoveryCodes)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .Equal(true).WithMessage(_ => ValidationTexts.RecoveryCodesSaved);
    }
}

/// <summary>«Confirmá que sos vos»: las mismas reglas de método y formato que el ingreso.</summary>
internal sealed class PlatformReauthenticationRequestValidator : AbstractValidator<PlatformReauthenticationRequest>
{
    public PlatformReauthenticationRequestValidator()
    {
        this.PlatformFactorCode(request => request.Method, request => request.Code);
    }
}

/// <summary>
/// El método y el código del segundo factor, iguales al entrar y al confirmar que sos vos. Recibe <c>Expression</c>, por
/// eso es <c>internal</c> (<c>ApplicationPublicApiTests</c>), como <c>ValidationRules.ContactEmailOrPhone</c>.
/// </summary>
internal static class PlatformFactorCodeRules
{
    internal static void PlatformFactorCode<T>(this AbstractValidator<T> validator,
        Expression<Func<T, TwoFactorMethod?>> method, Expression<Func<T, string?>> code)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(code);

        var readMethod = method.Compile();
        var readCode = code.Compile();
        validator.RuleFor(method).NotNull().WithMessage(_ => ValidationTexts.Required);
        validator.RuleFor(code).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        validator.RuleFor(code).Must(TwoFactorCodeFormat.IsAuthenticatorCode)
            .WithMessage(_ => ValidationTexts.TwoFactorCodeFormat)
            .When(request => readMethod(request) == TwoFactorMethod.Authenticator && !string.IsNullOrEmpty(readCode(request)));
        validator.RuleFor(code).Must(value => TwoFactorCodeFormat.NormalizeRecoveryCode(value) is not null)
            .WithMessage(_ => ValidationTexts.RecoveryCodeFormat)
            .When(request => readMethod(request) == TwoFactorMethod.RecoveryCode && !string.IsNullOrEmpty(readCode(request)));
    }
}
