using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Platform;

/// <summary>La lista y sus conteos aceptan los mismos filtros y el mismo orden.</summary>
internal sealed class ListModuleRequestsRequestValidator : PagedRequestValidator<ListModuleRequestsRequest>
{
    public ListModuleRequestsRequestValidator() : base(ListModuleRequestsRequest.SortableFields) =>
        RuleFor(r => r.Status).IsInEnum().When(r => r.Status is not null).WithMessage(_ => ValidationTexts.FilterInvalid);
}
