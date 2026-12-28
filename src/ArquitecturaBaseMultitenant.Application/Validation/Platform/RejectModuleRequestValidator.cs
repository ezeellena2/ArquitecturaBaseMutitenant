using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Platform;

/// <summary>El rechazo tiene un único motivo, el que recibe la organización.</summary>
internal sealed class RejectModuleRequestValidator : AbstractValidator<RejectModuleRequest>
{
    public RejectModuleRequestValidator()
    {
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.PublicReason).Required().Description();
    }
}
