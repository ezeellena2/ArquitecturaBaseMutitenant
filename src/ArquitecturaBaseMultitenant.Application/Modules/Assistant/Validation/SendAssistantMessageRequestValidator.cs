using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using FluentValidation;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;

/// <summary>Comprueba la versión del chat y las combinaciones permitidas de texto, audio y elección de empresa.</summary>
internal sealed class SendAssistantMessageRequestValidator : AbstractValidator<SendAssistantMessageRequest>
{
    public SendAssistantMessageRequestValidator()
    {
        RuleFor(request => request.AudioRequestId).NotEqual(Guid.Empty).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.IdsInvalid"));
        RuleFor(request => request.Text).NotEmpty().When(request => request.AudioRequestId is null && request.Choice is null).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.TextRequired"));
        RuleFor(request => request.Text).MaximumLength(TextLimits.AssistantMessage).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.TextTooLong"));
        RuleFor(request => request.AttachmentIds).Must(values => values is not null && values.All(value => value != Guid.Empty) && values.Distinct().Count() == values.Count).WithMessage(_ => AssistantTexts.Get("Assistant.Validation.IdsInvalid"));
        RuleFor(request => request.Choice).Must((request, choice) => choice is null ||
            (choice.MessageId != Guid.Empty && choice.ChoiceId != Guid.Empty && request.AudioRequestId is null &&
                request.AuthoringKind is null && request.Context is null && request.AttachmentIds is { Count: 0 }))
            .WithMessage(_ => AssistantTexts.Get("Assistant.Validation.IdsInvalid"));
        RuleFor(request => request.ConversationVersion).NotNull().WithMessage(_ => AssistantTexts.Get("Assistant.Validation.VersionRequired"));
    }
}
