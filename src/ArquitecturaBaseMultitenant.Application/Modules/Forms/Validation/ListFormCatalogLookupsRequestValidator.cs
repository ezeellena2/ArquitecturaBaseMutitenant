using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>Las listas de las fuentes ordenan solo por nombre.</summary>
internal sealed class ListFormCatalogLookupsRequestValidator : PagedRequestValidator<ListFormCatalogLookupsRequest>
{
    public ListFormCatalogLookupsRequestValidator() : base(ListFormCatalogLookupsRequest.SortableFields)
    {
        RuleFor(request => request.Ids).Must(ids => ids is null || ids.Count <= FormCatalogLimits.MaxItemIds)
            .WithMessage(_ => FormCatalogInputRules.TooMany);
        RuleForEach(request => request.Ids).NotEqual(Guid.Empty).WithMessage(_ => ValidationTexts.FilterInvalid)
            .When(request => request.Ids is not { Count: > FormCatalogLimits.MaxItemIds });
    }
}
