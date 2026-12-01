using ArquitecturaBaseMultitenant.Domain.Results;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Lote de mensajes de Meta vencidos (90 días) junto con las organizaciones y envíos del outbox por consolidar.</summary>
public sealed record WhatsAppExpiredMessagesPlan(
    IReadOnlyList<Guid> MessageIds,
    IReadOnlyList<Guid> OrganizationIds,
    IReadOnlyList<Guid> OutboxMessageIds);

public interface IWhatsAppMessageRetentionService
{
    /// <summary>Selecciona un lote de mensajes vencidos (90 días fijos) y las organizaciones cuyos chats o difusiones consolidan antes.</summary>
    Task<Result<WhatsAppExpiredMessagesPlan>> PlanExpiredMessagesAsync(CancellationToken ct);

    /// <summary>Consolida en la organización activa los chats y difusiones pendientes antes de borrar los mensajes del lote.</summary>
    Task<Result> ConsolidateOrganizationMessagesAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct);

    /// <summary>Consolida chats globales y borra físicamente las filas vencidas de <paramref name="candidateIds"/> (<c>FOR UPDATE SKIP LOCKED</c>).</summary>
    Task<Result<int>> PurgeExpiredMessagesAsync(IReadOnlyCollection<Guid> candidateIds, CancellationToken ct);

    /// <summary>Borra un lote de registros IP vencidos del cupo de códigos por WhatsApp.</summary>
    Task<Result<int>> PurgeExpiredQuotaIpsAsync(CancellationToken ct);

    /// <summary>Un lote del contenido vencido de los chats de la organización del alcance, con su plazo (272).</summary>
    Task<Result<int>> ClearExpiredOrganizationChatsAsync(CancellationToken ct);

    /// <summary>Un lote del contenido vencido de los chats del número de Plataforma, con su plazo (272).</summary>
    Task<Result<int>> ClearExpiredPlatformChatsAsync(CancellationToken ct);
}
