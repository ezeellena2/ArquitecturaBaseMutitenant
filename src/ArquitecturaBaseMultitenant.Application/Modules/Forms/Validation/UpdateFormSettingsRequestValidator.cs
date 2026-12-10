using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class UpdateFormSettingsRequestValidator : AbstractValidator<UpdateFormSettingsRequest>
{
    public UpdateFormSettingsRequestValidator()
    {
        RuleFor(request => request.MaxFileMiB).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}
