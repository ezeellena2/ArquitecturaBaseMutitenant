using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Arma la ficha de módulos con el nombre traducido y conserva la fila que edita Plataforma.</summary>
internal sealed class PlatformFeatureListBuilder(ITenantReader tenants, ITenantFeatureReader features, IFeatureCatalog catalog,
    ModuleTexts texts, TimeProvider clock)
{
    internal async Task<Result<IReadOnlyList<PlatformFeatureResponse>>> ListAsync(Guid tenantId, CancellationToken ct)
    {
        var tenant = await tenants.FindByIdAsync(tenantId, ct);
        if (tenant is not { Kind: TenantKind.Business }) return TenantErrors.NotFound;
        // La pestaña muestra solo la fila de Plataforma (Plan, Manual o Trial), nunca una de otro origen (ADR 0069). El
        // reader trae cada clave de la más reciente a la más vieja: si hubiera varias de Plataforma, vale la más reciente.
        var grants = await features.ListAsync(tenantId, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return catalog.All.Where(definition => definition.Supports(tenant.Kind)).Select(definition =>
        {
            var grant = grants.FirstOrDefault(row => row.Key == definition.Key && row.Source.IsPlatformManaged());
            return PlatformFeatureResponse.From(definition.Key, grant?.Enabled ?? definition.DefaultEnabled,
                grant?.Source ?? TenantFeatureSource.Plan, grant?.ExpiresOn, grant?.Version ?? 0) with
            {
                Name = texts.Name(definition.Key, CultureInfo.CurrentUICulture),
                On = TenantFeatureRow.IsModuleEnabled(grants, definition.Key, definition.DefaultEnabled, nowUtc),
                EndsOn = grants.Where(row => row.Key == definition.Key && row.IsEnabledAt(nowUtc))
                    .OrderByDescending(row => row.ExpiresOn is null).ThenByDescending(row => row.ExpiresOn)
                    .Select(row => row.ExpiresOn).FirstOrDefault(),
            };
        }).ToArray();
    }
}
