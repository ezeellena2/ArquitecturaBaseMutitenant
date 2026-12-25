using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Los avisos del 80 % y del tope del mes (D23): una vez por organización, financiación y mes, por el outbox. El que no tiene a quién
/// mandárselo queda pendiente hasta el cambio que le da un destinatario (<see cref="AssistantBudgetRecipientObserver"/>).
/// </summary>
internal sealed class AssistantBudgetNotifier(IAssistantBudgetAlertRepository alerts, IAssistantFinanceRepository finance,
    AssistantBudgetAlertNoticeBuilder notices, IOutbox outbox, IAssistantBudgetEmailRenderer renderer,
    IOutboxValidityPolicy validity, IMessageQueue queue, TimeProvider clock)
{
    internal async Task StageAsync(AssistantFinancialOperation operation, CancellationToken ct)
    {
        if (operation.BudgetMonthId is not { } monthId || operation.MonthlyBudget is not { Amount: > 0 } budget) return;
        var used = new Money(await finance.GetCommittedCostAsync(monthId, operation.Funding, ct), budget.Currency);
        foreach (var threshold in new[] { AssistantTechnicalLimits.BudgetNearPercent, AssistantTechnicalLimits.BudgetReachedPercent })
        {
            if (used.Amount < budget.Amount * threshold / 100m) continue;
            var alert = await alerts.FindAsync(monthId, operation.Funding, threshold, ct);
            var created = alert is null;
            if (alert is null)
            {
                alert = operation.Access == Access.Consumer
                    ? AssistantBudgetAlert.CreatePersonal(monthId, threshold, used, budget)
                    : AssistantBudgetAlert.Create(operation.ScopeTenantId!.Value, monthId, operation.Funding, threshold, used, budget);
                alerts.Add(alert);
            }
            // Quien pasó a recibirlo mientras este aviso se guardaba ya dejó su señal, que todavía no lo veía: por eso se vuelve a mirar una
            // vez apenas se confirma. Desde ahí lo despierta el próximo cambio.
            if (!await EnqueueAsync(alert, ct) && created)
                await queue.SendAsync(new RecheckAssistantBudgetAlerts(AssistantBudgetRecheck.Alert, alert.Id), ct);
        }
    }

    /// <summary>Lo manda o lo cierra con su mes; falso si sigue esperando a quién mandárselo.</summary>
    internal async Task<bool> EnqueueAsync(AssistantBudgetAlert alert, CancellationToken ct)
    {
        if (alert.EnqueuedAtUtc is not null || alert.ExpiredAtUtc is not null) return true;
        var month = await finance.GetMonthAsync(alert.MonthId, ct);
        if (month is null) return false;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (month.EndUtc <= nowUtc)
        {
            alert.Close(month.EndUtc);
            return true;
        }
        var recipients = await notices.BuildAsync(alert, month, nowUtc, ct);
        if (recipients.Count == 0) return false;
        var discardAfterUtc = await validity.ResolveDeadlineUtcAsync(
            OutboxValidityCategory.AccountNoticesAndAlerts, nowUtc, ct, capAtUtc: month.EndUtc);
        var personal = month.Scope == AssistantBudgetScope.Personal;
        Guid? tenantId = personal ? null : month.OrganizationId;
        var options = new OutboxEnqueueOptions(DiscardAfterUtc: discardAfterUtc, TenantId: tenantId)
        {
            SuppressAmbientTenant = personal,
        };
        foreach (var (userId, notice) in recipients.DistinctBy(item => item.Notice.Recipient, StringComparer.OrdinalIgnoreCase))
        {
            var email = await renderer.RenderAsync(notice, ct);
            var messageId = outbox.Enqueue(OutboxChannel.Email, JsonSerializer.Serialize(email with
            {
                DispatchPolicy = AssistantBudgetDeliveryPolicy.PolicyKey,
            }), userId, options);
            alerts.TrackDelivery(alert.Id, messageId, userId, notice.Recipient);
        }
        alert.MarkEnqueued(nowUtc);
        return true;
    }
}
