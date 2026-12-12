using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Validation;

internal sealed class VerifyPersonalWhatsAppChatRequestValidator : AbstractValidator<VerifyPersonalWhatsAppChatRequest>
{
    public VerifyPersonalWhatsAppChatRequestValidator() => RuleFor(request => request.Code).LoginCode(6);
}
