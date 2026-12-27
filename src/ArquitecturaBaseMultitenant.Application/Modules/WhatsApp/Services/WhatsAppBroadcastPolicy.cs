using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Si las difusiones de la organización pueden avanzar: con el módulo prendido y la organización activa (decisión del 25/12). Suspendida es
/// como con el módulo apagado: lo encolado vuelve a pendiente, la difusión conserva su plazo y sigue sola cuando la reactivan. Mira la base y
/// no la caché: el aviso de un cambio puede llegar antes de que esta copia se entere.
/// </summary>
internal sealed class WhatsAppBroadcastPolicy(WhatsAppModulePolicy module, ITenantReader organizations, ITenantContext tenant)
{
    internal async Task<bool> CanAdvanceAsync(CancellationToken ct) =>
        await module.IsCurrentEnabledNowAsync(ct) && await IsOrganizationActiveAsync(ct);

    /// <summary>También se mira al salir cada mensaje: la suspensión alcanza a lo que ya estaba en la cola.</summary>
    internal async Task<bool> IsOrganizationActiveAsync(CancellationToken ct) =>
        await organizations.FindByIdAsync(tenant.RequiredTenantId, ct) is { Status: TenantStatus.Active };
}
