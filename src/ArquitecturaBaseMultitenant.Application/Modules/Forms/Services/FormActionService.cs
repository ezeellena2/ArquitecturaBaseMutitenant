using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Prepara cada efecto sin una transacción y lo confirma bajo el bloqueo de la respuesta y su ejecución.</summary>
internal sealed class FormActionService(
    IFormActionRepository executions,
    IFormRecordRepository records,
    FormActionDefinitionResolver definitions,
    FormActionModuleGuard module,
    IEnumerable<IFormActionEffect> effects,
    FormActionPlanBuilder plan,
    IUnitOfWork unitOfWork,
    ITenantContext tenant,
    TimeProvider clock,
    ILogger<FormActionService> logger) : IFormActionService
{
    private static readonly ActivitySource Trace = new(FormActionTracing.SourceName);
    private static readonly TimeSpan ReconciliationDeferredFor = TimeSpan.FromMinutes(15);
    private readonly Dictionary<FormRuleActionKind, IFormActionEffect> _effects = effects.ToDictionary(effect => effect.Kind);

    public Task<Result> ConsumeAsync(ExecuteFormAction message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, nameof(ExecuteFormAction),
            () => RunAsync(message.TenantId, message.ExecutionId, reconcile: false, ct));

    public Task<Result> ConsumeAsync(ReconcileFormAction message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, nameof(ReconcileFormAction),
            () => RunAsync(message.TenantId, message.ExecutionId, reconcile: true, ct));

    public Task GiveUpAsync(ExecuteFormAction message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "FailFormAction",
            () => GiveUpAsync(message.TenantId, message.ExecutionId, reconcile: false, ct));

    public Task GiveUpAsync(ReconcileFormAction message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HoldFormAction",
            () => GiveUpAsync(message.TenantId, message.ExecutionId, reconcile: true, ct));

    public Task<Result> EnqueueRescueAsync(DateTime createdBeforeUtc, int limit, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RescueFormActions", async () =>
        {
            if (_effects.Count == 0 || !await module.IsEnabledAsync(ct))
                return Result.Success();
            var ready = await executions.ListReadyAsync(createdBeforeUtc, _effects.Keys, limit, ct);
            if (ready.Count == 0) return Result.Success();

            return await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                foreach (var action in ready)
                    await plan.EnqueueAsync(action, token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    private async Task<Result> RunAsync(Guid? tenantId, Guid executionId, bool reconcile, CancellationToken ct)
    {
        if (tenantId is null || tenantId != tenant.TenantId
            || await executions.FindAsync(executionId, ct) is not { } execution
            || execution.State != ExpectedState(reconcile))
            return Result.Success();
        if (!await module.IsEnabledAsync(ct) || !_effects.TryGetValue(execution.Kind, out var effect))
            return reconcile ? await DeferReconciliationAsync(execution.Id, ct) : Result.Success();
        if (await executions.HasUnfinishedPredecessorAsync(execution, ct)
            || await records.FindAsync(execution.RecordId, ct) is not { } record)
            return Result.Success();

        using var activity = OpenActivity(execution);
        IFormPreparedAction? prepared = null;
        if (IsCurrent(record) && await definitions.ResolveMatchingAsync(execution, record, ct) is { } action)
        {
            var context = new FormActionContext(execution, record, action);
            prepared = reconcile ? await effect.ReconcileAsync(context, ct) : await effect.PrepareAsync(context, ct);
        }
        else if (!IsCurrent(record) && reconcile)
        {
            // Una respuesta anulada o corregida no vuelve a correr nada, pero lo que ya pudo salir se consulta antes de cerrarla.
            var (_, sealedAction) = await definitions.ResolveAsync(execution, record, ct);
            prepared = await effect.ReconcileAsync(new FormActionContext(execution, record, sealedAction), ct);
        }

        return await CommitAsync(execution, record.Version, prepared, reconcile, ct);
    }

    private async Task<Result> CommitAsync(FormActionExecution candidate, uint recordVersion, IFormPreparedAction? prepared, bool reconcile,
        CancellationToken ct)
    {
        var status = FormActionCommitStatus.NotApplied;
        try
        {
            var result = await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async token =>
            {
                if (prepared is not null) await prepared.LockAsync(token);
                // La corrección, anulación y decisión también toman la respuesta antes de sus trabajos.
                var record = await records.LockAsync(candidate.RecordId, token);
                var action = await executions.LockAsync(candidate.Id, token);
                if (record is null || action is null || action.Version != candidate.Version || action.State != ExpectedState(reconcile))
                    return false;
                if (!await module.IsEnabledAsync(token))
                {
                    if (reconcile) await EnqueueDeferredReconciliationAsync(action.Id, token);
                    return false;
                }
                if ((IsCurrent(record) || reconcile) && record.Version != recordVersion)
                {
                    await plan.EnqueueAsync(new FormActionReadyRow(action.Id, action.State), token);
                    return false;
                }
                if (await executions.HasUnfinishedPredecessorAsync(action, token))
                    return false;

                var outcome = FormActionOutcome.NotApplicable;
                if ((IsCurrent(record) || reconcile) && prepared is not null)
                {
                    status = FormActionCommitStatus.Unknown;
                    outcome = await prepared.ApplyAsync(record, action, token);
                    // De una respuesta que ya no está vigente solo cuenta lo que quedó hecho; lo demás no aplica.
                    if (!IsCurrent(record) && outcome.State != FormActionExecutionState.Done) outcome = FormActionOutcome.NotApplicable;
                }
                await RecordOutcomeAsync(action, outcome, reconcile, token);
                return status == FormActionCommitStatus.Unknown;
            }, CommitPolicy.OnSuccess, ct);
            status = result.IsSuccess && result.Value ? FormActionCommitStatus.Applied : FormActionCommitStatus.NotApplied;
            return result;
        }
        finally
        {
            if (prepared is not null) await prepared.FinishAsync(status);
        }
    }

    private async Task RecordOutcomeAsync(FormActionExecution action, FormActionOutcome outcome, bool reconcile, CancellationToken ct)
    {
        switch (outcome.State)
        {
            case FormActionExecutionState.NotApplicable:
                action.Skip(outcome.FailureCode);
                break;
            case FormActionExecutionState.Done:
                action.Complete();
                break;
            case FormActionExecutionState.Failed when outcome.FailureCode is { } code:
                action.Fail(code);
                break;
            case FormActionExecutionState.Uncertain when reconcile:
                // Se reintenta la consulta de evidencia, nunca el efecto original.
                throw new FormActionReconciliationPendingException();
            case FormActionExecutionState.Uncertain:
                action.Start();
                await plan.EnqueueReconciliationAsync(action.Id,
                    FormsQueuedMessageContributor.FormActionFirstReconciliationDelay, ct);
                return;
            default:
                throw new InvalidOperationException("The prepared form action returned an invalid outcome.");
        }
        await ContinueAsync(action, ct);
    }

    private async Task<Result> GiveUpAsync(Guid? tenantId, Guid executionId, bool reconcile, CancellationToken ct)
    {
        if (tenantId is null || tenantId != tenant.TenantId
            || await executions.FindAsync(executionId, ct) is not { } candidate
            || candidate.State != ExpectedState(reconcile))
            return Result.Success();
        if (!await module.IsEnabledAsync(ct))
            return reconcile ? await DeferReconciliationAsync(candidate.Id, ct) : Result.Success();
        // La consulta de una respuesta anulada o corregida termina con lo que encuentra: hecho si salió, «No aplica» si no.
        if (reconcile && await records.FindAsync(candidate.RecordId, ct) is { } current && !IsCurrent(current))
            return await RunAsync(tenantId, executionId, reconcile: true, ct);
        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var record = await records.LockAsync(candidate.RecordId, token);
            var action = await executions.LockAsync(candidate.Id, token);
            if (record is null || action is null || action.State != ExpectedState(reconcile) || action.Version != candidate.Version)
                return Result.Success();
            if (!await module.IsEnabledAsync(token))
            {
                if (reconcile) await EnqueueDeferredReconciliationAsync(action.Id, token);
                return Result.Success();
            }

            if (!IsCurrent(record) && reconcile)
            {
                // Se anuló o corrigió recién: se vuelve a consultar en lugar de cerrarla sin mirar.
                await plan.EnqueueAsync(new FormActionReadyRow(action.Id, action.State), token);
                return Result.Success();
            }
            if (!IsCurrent(record))
                action.Skip();
            else if (reconcile)
                action.MarkUncertain();
            else
                action.Fail(FormActionRetryGuard.ExecutionFailedCode);
            await ContinueAsync(action, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
    }

    private async Task ContinueAsync(FormActionExecution action, CancellationToken ct)
    {
        if (action.Unresolved && action.StallNoticedAtUtc is null)
            await plan.EnqueueAsync(new FormActionReadyRow(action.Id, action.State), ct);
        if (await executions.FindNextAsync(action, ct) is { } nextId)
            await plan.EnqueueAsync(new FormActionReadyRow(nextId, FormActionExecutionState.Pending), ct);
    }

    private Task<Result> DeferReconciliationAsync(Guid executionId, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await EnqueueDeferredReconciliationAsync(executionId, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

    private Task EnqueueDeferredReconciliationAsync(Guid executionId, CancellationToken ct) =>
        plan.EnqueueReconciliationAsync(executionId, ReconciliationDeferredFor, ct);

    private static bool IsCurrent(FormRecord record) => record.SupersededAtUtc is null && record.VoidedAtUtc is null;

    private static FormActionExecutionState ExpectedState(bool reconcile) =>
        reconcile ? FormActionExecutionState.InProgress : FormActionExecutionState.Pending;

    private static Activity? OpenActivity(FormActionExecution action)
    {
        var parent = ActivityContext.TryParse(action.TraceParent, null, out var context) ? context : default;
        var activity = Trace.StartActivity(nameof(ExecuteFormAction), ActivityKind.Consumer, parent);
        activity?.SetTag("forms.execution.id", action.Id.ToString("D"));
        activity?.SetTag("forms.action.kind", action.Kind.ToString());
        return activity;
    }

    private sealed class FormActionReconciliationPendingException() : Exception("The form action outcome is still uncertain.");
}
