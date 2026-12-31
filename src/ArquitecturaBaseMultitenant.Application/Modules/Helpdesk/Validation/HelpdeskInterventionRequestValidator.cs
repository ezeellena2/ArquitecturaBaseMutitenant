using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;

/// <summary>La elección requiere clave explícita. Reanudar no acepta una clave propuesta por el navegador.</summary>
internal sealed class HelpdeskInterventionRequestValidator : AbstractValidator<HelpdeskInterventionRequest>
{
    public HelpdeskInterventionRequestValidator()
    {
        RuleFor(row => row.Reason).Required().Description();
        RuleFor(row => row.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(row => row.Action).Required();
        When(row => row.Action == "Link", () => RuleFor(row => row.Key).Required());
    }
}
