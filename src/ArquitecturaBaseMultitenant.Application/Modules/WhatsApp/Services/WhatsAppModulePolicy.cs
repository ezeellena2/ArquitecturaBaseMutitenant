using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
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
internal sealed class WhatsAppModulePolicy(ITenantFeatureCache features, ITenantFeatureReader stored, IFeatureCatalog catalog, ITenantContext tenant,
    TimeProvider clock, IFeatureEmergencySwitch emergency) : IWhatsAppModuleState
{
    public bool IsTemporarilyPaused => emergency.IsDisabled(WhatsAppFeature.Key);

    internal Task<bool> IsCurrentEnabledAsync(CancellationToken ct) => IsEnabledAsync(tenant.RequiredTenantId, ct);

    /// <summary>
    /// La señal puede llegar antes de actualizarse la caché, tanto al apagar el módulo como al prenderlo.
    /// </summary>
    internal Task<bool> IsCurrentEnabledNowAsync(CancellationToken ct) =>
        IsStoredEnabledAsync(tenant.RequiredTenantId, ct);

    /// <summary>Lo que dice la base, sin pasar por la caché.</summary>
    internal async Task<bool> IsStoredEnabledAsync(Guid organizationId, CancellationToken ct) =>
        !IsTemporarilyPaused && IsOn(WhatsAppFeature.Key, await stored.ListAsync(organizationId, ct));

    internal Task<bool> IsAssistantCurrentEnabledAsync(CancellationToken ct) =>
        IsFeatureEnabledAsync(tenant.RequiredTenantId, "assistant", ct);

    public Task<bool> IsDocumentReviewEnabledAsync(Guid organizationId, CancellationToken ct) =>
        IsFeatureEnabledAsync(organizationId, "forms", ct);

    public async Task<bool> IsEnabledAsync(Guid organizationId, CancellationToken ct) =>
        !IsTemporarilyPaused && await HasGrantAsync(organizationId, ct);

    /// <summary>La pausa técnica no quita el derecho a recibir. Solo la admisión y el aplazamiento de entrada lo distinguen.</summary>
    internal Task<bool> HasGrantAsync(Guid organizationId, CancellationToken ct) =>
        IsFeatureEnabledAsync(organizationId, WhatsAppFeature.Key, ct);

    private async Task<bool> IsFeatureEnabledAsync(Guid organizationId, string key, CancellationToken ct) =>
        IsOn(key, await features.ListAsync(organizationId, ct));

    private bool IsOn(string key, IReadOnlyList<TenantFeatureRow> rows)
    {
        var definition = catalog.All.SingleOrDefault(row => row.Key == key);
        return definition is not null
            && TenantFeatureRow.IsModuleEnabled(rows, definition.Key, definition.DefaultEnabled, clock.GetUtcNow().UtcDateTime);
    }
}
