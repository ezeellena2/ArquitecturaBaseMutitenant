using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class FormEntryOptionsRequestValidator : PagedRequestValidator<FormEntryOptionsRequest>
{
    public FormEntryOptionsRequestValidator() : base([], [.. PagedRequest.AllowedPageSizes, FormEntryOptionsRequest.SummarySize])
    {
        RuleFor(request => request.PageSize).Must((request, size) => size == FormEntryOptionsRequest.Size
            || (size == FormEntryOptionsRequest.SummarySize && request.Page == PagedRequest.DefaultPage
                && string.IsNullOrWhiteSpace(request.Search) && request.DependsOn is not null))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.DependsOn).NotEqual(Guid.Empty).WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}
