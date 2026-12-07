using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class ListFormOverviewRequestValidator : PagedRequestValidator<ListFormOverviewRequest>
{
    public ListFormOverviewRequestValidator() : base(ListFormOverviewRequest.SortableFields)
    {
        RuleFor(request => request.Status).IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}
