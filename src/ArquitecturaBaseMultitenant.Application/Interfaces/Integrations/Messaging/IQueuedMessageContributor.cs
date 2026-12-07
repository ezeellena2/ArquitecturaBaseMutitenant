using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// Declara los mensajes durables de un área o módulo quitable con su identidad estable y su política de reintentos (ADR 0076 §4).
/// </summary>
public interface IQueuedMessageContributor
{
    IEnumerable<QueuedMessageDefinition> Messages { get; }
}
