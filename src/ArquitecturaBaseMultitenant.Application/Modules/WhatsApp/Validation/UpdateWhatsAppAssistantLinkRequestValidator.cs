using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Validation;

/// <summary>Exige decir qué se decide y el aviso leído solo al permitir: cortar no pide nada más.</summary>
internal sealed class UpdateWhatsAppAssistantLinkRequestValidator : AbstractValidator<UpdateWhatsAppAssistantLinkRequest>
{
    public UpdateWhatsAppAssistantLinkRequestValidator()
    {
        RuleFor(request => request.Allowed).NotNull().WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));
        RuleFor(request => request.NoticeVersion).NotEmpty().When(request => request.Allowed == true)
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));
        RuleFor(request => request.NoticeVersion).MaximumLength(TextLimits.ShortName).WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.TooLong"));
    }
}
