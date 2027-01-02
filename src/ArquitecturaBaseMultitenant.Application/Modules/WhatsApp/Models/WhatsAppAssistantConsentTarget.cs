using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Destino resuelto por el servidor bajo bloqueo. El número puede faltar al cortar el permiso.</summary>
public sealed record WhatsAppAssistantConsentTarget(Guid OrganizationId, Guid UserId, Guid PeriodId, Guid PhoneId,
    LoginMethod? Phone, Guid? ChatId, WhatsAppConversationLink? Link, WhatsAppMemberAssistantAccess? Grant, bool HasPersonalSpace)
{
    public override string ToString() => nameof(WhatsAppAssistantConsentTarget);
}
