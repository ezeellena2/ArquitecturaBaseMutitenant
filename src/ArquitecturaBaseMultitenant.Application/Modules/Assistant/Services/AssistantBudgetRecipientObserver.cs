using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Deja la señal de los avisos del tope en la transacción de cada cambio que puede darles a quién mandárselos, y cuando Plataforma vuelve
/// a prender el Asistente. No mira si hay avisos: el que se está guardando a la vez no se ve todavía, y trae su propia señal
/// (<see cref="AssistantBudgetNotifier"/>).
/// </summary>
internal sealed class AssistantBudgetRecipientObserver(IMessageQueue queue) : INoticeRecipientObserver, IModuleActivationObserver
{
    public async Task OnRecipientsChangedAsync(NoticeRecipientChange change, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(change);
        foreach (var userId in change.UserIds)
            await queue.SendAsync(new RecheckAssistantBudgetAlerts(AssistantBudgetRecheck.Account, userId), ct);
        foreach (var organizationId in change.OrganizationIds)
            await queue.SendAsync(new RecheckAssistantBudgetAlerts(AssistantBudgetRecheck.Organization, organizationId), ct);
        if (change.SupportEmail) await queue.SendAsync(new RecheckAssistantBudgetAlerts(AssistantBudgetRecheck.SupportEmail), ct);
    }

    public Task OnModuleActivatedAsync(Guid tenantId, string featureKey, CancellationToken cancellationToken) =>
        string.Equals(featureKey, AssistantFeature.Key, StringComparison.Ordinal)
            ? queue.SendAsync(new RecheckAssistantBudgetAlerts(AssistantBudgetRecheck.Organization, tenantId), cancellationToken)
            : Task.CompletedTask;
}
