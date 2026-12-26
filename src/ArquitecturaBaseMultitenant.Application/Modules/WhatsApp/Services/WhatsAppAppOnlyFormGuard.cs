using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Antes de entregar el enlace de un formulario «Solo en la app», confirma que el teléfono siga siendo de esa persona y que todavía
/// pueda cargarlo: entre la respuesta y el envío pudo perder el permiso, dejar la organización o cambiar de número.
/// </summary>
internal sealed class WhatsAppAppOnlyFormGuard(IStructuredFormSource forms, IActiveMemberPhoneReader members)
{
    internal async Task<bool> CanSendAsync(WhatsAppAssistantAction action, WhatsAppChat chat, WhatsAppOutboundMessage message, CancellationToken ct)
    {
        if (WhatsAppAssistantActionDetails.Read(action.Details)?.AppOnlyFormId is not { } formId) return true;
        return chat is { Inbox: WhatsAppInbox.Internal, MemberUserId: { } userId } && chat.WaId == message.To
            && PhoneNumber.Create(chat.WaId) is { IsSuccess: true } phone
            && await members.FindMemberUserIdAsync(phone.Value, ct) == userId
            && await forms.CanLoadAppOnlyAsync(StructuredRecipient.Member(userId), formId, ct);
    }
}
