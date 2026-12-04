using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class CatalogUsedByRequestValidator : PagedRequestValidator<CatalogUsedByRequest>
{
    public CatalogUsedByRequestValidator() : base(CatalogUsedByRequest.SortableFields)
    {
    }
}
