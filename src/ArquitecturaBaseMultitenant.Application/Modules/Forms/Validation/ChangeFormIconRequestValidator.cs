using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>Admite quitar la marca y comprueba ambos valores antes de tomar bloqueos.</summary>
internal sealed class ChangeFormIconRequestValidator : AbstractValidator<ChangeFormIconRequest>
{
    public ChangeFormIconRequestValidator()
    {
        RuleFor(request => request.Icon).Must(icon => icon is null || FormIcon.IsValid(icon))
            .WithMessage(_ => FormsTexts.Get(FormIconErrors.InvalidCode));
        RuleFor(request => request.ExpectedIcon).Must(icon => icon is null || FormIcon.IsValid(icon))
            .WithMessage(_ => FormsTexts.Get(FormIconErrors.InvalidCode));
    }
}
