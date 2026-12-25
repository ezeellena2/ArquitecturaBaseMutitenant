using ArquitecturaBaseMultitenant.Domain.Auditing;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Registra un evento explícito en la misma transacción que el caso de uso.</summary>
public interface IAuditLog
{
    /// <summary>
    /// Agrega un evento que no surge de un cambio de entidad. Los datos sensibles de <paramref name="data"/>
    /// deben llegar enmascarados; Infrastructure los serializa para AuditEntry. <paramref name="occurredAtUtc"/> va
    /// solo para un hecho que pasó antes de registrarse, como el vencimiento de una invitación, con su fecha real; sin
    /// valor, el ahora del reloj. Con <paramref name="bySystem"/>, el hecho pasó solo y queda a nombre del Sistema aunque lo
    /// registre el pedido de una persona.
    /// </summary>
    void Record(AuditAction action, string entityType, Guid entityId, IReadOnlyDictionary<string, object?> data,
        DateTime? occurredAtUtc = null, bool bySystem = false);
}
