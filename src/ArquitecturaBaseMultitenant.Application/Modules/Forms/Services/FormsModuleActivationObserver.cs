using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>La primera página y su continuación se confirman con la habilitación que hizo Plataforma.</summary>
internal sealed class FormsModuleActivationObserver(FormActivationWriter writer) : IModuleActivationObserver
{
    public Task OnModuleActivatedAsync(Guid tenantId, string featureKey, CancellationToken cancellationToken) =>
        string.Equals(featureKey, "forms", StringComparison.Ordinal)
            ? writer.StartAsync(tenantId, cancellationToken)
            : Task.CompletedTask;
}
