using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Configuration.Auth;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Validation.Auth;

internal sealed class PreviewAccountRecoveryRequestValidator : AbstractValidator<PreviewAccountRecoveryRequest>
{
    public PreviewAccountRecoveryRequestValidator() =>
        this.ContactEmailOrPhone(request => request.PreviousEmail, request => request.PreviousPhone,
            request => request.PreviousPhone is not null);
}

/// <summary>Exige un destino nuevo y un nonce con forma de token antes de emitir el código de recuperación.</summary>
internal sealed class RequestRecoveryCodeRequestValidator : AbstractValidator<RequestRecoveryCodeRequest>
{
    public RequestRecoveryCodeRequestValidator()
    {
        this.ContactEmailOrPhone(request => request.Email, request => request.Phone, request => request.Phone is not null);
        RuleFor(request => request.Nonce).RecoveryNonce();
    }
}

/// <summary>Exige destino, nonce y un código de la longitud configurada antes de verificarlo.</summary>
internal sealed class VerifyRecoveryCodeRequestValidator : AbstractValidator<VerifyRecoveryCodeRequest>
{
    public VerifyRecoveryCodeRequestValidator(IOptions<LoginCodeOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var length = options.Value.Length;

        this.ContactEmailOrPhone(request => request.Email, request => request.Phone, request => request.Phone is not null);
        RuleFor(request => request.Nonce).RecoveryNonce();
        RuleFor(request => request.Code)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .Must(code => code!.Length == length && code.All(char.IsAsciiDigit))
            .WithMessage(_ => ValidationTexts.LoginCodeFormat);
    }
}

/// <summary>Exige un solo método de antes, distinto del nuevo; el teléfono lo interpreta el servicio.</summary>
internal sealed class SubmitAccountRecoveryRequestValidator : AbstractValidator<SubmitAccountRecoveryRequest>
{
    public SubmitAccountRecoveryRequestValidator()
    {
        this.ContactEmailOrPhone(request => request.Email, request => request.Phone, request => request.Phone is not null);
        RuleFor(request => request.Nonce).RecoveryNonce();
        this.ContactEmailOrPhone(request => request.PreviousEmail, request => request.PreviousPhone,
            request => request.PreviousPhone is not null);
        RuleFor(request => request.PreviousEmail)
            .Must((request, previous) => !SameNormalizedEmail(previous, request.Email))
            .When(request => request.Phone is null && request.PreviousPhone is null)
            .WithMessage(_ => ValidationTexts.RecoveryMethodRepeated);
    }

    private static bool SameNormalizedEmail(string? left, string? right) =>
        Email.Create(left) is { IsSuccess: true } a
        && Email.Create(right) is { IsSuccess: true } b
        && a.Value == b.Value;
}

internal static class RecoveryNonceRules
{
    public static IRuleBuilderOptions<T, string?> RecoveryNonce<T>(this IRuleBuilderInitial<T, string?> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .Must(ISecureTokenGenerator.HasTokenFormat).WithMessage(_ => ValidationTexts.NonceFormat);
}
