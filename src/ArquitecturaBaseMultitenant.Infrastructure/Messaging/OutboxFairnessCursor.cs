using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging;

/// <summary>
/// Recuerda, por prioridad y en esta instancia, la última organización despachada para rotar en round-robin y evitar
/// que una difusión grande bloquee los avisos de otras organizaciones (ADR 0066 §6). Lo que no tiene organización comparte un
/// turno, que se anota como <see cref="WithoutOrganization"/>.
/// </summary>
internal sealed class OutboxFairnessCursor
{
    /// <summary>El turno compartido de lo que no tiene organización: ninguna organización tiene este id.</summary>
    internal static readonly Guid WithoutOrganization = Guid.Empty;

    private readonly ConcurrentDictionary<OutboxPriority, Guid> _lastByPriority = new();

    /// <summary>La organización que salió última en esa prioridad, <see cref="WithoutOrganization"/> o nada todavía.</summary>
    internal Guid? LastFor(OutboxPriority priority) =>
        _lastByPriority.TryGetValue(priority, out var tenantId) ? tenantId : null;

    internal void Record(OutboxPriority priority, Guid? tenantId) =>
        _lastByPriority[priority] = tenantId ?? WithoutOrganization;
}
