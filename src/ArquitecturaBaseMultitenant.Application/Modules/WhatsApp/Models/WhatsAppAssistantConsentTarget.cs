using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Destino resuelto por el servidor bajo bloqueo. El número puede faltar al cortar el permiso.</summary>
public sealed record WhatsAppAssistantConsentTarget(Guid OrganizationId, Guid UserId, Guid PeriodId, Guid PhoneId,
    LoginMethod? Phone, Guid? ChatId, WhatsAppConversationLink? Link, WhatsAppMemberAssistantAccess? Grant, bool HasPersonalSpace)
{
    /// <summary>Los demás chats de ese teléfono, si la organización tiene más de un número. Cortar los alcanza a todos.</summary>
    public IReadOnlyList<WhatsAppConversationLink> OtherLinks { get; init; } = [];

    public override string ToString() => nameof(WhatsAppAssistantConsentTarget);
}
