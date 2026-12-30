using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>
/// Relee en el servidor la identidad, el permiso del módulo y canal, el titular, la conexión vigente y los límites.
/// El pedido no concede acceso ni selecciona la organización. Devuelve null si no se puede acreditar el ámbito.
/// Nunca conserva una autorización anterior, entrega claves ni prueba una credencial alternativa.
/// </summary>
internal interface IOpenRouterUsageSource
{
    Task<OpenRouterUsageScope?> ReadAsync(OpenRouterUsageRequest request, CancellationToken ct);
}
