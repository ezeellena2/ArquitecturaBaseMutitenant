using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>
/// Con el módulo apagado no se avisa ni se marca nada: al prenderlo, vuelve a dejar el aviso de las credenciales vigentes (trabajo 10).
/// </summary>
internal sealed class IntegrationsModuleActivationObserver(IntegrationCredentialExpiryIssuer expiries) : IModuleActivationObserver
{
    public Task OnModuleActivatedAsync(Guid tenantId, string featureKey, CancellationToken cancellationToken) =>
        string.Equals(featureKey, IntegrationsFeature.Key, StringComparison.Ordinal)
            ? expiries.SchedulePendingAsync(cancellationToken) : Task.CompletedTask;
}
