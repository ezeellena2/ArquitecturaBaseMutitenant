using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Platform;

/// <summary>La serie siempre va de la vigencia más nueva a la más vieja: no se ordena ni se busca.</summary>
internal sealed class ListModulePricesRequestValidator() : PagedRequestValidator<ListModulePricesRequest>([]);

/// <summary>Que estén los datos. Los rangos, la moneda y la fecha mínima los decide la publicación con lo guardado.</summary>
internal sealed class PublishModulePriceRequestValidator : AbstractValidator<PublishModulePriceRequest>
{
    public PublishModulePriceRequestValidator()
    {
        RuleFor(request => request.Amount).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.StartsOn).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Limits).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleForEach(request => request.Limits).Must(limit => limit is { Key.Length: > 0, Value: not null })
            .WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Reason).Required().Description();
    }
}

/// <summary>La excepción viaja con su valor, la versión vista y un motivo. El rango lo decide el guardado con el máximo vigente.</summary>
internal sealed class SetModuleLimitRequestValidator : AbstractValidator<SetModuleLimitRequest>
{
    public SetModuleLimitRequestValidator()
    {
        RuleFor(request => request.Value).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Reason).Required().Description();
    }
}

/// <summary>Quitar una excepción también exige la versión vista y un motivo, que queda en la auditoría.</summary>
internal sealed class RemoveModuleLimitRequestValidator : AbstractValidator<RemoveModuleLimitRequest>
{
    public RemoveModuleLimitRequestValidator()
    {
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Reason).Required().Description();
    }
}
