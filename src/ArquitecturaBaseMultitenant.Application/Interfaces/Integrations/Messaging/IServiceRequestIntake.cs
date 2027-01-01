using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// Entrada opcional del recorrido guiado. En la transacción de recepción y con la conversación bloqueada,
/// devuelve true si corresponde proteger el mensaje, incluso ante un borrador vencido o revocado.
/// No entrega respuestas ni crea pedidos en esta transacción.
/// </summary>
public interface IServiceRequestIntake
{
    bool IsAvailable { get; }

    Task<bool> TryAcceptAsync(ServiceRequestInput input, CancellationToken ct);
}
