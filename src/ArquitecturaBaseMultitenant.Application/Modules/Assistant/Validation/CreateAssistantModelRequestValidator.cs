using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;

internal sealed class CreateAssistantModelRequestValidator : AbstractValidator<CreateAssistantModelRequest>
{
    public CreateAssistantModelRequestValidator()
    {
        this.ModelFields(request => request.Name, request => request.Provider, request => request.ProviderModelId,
            request => request.InputPricePerMillion, request => request.OutputPricePerMillion, request => request.Technical, request => request.IsActive);
    }
}
