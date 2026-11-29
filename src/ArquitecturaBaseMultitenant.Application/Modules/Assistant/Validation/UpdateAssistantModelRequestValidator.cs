using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;

internal sealed class UpdateAssistantModelRequestValidator : AbstractValidator<UpdateAssistantModelRequest>
{
    public UpdateAssistantModelRequestValidator()
    {
        this.ModelFields(request => request.Name, request => request.Provider, request => request.ProviderModelId,
            request => request.InputPricePerMillion, request => request.OutputPricePerMillion, request => request.Technical, request => request.IsActive);
        RuleFor(request => request.Version).NotNull().WithMessage(_ => AssistantTexts.Get("Assistant.Validation.VersionRequired"));
    }
}
