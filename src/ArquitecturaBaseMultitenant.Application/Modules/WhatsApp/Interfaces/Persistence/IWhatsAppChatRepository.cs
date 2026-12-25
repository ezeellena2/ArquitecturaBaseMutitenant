using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Conversaciones de la organización del claim y sus mensajes. Exige la transacción del caso de uso.</summary>
public interface IWhatsAppChatRepository
{
    /// <summary>Serializa la conversación de un número con un remitente, aunque todavía no exista.</summary>
    Task LockAsync(Guid channelId, string waId, CancellationToken ct);
    /// <summary>
    /// Serializa lo que les da o les saca chats a esas personas (B12): «Transferir» a una de ellas y lo que libera sus chats al
    /// perder el permiso. Va antes del lock de fila de cualquier conversación.
    /// </summary>
    Task LockAssigneesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);
    Task<WhatsAppChat?> GetAsync(Guid channelId, string waId, WhatsAppInbox inbox, CancellationToken ct);
    /// <summary>Una conversación de la bandeja, bajo su lock de fila; con versión, la exige.</summary>
    Task<WhatsAppChat?> GetForUpdateAsync(Guid id, WhatsAppInbox inbox, uint? expectedVersion, CancellationToken ct);
    Task<WhatsAppChat?> GetByIdForUpdateAsync(Guid id, CancellationToken ct);
    /// <summary>El agregado sin tracking, para evaluar la admisión del turno antes de abrir una transacción.</summary>
    Task<WhatsAppChat?> FindForAssistantTurnAsync(Guid chatId, CancellationToken ct);
    Task<bool> HasInboundAsync(string wamid, CancellationToken ct);
    Task<bool> HasAvailableAssistantMenuAsync(Guid outboxId, DateTime nowUtc, CancellationToken ct);
    Task<WhatsAppChatMessage?> GetByWamidAsync(string wamid, CancellationToken ct);
    /// <summary>Si en el chat salió una plantilla de un operador después de esa hora (B11): la respuesta sigue con él.</summary>
    Task<bool> HasOperatorTemplateSinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct);
    /// <summary>
    /// Si en el chat hay una respuesta enviada desde el celular (un eco de coexistencia) desde esa hora de Meta: el mensaje
    /// del cliente que llega después ya está respondido (KAN-44).
    /// </summary>
    Task<bool> HasPhoneEchoSinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct);
    Task<WhatsAppChatMessage?> GetOutboundAsync(Guid outboxMessageId, CancellationToken ct);
    /// <summary>El último mensaje que mandó la persona en esa conversación, sin tracking.</summary>
    Task<WhatsAppChatMessage?> GetLastInboundAsync(Guid chatId, CancellationToken ct);
    /// <summary>Lee el audio para separar el epígrafe, bajo el mismo lock del autor que toma la baja de su cuenta.</summary>
    Task<WhatsAppChatMessage?> GetAudioForCaptionAsync(Guid outboxMessageId, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppChat>> ListByTeamAsync(Guid teamId, CancellationToken ct);
    /// <summary>Las conversaciones que tienen tomadas esas personas (al perder el acceso o en la baja de su cuenta), en una consulta.</summary>
    Task<IReadOnlyList<WhatsAppChat>> ListTakenByAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);
    /// <summary>Los mensajes y notas que escribió o revisó esa persona (para la baja de su cuenta).</summary>
    Task<IReadOnlyList<WhatsAppChatMessage>> ListAuthoredByAsync(Guid userId, CancellationToken ct);

    Task ClearReceivedLocationsAsync(Guid userId, CancellationToken ct);
    /// <summary>
    /// Las organizaciones con una ubicación o una tarjeta que mandó la cuenta, en un mensaje o en un formulario abierto, en todos los
    /// alcances (función de la base). La retención vacía cada uno por su lado, así que ninguno cubre al otro.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListOrganizationIdsWithLocationsAsync(Guid userId, CancellationToken ct);
    void Add(WhatsAppChat chat);
    void Add(WhatsAppChatModeChange change);
    void Add(WhatsAppChatMessage message);
    /// <summary>Un mensaje de esa conversación, para cambiarlo; null si es de otra.</summary>
    Task<WhatsAppChatMessage?> GetMessageAsync(Guid chatId, Guid messageId, CancellationToken ct);
    Task<WhatsAppChatMessage?> GetMessageForUpdateAsync(Guid chatId, Guid messageId, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppChatMessage>> ListOutboundByOutboxIdsAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct);

    /// <summary>Un mensaje de la organización por su id, bajo su lock de fila, para el ítem de un turno (ADR 0080).</summary>
    Task<WhatsAppChatMessage?> GetMessageForUpdateAsync(Guid messageId, CancellationToken ct);

    /// <summary>
    /// Reclama el ítem de <paramref name="kind"/> vencido más viejo de la organización con <c>FOR UPDATE SKIP LOCKED</c> y corre
    /// su próxima vez a <paramref name="claimedUntilUtc"/> (ADR 0080 §2); el id es el del chat de la ráfaga o el del mensaje.
    /// </summary>
    Task<OrganizationTurnItem?> ClaimNextDueAsync(WhatsAppTurnItemKind kind, DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct);

    /// <summary>La próxima vez más cercana de un ítem pendiente de <paramref name="kind"/> en la organización; null si no hay.</summary>
    Task<DateTime?> FindNextDueAtUtcAsync(WhatsAppTurnItemKind kind, CancellationToken ct);
}
