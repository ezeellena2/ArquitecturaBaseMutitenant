using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class UpdateFormSettingsRequestValidator : AbstractValidator<UpdateFormSettingsRequest>
{
    public UpdateFormSettingsRequestValidator()
    {
        RuleFor(request => request.MaxFileMiB).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .InclusiveBetween(FormFileLimits.MinFileMiB, FormFileLimits.MaxFileMiB).WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}
