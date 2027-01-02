using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Validation;

/// <summary>Exige decir qué teléfono y qué se decide, y el aviso leído solo al permitir: cortar no pide nada más.</summary>
internal sealed class UpdateWhatsAppAssistantPhoneRequestValidator : AbstractValidator<UpdateWhatsAppAssistantPhoneRequest>
{
    public UpdateWhatsAppAssistantPhoneRequestValidator()
    {
        RuleFor(request => request.PhoneId).NotEmpty().WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));
        RuleFor(request => request.Allowed).NotNull().WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));
        RuleFor(request => request.NoticeVersion).NotEmpty().When(request => request.Allowed == true)
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));
        RuleFor(request => request.NoticeVersion).MaximumLength(TextLimits.ShortName).WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.TooLong"));
    }
}
