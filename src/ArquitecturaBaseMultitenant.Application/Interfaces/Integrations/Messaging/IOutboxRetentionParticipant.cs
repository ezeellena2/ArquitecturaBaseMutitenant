using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>Fila terminada del outbox elegible para purga física (30 días, sin invitación pendiente).</summary>
public sealed record OutboxRetentionItem(
    Guid Id,
    string Channel,
    OutboxStatus Status,
    string? LastErrorCode,
    Guid? TenantId,
    DateTime SentOrCreatedAtUtc);

/// <summary>
/// Puerto neutral para que los módulos opcionales consoliden en sus tablas el estado final de un envío antes de
/// borrar físicamente su fila del outbox (ADR 0060 y regla de aislamiento de módulos).
/// </summary>
public interface IOutboxRetentionParticipant
{
    /// <summary>Devuelve los identificadores de organizaciones que tienen filas por consolidar para <paramref name="batch"/>.</summary>
    Task<IReadOnlyList<Guid>> ResolveOrganizationIdsAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct);

    /// <summary>Consolida tablas globales dentro de la transacción de purga del lote, justo antes del <c>DELETE</c>.</summary>
    Task ConsolidateGlobalAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct);

    /// <summary>Consolida tablas privadas de la organización del alcance activo antes de borrar el lote del outbox.</summary>
    Task ConsolidateOrganizationAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct);
}
