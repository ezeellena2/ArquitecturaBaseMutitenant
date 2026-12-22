using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Sincroniza con Meta las plantillas de las cuentas de una organización (<paramref name="TenantId"/> con valor) o de
/// Plataforma (<c>null</c>): al conectar un número y al abrir la pantalla de plantillas (KAN-703). Lleva los canales de las
/// cuentas pedidas y el consumidor sincroniza solo esas.
/// </summary>
public sealed record SyncWhatsAppTemplates(Guid? TenantId, IReadOnlyList<Guid> ChannelIds) : IQueuedMessage
{
    /// <summary>Si hay operación, se recupera solo esa intención. Una entrega vieja termina sin contactar a Meta.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? OperationId { get; init; }
}
