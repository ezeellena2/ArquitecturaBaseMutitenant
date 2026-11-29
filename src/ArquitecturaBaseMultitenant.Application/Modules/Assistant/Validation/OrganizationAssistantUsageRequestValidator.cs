using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;

internal sealed class OrganizationAssistantUsageRequestValidator : AbstractValidator<OrganizationAssistantUsageRequest>
{
    public OrganizationAssistantUsageRequestValidator()
    {
        this.UsageMonth(request => request.Month);
        RuleFor(request => request.GroupBy).Must(value => value is null || Enum.IsDefined(value.Value)).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.SelectionInvalid"));
        this.UsagePage(request => request.Page, request => request.PageSize);
    }
}
