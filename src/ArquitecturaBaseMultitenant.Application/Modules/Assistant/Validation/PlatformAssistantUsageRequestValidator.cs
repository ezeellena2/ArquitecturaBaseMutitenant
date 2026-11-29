using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;

internal sealed class PlatformAssistantUsageRequestValidator : AbstractValidator<PlatformAssistantUsageRequest>
{
    public PlatformAssistantUsageRequestValidator()
    {
        this.UsageMonth(request => request.Month);
        this.UsagePage(request => request.Page, request => request.PageSize);
    }
}
