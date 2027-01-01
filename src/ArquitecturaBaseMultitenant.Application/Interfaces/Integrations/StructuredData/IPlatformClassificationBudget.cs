using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>
/// El alta de Soporte usa solo la cuenta de Plataforma. Un rechazo omite la clasificación, no el pedido.
/// Los identificadores provienen del servidor y nunca se incluyen en el contenido que recibe el modelo.
/// </summary>
internal interface IPlatformClassificationBudget
{
    Task<RequestClassificationPermit?> TryClaimAsync(Guid organizationId, Guid requestId, Guid authorizationId, CancellationToken ct);
    Task<bool> CanDeliverAsync(Guid organizationId, Guid requestId, Guid authorizationId,
        RequestClassificationPermit permit, CancellationToken ct);
}
