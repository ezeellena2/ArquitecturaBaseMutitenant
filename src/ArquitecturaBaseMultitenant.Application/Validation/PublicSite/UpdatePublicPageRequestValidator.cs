using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.PublicSite;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.PublicSite;

/// <summary>Valida los datos de la página, cada uno con su mensaje.</summary>
internal sealed class UpdatePublicPageRequestValidator : AbstractValidator<UpdatePublicPageRequest>
{
    public UpdatePublicPageRequestValidator()
    {
        RuleFor(request => request.Slug).MaxLength(TenantSlug.MaxLength).Must(value => TenantSlug.Create(value).IsSuccess)
            .WithMessage(_ => ValidationTexts.SlugInvalid);
        RuleFor(request => request.Name).OrganizationName();
        RuleFor(request => request.Description).Description();
        RuleFor(request => request.ContactEmail).OptionalValidEmail();
        RuleFor(request => request.ContactPhoneNumber).MaxLength(TextLimits.PhoneNumber);
        RuleFor(request => request.Address).MaxLength(TextLimits.Description);
        RuleFor(request => request.Website).Cascade(CascadeMode.Stop)
            .MaxLength(TextLimits.WebAddress)
            .Must(IsWebAddress).WithMessage(_ => ValidationTexts.WebsiteInvalid)
            .When(request => !string.IsNullOrWhiteSpace(request.Website));
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }

    private static bool IsWebAddress(string? value) => value is null ||
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
}

/// <summary>Publicar y retirar piden la versión que se está viendo, para no aplicar sobre una página que otro cambió.</summary>
internal sealed class SetPublicPagePublicationRequestValidator : AbstractValidator<SetPublicPagePublicationRequest>
{
    public SetPublicPagePublicationRequestValidator() =>
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
}
