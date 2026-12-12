using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Despierta en el outbox transaccional de Wolverine las publicaciones abiertas de una organización cuando Plataforma le habilita
/// el módulo <c>forms</c> en <c>TenantFeatures</c> (enmienda 2026-12-08 a ADR 0076, KAN-427 y KAN-472).
/// </summary>
internal sealed class FormsModuleActivationObserver(
    IFormPublicationRepository repository,
    IFormActionRepository executions,
    IEnumerable<IFormActionEffect> effects,
    FormActionPlanBuilder actionPlan,
    IMessageQueue messageQueue,
    TimeProvider clock) : IModuleActivationObserver
{
    public async Task OnModuleActivatedAsync(Guid tenantId, string featureKey, CancellationToken cancellationToken)
    {
        if (!string.Equals(featureKey, "forms", StringComparison.Ordinal))
        {
            return;
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var openWorks = await repository.ListOpenWorksForTenantAsync(tenantId, nowUtc, cancellationToken);
        foreach (var work in openWorks)
        {
            if (work.NextCheckAtUtc is { } nextCheckAtUtc && nextCheckAtUtc > nowUtc)
            {
                await messageQueue.SendAsync(new ExecuteFormPublication(work.Id), nextCheckAtUtc - nowUtc, cancellationToken);
            }
            else
            {
                await messageQueue.SendAsync(new ExecuteFormPublication(work.Id), cancellationToken);
            }
        }

        var kinds = effects.Select(effect => effect.Kind).ToArray();
        if (kinds.Length == 0) return;
        var ready = await executions.ListReadyAsync(createdBeforeUtc: null, kinds, limit: 100, cancellationToken);
        foreach (var action in ready)
            await actionPlan.EnqueueAsync(action, cancellationToken);
    }
}
