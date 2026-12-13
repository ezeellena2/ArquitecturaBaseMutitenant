using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Sella la revisión y deja en la tabla las acciones de cada regla dentro de la UoW que escribe su evento; lo que tiene que
/// correr vence en su fila y el turno de la organización lo toma (ADR 0080, KAN-700): una ráfaga de respuestas deja muchas
/// filas y un solo turno en la cola.
/// </summary>
internal sealed class FormActionPlanBuilder(IFormRuleRepository rules, IFormActionRepository executions, FormActionTurnWriter turns)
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
        var planned = false;
        foreach (var rule in ruleSet.ReadRules().Where(rule => rule.Event == @event))
        {
            if (rule.Actions.Count == 0) continue;
            // La primera de cada regla vence al crearse; las demás las despierta la anterior al terminar.
            executions.AddRange(rule.Actions.Select((action, position) => FormActionExecution.Create(record.DefinitionId, record.Id,
                ruleSet.Id, rule, action, checked((short)position), createdAtUtc, traceParent)).ToArray());
            planned = true;
        }

        if (planned) await turns.SendTurnAsync(ct);
    }
}
