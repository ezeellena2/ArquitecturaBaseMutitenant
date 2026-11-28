using ArquitecturaBaseMultitenant.Application.Configuration.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Validation.Auth;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Auth;

/// <summary>
/// Comprueba correo, código y aceptación de términos en los pasos del registro. Protege los nombres de
/// campo de los errores que consume el formulario.
/// </summary>
public sealed class SignupValidationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string ValidEmail = " ana@EXAMPLE.com ";

    [Fact]
    public async Task Both_steps_require_the_terms_checkbox_and_bind_the_error_to_acceptedTerms()
    {
        var request = new SignupRequestValidator();
        var verify = new VerifySignupRequestValidator(Options.Create(new LoginCodeOptions()));

        var first = await request.ValidateAsync(new SignupRequest(ValidEmail, false), Ct);
        var second = await verify.ValidateAsync(new VerifySignupRequest(ValidEmail, "123456", false), Ct);

        Assert.Contains(first.Errors, error => error.PropertyName == "AcceptedTerms");
        Assert.Contains(second.Errors, error => error.PropertyName == "AcceptedTerms");
    }

    [Fact]
    public async Task Invalid_email_and_missing_terms_are_reported_together()
    {
        var validator = new SignupRequestValidator();

        var invalid = await validator.ValidateAsync(new SignupRequest("no-es-correo", false), Ct);

        Assert.Contains(invalid.Errors, error => error.PropertyName == "Email" && error.ErrorMessage == ValidationTexts.EmailInvalid);
        Assert.Contains(invalid.Errors, error => error.PropertyName == "AcceptedTerms");
    }

    [Fact]
    public async Task Email_and_phone_together_report_on_both_fields()
    {
        var validator = new SignupRequestValidator();

        var invalid = await validator.ValidateAsync(
            new SignupRequest("ana@example.com", true, Phone: new("AR", "11 2345-6789"), Channel: "whatsapp"), Ct);

        Assert.Contains(invalid.Errors, error => error.PropertyName == "Email" && error.ErrorMessage == ValidationTexts.EmailOrPhone);
        Assert.Contains(invalid.Errors, error => error.PropertyName == "Phone" && error.ErrorMessage == ValidationTexts.EmailOrPhone);
    }

    [Fact]
    public async Task Verification_requires_email_and_six_digit_code_without_a_name_field()
    {
        var validator = new VerifySignupRequestValidator(Options.Create(new LoginCodeOptions()));

        Assert.True((await validator.ValidateAsync(
            new VerifySignupRequest(ValidEmail, "123456", true), Ct)).IsValid);
        var invalid = await validator.ValidateAsync(new VerifySignupRequest(null, "12ab", true), Ct);

        Assert.Contains(invalid.Errors, error => error.PropertyName == "Email");
        Assert.Contains(invalid.Errors, error => error.PropertyName == "Code");
        Assert.DoesNotContain(typeof(SignupRequest).GetProperties(),
            property => property.Name.Contains("Name", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Business_organization_signup_requires_names_slug_and_terms()
    {
        var validator = new BusinessSignupRequestValidator();

        Assert.True((await validator.ValidateAsync(new BusinessSignupRequest("Acme", "acme",
            "Acme Argentina", null, true), Ct)).IsValid);
        var invalid = await validator.ValidateAsync(new BusinessSignupRequest(" ", "", "", null, false), Ct);

        Assert.Contains(invalid.Errors, error => error.PropertyName == "OrganizationName");
        Assert.Contains(invalid.Errors, error => error.PropertyName == "Slug");
        Assert.Contains(invalid.Errors, error => error.PropertyName == "FirstCompanyName");
        Assert.Contains(invalid.Errors, error => error.PropertyName == "AcceptedTerms");
        var invalidTaxId = await validator.ValidateAsync(new BusinessSignupRequest("Acme", "acme",
            "Acme Argentina", new BusinessSignupTaxId("", ""), true), Ct);
        Assert.Contains(invalidTaxId.Errors, error => error.PropertyName == "TaxId.Type");
        Assert.Contains(invalidTaxId.Errors, error => error.PropertyName == "TaxId.Number");
    }
}
