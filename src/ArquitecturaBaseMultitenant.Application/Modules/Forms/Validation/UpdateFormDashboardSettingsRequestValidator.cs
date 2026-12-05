using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>
/// Los ajustes del tablero llegan enteros (E15, B9): el <c>PUT</c> reemplaza todo, así que las dos listas van, aunque sea vacías.
/// Las claves y las métricas (hasta 100 entre las dos, <c>count</c> o <c>sum:&lt;fieldId&gt;</c>) las decide
/// <c>FormDashboardSettings</c>, con <c>Forms.Dashboard.SettingsInvalid</c>.
/// </summary>
internal sealed class UpdateFormDashboardSettingsRequestValidator : AbstractValidator<UpdateFormDashboardSettingsRequest>
{
    public UpdateFormDashboardSettingsRequestValidator()
    {
        RuleFor(request => request.HiddenCards).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.CountBy).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}
