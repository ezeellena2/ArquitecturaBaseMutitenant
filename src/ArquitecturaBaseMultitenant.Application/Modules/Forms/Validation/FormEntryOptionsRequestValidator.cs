using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class FormEntryOptionsRequestValidator : PagedRequestValidator<FormEntryOptionsRequest>
{
    public FormEntryOptionsRequestValidator() : base([])
    {
        RuleFor(request => request.PageSize).Equal(FormEntryOptionsRequest.Size).WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.DependsOn).NotEqual(Guid.Empty).WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}
