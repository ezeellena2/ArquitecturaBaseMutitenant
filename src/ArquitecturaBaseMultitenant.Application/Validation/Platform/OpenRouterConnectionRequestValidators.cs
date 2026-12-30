using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Settings;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Platform;

/// <summary>La clave ausente pide comprobar la vigente. Un valor vacío nunca significa reutilizarla.</summary>
internal sealed class TestOpenRouterConnectionRequestValidator : AbstractValidator<TestOpenRouterConnectionRequest>
{
    public TestOpenRouterConnectionRequestValidator()
    {
        RuleFor(test => test.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(test => test.ApiKey).MaxLength(PlatformOpenRouterConnection.MaxKeyLength);
    }
}

/// <summary>La confirmación acepta la referencia a la prueba, la versión y el motivo.</summary>
internal sealed class SaveOpenRouterConnectionRequestValidator : AbstractValidator<SaveOpenRouterConnectionRequest>
{
    public SaveOpenRouterConnectionRequestValidator()
    {
        RuleFor(save => save.TestId).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        RuleFor(save => save.Reason).Required().Description();
        RuleFor(save => save.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}
