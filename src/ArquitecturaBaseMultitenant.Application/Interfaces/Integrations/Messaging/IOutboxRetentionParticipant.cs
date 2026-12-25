using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>Fila terminada del outbox elegible para purga física (30 días desde <c>ClosedAtUtc</c>, sin invitación pendiente).</summary>
public sealed record OutboxRetentionItem(
    Guid Id,
    string Channel,
    OutboxStatus Status,
    string? LastErrorCode,
    Guid? TenantId,
    DateTime ClosedAtUtc);

/// <summary>Una organización que consolida antes del borrado, con las filas del lote que le tocan.</summary>
public sealed record OutboxRetentionOrganization(Guid OrganizationId, IReadOnlyList<Guid> ItemIds);

/// <summary>
/// Puerto neutral para que los módulos opcionales consoliden en sus tablas el estado final de un envío antes de
/// borrar físicamente su fila del outbox (ADR 0060 y regla de aislamiento de módulos).
/// </summary>
public interface IOutboxRetentionParticipant
{
    /// <summary>
    /// El mapa de fila a organización de <paramref name="batch"/>: cada organización que consolida antes del borrado, con las
    /// filas que le tocan. Una fila que no está en ninguna se consolida solo en lo global, y si una organización falla, el
    /// núcleo retiene solo sus filas.
    /// </summary>
    Task<IReadOnlyList<OutboxRetentionOrganization>> ResolveOrganizationsAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct);

    /// <summary>Consolida tablas globales dentro de la transacción de purga del lote, justo antes del <c>DELETE</c>.</summary>
    Task ConsolidateGlobalAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct);

    /// <summary>Consolida tablas privadas de la organización del alcance activo antes de borrar el lote del outbox.</summary>
    Task ConsolidateOrganizationAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct);
}
