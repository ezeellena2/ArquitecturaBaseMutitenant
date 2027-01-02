using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>
/// Destinos de la cuenta autenticada en la transacción activa. Serializa con el alta del vínculo y la baja del miembro.
/// Relee el período vigente y el método exacto del chat de Internos. Nunca busca por la terminación del teléfono.
/// </summary>
public interface IWhatsAppAssistantConsentRepository
{
    Task<WhatsAppAssistantConsentTarget?> LockPhoneAsync(Guid phoneId, CancellationToken ct);
    Task<WhatsAppAssistantConsentTarget?> LockLinkAsync(Guid linkId, CancellationToken ct);
    /// <summary>
    /// El vínculo pedido, primero, y los demás de esa cuenta, organización y teléfono si la organización tiene más de un número. Vacío si no es
    /// de la cuenta de la sesión. No exige que el teléfono siga siendo suyo: solo sirve para cortar.
    /// </summary>
    Task<IReadOnlyList<WhatsAppConversationLink>> LockPhoneLinksAsync(Guid linkId, CancellationToken ct);
    Task<MemberPeriodRow?> LockMemberAsync(Guid memberId, CancellationToken ct);
    void Add(WhatsAppMemberAssistantAccess grant);
    void Remove(WhatsAppMemberAssistantAccess grant);
}
