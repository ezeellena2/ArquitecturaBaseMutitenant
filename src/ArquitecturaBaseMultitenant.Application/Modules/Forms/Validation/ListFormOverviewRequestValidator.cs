using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class ListFormOverviewRequestValidator : PagedRequestValidator<ListFormOverviewRequest>
{
    public ListFormOverviewRequestValidator() : base(ListFormOverviewRequest.SortableFields)
    {
    }
}
