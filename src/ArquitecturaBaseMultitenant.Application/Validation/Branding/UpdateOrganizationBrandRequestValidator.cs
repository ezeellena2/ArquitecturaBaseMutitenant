using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Branding;

/// <summary>El código que no se puede interpretar se marca en su campo. El contraste lo ajusta la paleta.</summary>
internal sealed class UpdateOrganizationBrandRequestValidator : AbstractValidator<UpdateOrganizationBrandRequest>
{
    public UpdateOrganizationBrandRequestValidator()
    {
        RuleFor(r => r.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(r => r.Font).Must(key => BrandFont.Create(key).IsSuccess)
            .WithMessage(_ => ErrorTexts.Get(BrandErrors.FontUnknownCode));
        RuleFor(r => r.Colors).NotNull().WithMessage(_ => ValidationTexts.Required);
        When(r => r.Colors is not null, () =>
        {
            Color(RuleFor(r => r.Colors!.Primary));
            Color(RuleFor(r => r.Colors!.Menu));
            Color(RuleFor(r => r.Colors!.MenuAccent));
            Color(RuleFor(r => r.Colors!.TopBar));
            Color(RuleFor(r => r.Colors!.Header));
            Color(RuleFor(r => r.Colors!.AlternateRow));
        });
    }

    private static void Color(IRuleBuilder<UpdateOrganizationBrandRequest, string?> rule) =>
        rule.Must(value => value is null || BrandColor.Create(value).IsSuccess)
            .WithMessage(_ => ErrorTexts.Get(BrandErrors.ColorInvalidCode));
}
