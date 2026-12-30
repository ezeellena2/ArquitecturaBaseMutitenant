using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Settings;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Platform;

/// <summary>El alta requiere los tres datos. La conexión vigente se prueba sin enviar de vuelta las credenciales.</summary>
internal sealed class TestJiraConnectionRequestValidator : AbstractValidator<TestJiraConnectionRequest>
{
    public TestJiraConnectionRequestValidator()
    {
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Site).MaxLength(PlatformJiraConnection.MaxSiteLength);
        RuleFor(request => request.Email).OptionalValidEmail();
        RuleFor(request => request.ApiKey).MaxLength(PlatformJiraConnection.MaxKeyLength);
    }
}

/// <summary>Para confirmar se exige el motivo y el identificador de la prueba, nunca la clave.</summary>
internal sealed class SaveJiraConnectionRequestValidator : AbstractValidator<SaveJiraConnectionRequest>
{
    public SaveJiraConnectionRequestValidator()
    {
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.TestId).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Reason).Required().Description();
    }
}
