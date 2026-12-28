using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Features;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Platform;

/// <summary>El último día debe tener un día siguiente para obtener el fin exclusivo en la zona de la organización.</summary>
internal sealed class ApproveModuleRequestValidator : AbstractValidator<ApproveModuleRequest>
{
    public ApproveModuleRequestValidator()
    {
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Reason).Required().Description();
        RuleFor(request => request.ExpiresOn).Must(date => date is null || date < DateOnly.MaxValue)
            .WithMessage(_ => ErrorTexts.Get(TenantFeatureErrors.InvalidExpiryCode));
    }
}
