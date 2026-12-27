using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Sincroniza con Meta las plantillas de las cuentas de una organización (<paramref name="TenantId"/> con valor) o de
/// Plataforma (<c>null</c>): al conectar un número, al abrir la pantalla de plantillas (KAN-703) y cuando la pasada diaria
/// la toma una copia que no puede hacerla. Lleva los canales de las cuentas pedidas y el consumidor sincroniza solo esas.
/// </summary>
public sealed record SyncWhatsAppTemplates(Guid? TenantId, IReadOnlyList<Guid> ChannelIds) : IQueuedMessage
{
    /// <summary>Si hay operación, se recupera solo esa intención. Una entrega vieja termina sin contactar a Meta.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? OperationId { get; init; }

    /// <summary>
    /// Cuándo se pidió un aviso general. Con esta hora deja de insistir a los pocos minutos, porque la pantalla y la pasada diaria lo vuelven
    /// a pedir. El que no la trae insiste lo que marca su definición.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? RequestedAtUtc { get; init; }
}
