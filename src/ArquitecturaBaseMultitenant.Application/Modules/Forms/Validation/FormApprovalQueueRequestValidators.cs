using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class FormApprovalPageRequestValidator() : PagedRequestValidator<FormApprovalPageRequest>([]);

internal sealed class FormApprovalContinuationRequestValidator : AbstractValidator<FormApprovalContinuationRequest>
{
    public FormApprovalContinuationRequestValidator()
    {
        RuleFor(request => request.Direction).Must(direction => direction is "next" or "previous")
            .WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Limit).InclusiveBetween(1, FormApprovalContinuationRequest.MaxLimit)
            .WithMessage(_ => ValidationTexts.NumberRange);
    }
}
