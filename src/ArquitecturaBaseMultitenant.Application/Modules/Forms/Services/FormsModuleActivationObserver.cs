using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Confirma solo el aviso con la habilitación. El consumidor vuelve a comprobar la vigencia antes de trabajar.</summary>
internal sealed class FormsModuleActivationObserver(IMessageQueue queue, TimeProvider clock) : IModuleActivationObserver
{
    public Task OnModuleActivatedAsync(Guid tenantId, string featureKey, CancellationToken cancellationToken) =>
        string.Equals(featureKey, "forms", StringComparison.Ordinal)
            ? queue.SendAsync(new ResumeFormActivation(tenantId, clock.GetUtcNow().UtcDateTime, Guid.Empty,
                Guid.AllBitsSet, Guid.Empty), cancellationToken)
            : Task.CompletedTask;
}
