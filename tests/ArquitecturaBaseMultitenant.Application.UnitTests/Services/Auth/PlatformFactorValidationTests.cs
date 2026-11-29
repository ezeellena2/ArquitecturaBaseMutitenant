using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Validation.Auth;
using FluentValidation.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Auth;

/// <summary>El segundo factor vale igual al entrar a Plataforma y al confirmar que sos vos, en los campos method y code.</summary>
public sealed class PlatformFactorValidationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_method_and_code_both_fields_are_required()
    {
        string[] expected = [$"Code: {ValidationTexts.Required}", $"Method: {ValidationTexts.Required}"];

        Assert.All(await BothAsync(null, null), errors => Assert.Equal(expected, errors));
    }

    [Fact]
    public async Task Each_method_judges_the_format_of_its_own_code()
    {
        Assert.All(await BothAsync(TwoFactorMethod.Authenticator, "12ab56"),
            errors => Assert.Equal([$"Code: {ValidationTexts.TwoFactorCodeFormat}"], errors));
        Assert.All(await BothAsync(TwoFactorMethod.RecoveryCode, "no"),
            errors => Assert.Equal([$"Code: {ValidationTexts.RecoveryCodeFormat}"], errors));
        Assert.All(await BothAsync(TwoFactorMethod.Authenticator, "123456"), Assert.Empty);
    }

    /// <summary>Los errores del ingreso y los de «Confirmá que sos vos» para el mismo método y código.</summary>
    private static async Task<string[][]> BothAsync(TwoFactorMethod? method, string? code) =>
    [
        Errors(await new VerifyPlatformFactorRequestValidator().ValidateAsync(new VerifyPlatformFactorRequest(method, code), Ct)),
        Errors(await new PlatformReauthenticationRequestValidator().ValidateAsync(
            new PlatformReauthenticationRequest(method, code), Ct)),
    ];

    private static string[] Errors(ValidationResult result) =>
        [.. result.Errors.Select(error => $"{error.PropertyName}: {error.ErrorMessage}").Order(StringComparer.Ordinal)];
}
