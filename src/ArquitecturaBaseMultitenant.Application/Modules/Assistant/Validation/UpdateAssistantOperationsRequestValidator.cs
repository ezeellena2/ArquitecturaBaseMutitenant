using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;

internal sealed class UpdateAssistantOperationsRequestValidator : AbstractValidator<UpdateAssistantOperationsRequest>
{
    public UpdateAssistantOperationsRequestValidator()
    {
        RuleFor(x => x.AuthoringModelId).NotEqual(Guid.Empty).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.IdsInvalid"));
        RuleFor(x => x.ChannelModelId).NotEqual(Guid.Empty).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.IdsInvalid"));
        RuleFor(x => x.DocumentModelId).NotEqual(Guid.Empty).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.IdsInvalid"));
        RuleFor(x => x.SpeechModel).NotEmpty().WithMessage(_ => AssistantTexts.Get("Assistant.Validation.Required"))
            .MaximumLength(TextLimits.Description).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(x => x.SpeechModel).Must(AssistantOperationPolicy.IsSpeechModelBilledByTokens).When(x => !string.IsNullOrEmpty(x.SpeechModel))
            .WithMessage(_ => AssistantTexts.Get("Assistant.Validation.SpeechModelUnsupported"));
        RuleFor(x => x.TurnTimeoutSeconds).InclusiveBetween(30, AssistantOperationPolicy.MaxTurnTimeoutSeconds).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(x => x.ProviderTimeoutSeconds).InclusiveBetween(5, AssistantOperationPolicy.MaxProviderTimeoutSeconds).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"))
            .LessThanOrEqualTo(x => x.TurnTimeoutSeconds).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(x => x.UploadConcurrencyLimit).InclusiveBetween(1, 32).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(x => x.UploadQueueLimit).InclusiveBetween(0, 128).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(x => x.UploadQueuePerOrganization).InclusiveBetween(1, 32).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"))
            .Must((x, value) => x.UploadQueueLimit == 0 || value <= x.UploadQueueLimit).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(x => x.UploadBodyTimeoutSeconds).InclusiveBetween(15, 300).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        RuleFor(x => x.Reason).NotEmpty().WithMessage(_ => AssistantTexts.Get("Assistant.Validation.Required"))
            .MaximumLength(TextLimits.Description).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.LimitsInvalid"));
        this.KeyAndVersion(x => x.SpeechKeyAction, x => x.SpeechApiKey, x => x.Version);
        RuleFor(x => x.SpeechApiKey).Must(AssistantOperationPolicy.IsSpeechKey).When(x => !string.IsNullOrWhiteSpace(x.SpeechApiKey))
            .WithMessage(_ => AssistantTexts.Get("Assistant.Validation.KeyInvalid"));
    }
}
