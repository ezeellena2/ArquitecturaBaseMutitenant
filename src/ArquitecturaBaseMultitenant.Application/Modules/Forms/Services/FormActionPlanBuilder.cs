using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Sella la revisión y encola la primera acción de cada regla dentro de la UoW que escribe su evento.</summary>
internal sealed class FormActionPlanBuilder(IFormRuleRepository rules, IFormActionRepository executions, IMessageQueue queue,
    ITenantContext tenant)
{
    internal async Task SealReceivedAsync(FormRecord record, Guid? activeRuleSetId, DateTime nowUtc, CancellationToken ct)
    {
        record.SealRules(activeRuleSetId);
        await EnqueueEventAsync(record, FormRuleEvent.Received, nowUtc, ct);
    }

    internal async Task EnqueueEventAsync(FormRecord record, FormRuleEvent @event, DateTime nowUtc, CancellationToken ct)
    {
        if (record.RuleSetId is not { } ruleSetId) return;
        var ruleSet = await rules.FindByIdAsync(ruleSetId, ct);
        if (ruleSet is null || ruleSet.DefinitionId != record.DefinitionId)
            throw new InvalidOperationException("The record references a missing rule revision.");

        var traceParent = Activity.Current is { IdFormat: ActivityIdFormat.W3C, Id: { Length: 55 } id } ? id : null;
        var createdAtUtc = nowUtc < record.SubmittedAtUtc ? record.SubmittedAtUtc : nowUtc;
        foreach (var rule in ruleSet.ReadRules().Where(rule => rule.Event == @event))
        {
            if (rule.Actions.Count == 0) continue;
            var planned = rule.Actions.Select((action, position) => FormActionExecution.Create(record.DefinitionId, record.Id,
                ruleSet.Id, rule, action, checked((short)position), createdAtUtc, traceParent)).ToArray();
            executions.AddRange(planned);
            await EnqueueAsync(new FormActionReadyRow(planned[0].Id, FormActionExecutionState.Pending), ct);
        }
    }

    internal Task EnqueueAsync(FormActionReadyRow action, CancellationToken ct)
    {
        var tenantId = tenant.TenantId ?? throw new InvalidOperationException("A form action requires an organization.");
        return action.State switch
        {
            FormActionExecutionState.InProgress => queue.SendAsync(new ReconcileFormAction(tenantId, action.Id), ct),
            FormActionExecutionState.Failed or FormActionExecutionState.Uncertain =>
                queue.SendAsync(new NotifyStalledFormAction(tenantId, action.Id), ct),
            _ => queue.SendAsync(new ExecuteFormAction(tenantId, action.Id), ct),
        };
    }

    internal Task EnqueueReconciliationAsync(Guid executionId, TimeSpan delay, CancellationToken ct) =>
        queue.SendAsync(new ReconcileFormAction(tenant.RequiredTenantId, executionId), delay, ct);
}
