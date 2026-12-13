using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Si una organización tiene prendido el módulo, para los trabajos sin sesión (la cola de entrada, los correos, las
/// difusiones, la deprecación de los Flows y, por <see cref="IWhatsAppModuleState"/>, la cola de salida): lee sus habilitaciones con su vencimiento, porque
/// <c>IFeatureService</c> responde por el acceso de una sesión. Con una fila por origen, vale la regla de
/// <see cref="TenantFeatureRow.IsModuleEnabled"/> con el valor de entrada del catálogo.
/// </summary>
internal sealed class WhatsAppModulePolicy(ITenantFeatureCache features, IFeatureCatalog catalog, ITenantContext tenant, TimeProvider clock)
    : IWhatsAppModuleState
{
    internal Task<bool> IsCurrentEnabledAsync(CancellationToken ct) => IsEnabledAsync(tenant.RequiredTenantId, ct);

    internal Task<bool> IsAssistantCurrentEnabledAsync(CancellationToken ct) =>
        IsFeatureEnabledAsync(tenant.RequiredTenantId, "assistant", ct);

    public Task<bool> IsDocumentReviewEnabledAsync(Guid organizationId, CancellationToken ct) =>
        IsFeatureEnabledAsync(organizationId, "forms", ct);

    public Task<bool> IsEnabledAsync(Guid organizationId, CancellationToken ct) =>
        IsFeatureEnabledAsync(organizationId, WhatsAppFeature.Key, ct);

    private async Task<bool> IsFeatureEnabledAsync(Guid organizationId, string key, CancellationToken ct)
    {
        var definition = catalog.All.SingleOrDefault(row => row.Key == key);
        if (definition is null) return false;
        var rows = await features.ListAsync(organizationId, ct);
        return TenantFeatureRow.IsModuleEnabled(rows, definition.Key, definition.DefaultEnabled, clock.GetUtcNow().UtcDateTime);
    }
}
