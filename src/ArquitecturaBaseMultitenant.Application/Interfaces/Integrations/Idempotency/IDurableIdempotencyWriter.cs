namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;

/// <summary>
/// Registra en la misma <c>IUnitOfWork</c> del servicio dueño el vínculo transaccional entre la <c>Idempotency-Key</c> actual
/// y el recurso confirmado (<c>kind</c>, <c>targetId</c>) sin mezclar columnas HTTP en tablas de negocio (ADR 0077 §3, KAN-457).
/// </summary>
public interface IDurableIdempotencyWriter
{
    void Bind(string kind, Guid targetId);

    /// <summary>Vincula un efecto del invocador de acciones. El guardado ordinario conserva su propio protocolo.</summary>
    void BindReceipt(string kind, Guid targetId);
}
