using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>
/// Copiar (E17): el nombre como en el alta y el prefijo presente; su formato lo comprueba el servicio, con
/// <c>Forms.Definition.PrefixInvalid</c>, como al crear.
/// </summary>
internal sealed class CopyFormRequestValidator : AbstractValidator<CopyFormRequest>
{
    public CopyFormRequestValidator()
    {
        RuleFor(request => request.Name).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .MaximumLength(FormsTextLimits.FormName).WithMessage(_ => ValidationTexts.MaxLength);
        RuleFor(request => request.Prefix).NotEmpty().WithMessage(_ => ValidationTexts.Required);
    }
}
