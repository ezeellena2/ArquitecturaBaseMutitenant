using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class FormApprovalDecisionRequestValidator : AbstractValidator<FormApprovalDecisionRequest>
{
    public FormApprovalDecisionRequestValidator()
    {
        RuleFor(request => request.Decision).NotNull().WithMessage(_ => ValidationTexts.Required)
            .IsInEnum().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Version).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Reason).MaxLength(FormApprovalTask.MaxReasonLength);
    }
}
