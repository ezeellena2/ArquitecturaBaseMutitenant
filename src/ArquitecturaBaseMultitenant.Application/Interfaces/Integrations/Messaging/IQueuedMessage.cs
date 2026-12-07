namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// Mensaje durable alistado en la transacción de la unidad de trabajo (ADR 0076 §4). Lleva solo identificadores y
/// valores escalares sin datos personales; <see cref="TenantId"/> nulo representa Plataforma.
/// </summary>
public interface IQueuedMessage
{
    Guid? TenantId { get; }
}
