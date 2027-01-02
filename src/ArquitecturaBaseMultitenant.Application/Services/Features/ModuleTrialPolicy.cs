using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Disponibilidad comercial sobre el estado releído de la organización, independiente de la autorización.</summary>
internal static class ModuleTrialPolicy
{
    // Solo la existencia de ModuleTrials para esta organización y módulo consume la prueba, aunque ya haya terminado.
    internal static bool IsCommerciallyAvailable(OrganizationModuleStateRow current, bool commercialTrialUsed, DateTime nowUtc) =>
        !commercialTrialUsed && current is { Offered: true, AllowsTrial: true, Emergency: false } && current.Module.Supports(TenantKind.Business)
        && !TenantFeatureRow.IsModuleEnabled(current.Grants, current.Module.Key, current.Module.DefaultEnabled, nowUtc);
}
