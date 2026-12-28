using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Platform;

/// <summary>El número que identifica una corrida es una secuencia positiva de la base.</summary>
internal sealed class ListScheduledJobRunsRequestValidator : CursorRequestValidator<ListScheduledJobRunsRequest>
{
    public ListScheduledJobRunsRequestValidator()
    {
        RuleFor(request => request.Number).GreaterThan(0L).WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}
