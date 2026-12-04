using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Validation;

internal sealed class SendWhatsAppFormRequestValidator : AbstractValidator<SendWhatsAppFormRequest>
{
    public SendWhatsAppFormRequestValidator()
    {
        RuleFor(request => request.DefinitionId)
            .NotEmpty()
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));

        RuleFor(request => request.VersionId)
            .NotEmpty()
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));

        RuleFor(request => request.Text)
            .Must(text => text is null || !string.IsNullOrWhiteSpace(text))
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));

        RuleFor(request => request.Text)
            .MaximumLength(WhatsAppTextLimits.FlowMessageBody)
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.TooLong"));
    }
}
