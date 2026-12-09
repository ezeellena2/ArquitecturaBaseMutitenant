namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;

/// <summary>
/// Registra en la misma <c>IUnitOfWork</c> del servicio dueño el vínculo transaccional entre la <c>Idempotency-Key</c> actual
/// y el recurso confirmado (<c>kind</c>, <c>targetId</c>) sin mezclar columnas HTTP en tablas de negocio (ADR 0077 §3, KAN-457).
/// </summary>
public interface IDurableIdempotencyWriter
{
    void Bind(string kind, Guid targetId);

    /// <summary>Registra un efecto confirmado por MCP. Los pedidos de una persona conservan su propio protocolo.</summary>
    void BindIntegration(string kind, Guid targetId);
}
