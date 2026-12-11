using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class ListFormEntriesRequestValidator : PagedRequestValidator<ListFormEntriesRequest>
{
    public ListFormEntriesRequestValidator() : base(ListFormEntriesRequest.SortableFields)
    {
        RuleFor(request => request.Status).Must(value => value is null or ListFormEntriesRequest.Active or ListFormEntriesRequest.Deactivated)
            .WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}
