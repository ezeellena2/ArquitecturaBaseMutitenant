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
    FormActionTurnWriter actionPlan,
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
        // Las que se quedaron sin turno mientras el módulo estuvo apagado vuelven a vencer, y las consultas que esperaban siguen:
        // un solo turno para todas (ADR 0080).
        var dormant = await executions.ListDormantReadyAsync(nowUtc, kinds, limit: 100, cancellationToken);
        if (await actionPlan.WakeDormantAsync(dormant, cancellationToken) is null
            && await executions.FindNextDueAtUtcAsync(cancellationToken) is not null)
            await actionPlan.SendTurnAsync(cancellationToken);
    }
}
