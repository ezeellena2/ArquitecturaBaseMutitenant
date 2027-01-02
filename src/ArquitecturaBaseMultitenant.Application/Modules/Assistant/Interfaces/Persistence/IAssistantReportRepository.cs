using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>
/// Los reportes de los mensajes (ADR 0074, pilar 2): los de una organización, con su claim y con RLS, y los de un operador, en
/// Plataforma. Cada lectura es de su dueño, en una conversación suya y de su acceso. El de otra persona u organización no existe.
/// </summary>
public interface IAssistantReportRepository
{
    /// <summary>El reporte de su dueño, sin seguirlo; null si no existe o es de otra persona, acceso u organización.</summary>
    Task<AssistantReportBase?> FindAsync(Guid owner, Access access, Guid id, CancellationToken ct);

    /// <summary>Si el mensaje ya tiene su reporte: uno por turno.</summary>
    Task<bool> ExistsForMessageAsync(Access access, Guid conversationId, Guid messageId, CancellationToken ct);

    void Add(AssistantReportBase report);
}
