using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Estado del permiso para mostrarlo en la app. Nunca trae el número completo ni sirve para autorizar.</summary>
public interface IWhatsAppAssistantConsentReader
{
    /// <summary>Los teléfonos verificados de un miembro activo en la organización de la sesión. Null si no es miembro activo.</summary>
    Task<WhatsAppAssistantConsentMemberRow?> FindMemberAsync(Guid userId, CancellationToken ct);

    /// <summary>La cuenta de un miembro activo o suspendido de la organización de la sesión.</summary>
    Task<Guid?> FindAccountAsync(Guid memberId, CancellationToken ct);

    /// <summary>El chat de Internos de un vínculo propio, leído desde el espacio Personal. Null si no es de la cuenta.</summary>
    Task<WhatsAppAssistantConsentLinkRow?> FindLinkAsync(Guid userId, Guid linkId, CancellationToken ct);
}
