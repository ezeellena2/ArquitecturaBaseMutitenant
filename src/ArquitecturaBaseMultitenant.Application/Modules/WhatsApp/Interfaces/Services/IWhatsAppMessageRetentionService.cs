using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Una organización que consolida antes del borrado: sus mensajes vencidos del lote y los envíos del outbox de esos mensajes.</summary>
public sealed record WhatsAppExpiredOrganizationMessages(
    Guid OrganizationId,
    IReadOnlyList<Guid> MessageIds,
    IReadOnlyList<Guid> OutboxMessageIds);

/// <summary>Lote de mensajes de Meta vencidos (90 días) y, por organización, lo que consolida antes de borrarlos.</summary>
public sealed record WhatsAppExpiredMessagesPlan(
    IReadOnlyList<Guid> MessageIds,
    IReadOnlyList<WhatsAppExpiredOrganizationMessages> Organizations,
    bool HasProtected = false);

public interface IWhatsAppMessageRetentionService
{
    /// <summary>
    /// Selecciona un lote de mensajes vencidos (90 días fijos), sin los de <paramref name="excludedIds"/>, y las organizaciones cuyos
    /// chats o difusiones consolidan antes.
    /// </summary>
    Task<Result<WhatsAppExpiredMessagesPlan>> PlanExpiredMessagesAsync(IReadOnlyCollection<Guid> excludedIds, CancellationToken ct);

    /// <summary>Consolida en la organización activa los chats y difusiones pendientes antes de borrar los mensajes del lote.</summary>
    Task<Result> ConsolidateOrganizationMessagesAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct);

    /// <summary>
    /// Consolida chats globales y borra físicamente las filas vencidas y terminadas de <paramref name="candidateIds"/>
    /// (<c>FOR UPDATE SKIP LOCKED</c>). Devuelve las que borró: las demás las tiene otra transacción o ya no se borran.
    /// </summary>
    Task<Result<IReadOnlyList<Guid>>> PurgeExpiredMessagesAsync(IReadOnlyCollection<Guid> candidateIds, CancellationToken ct);

    /// <summary>Un lote del texto vencido (90 días) de las entradas ya procesadas sin reserva ni reintento.</summary>
    Task<Result<int>> ClearExpiredTextsAsync(CancellationToken ct);

    /// <summary>Borra un lote de registros IP vencidos del cupo de códigos por WhatsApp.</summary>
    Task<Result<int>> PurgeExpiredQuotaIpsAsync(CancellationToken ct);

    /// <summary>Un lote del contenido vencido de los chats de la organización del alcance, con su plazo (272).</summary>
    Task<Result<int>> ClearExpiredOrganizationChatsAsync(CancellationToken ct, WhatsAppPrefillProgress? progress = null);

    /// <summary>Un lote del contenido vencido de los chats del número de Plataforma, con su plazo (272).</summary>
    Task<Result<int>> ClearExpiredPlatformChatsAsync(CancellationToken ct);
}
