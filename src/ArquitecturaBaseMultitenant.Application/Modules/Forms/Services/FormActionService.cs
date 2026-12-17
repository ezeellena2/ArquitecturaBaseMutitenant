using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// El trabajo del turno de cada organización para las acciones de sus respuestas (ADR 0080, KAN-700). El turno común reclama de
/// a una fila vencida y este servicio hace lo que su estado pide: una pendiente se ejecuta (el efecto se prepara sin transacción
/// y se confirma bajo el bloqueo de la respuesta y su ejecución), una «En curso» se consulta sin repetir el efecto, con sus
/// esperas largas anotadas en la fila, y una frenada avisa una vez a quien cargó la respuesta. Cada camino deja en la fila su
/// próxima vez, o la saca de lo pendiente: la fila nunca queda reclamada sin motivo.
/// </summary>
internal sealed class FormActionService(
    IFormActionRepository executions,
    IFormRecordRepository records,
    FormActionDefinitionResolver definitions,
    FormActionModuleGuard module,
    IEnumerable<IFormActionEffect> effects,
    FormActionTurnWriter plan,
    FormActionStallNotifier stalls,
    ITenantContext tenant,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<FormActionService> logger) : IFormActionService
{
    private static readonly ActivitySource Trace = new(FormActionTracing.SourceName);

    /// <summary>Cuánto espera una consulta con el módulo apagado o su respuesta todavía frenada, sin contar una falla.</summary>
    internal static readonly TimeSpan ReconciliationDeferredFor = TimeSpan.FromMinutes(15);

    private readonly Dictionary<FormRuleActionKind, IFormActionEffect> _effects = effects.ToDictionary(effect => effect.Kind);

    private DateTime NowUtc => clock.GetUtcNow().UtcDateTime;

    public Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "ClaimFormAction", async () =>
        {
            if (tenant.TenantId is null) return null;
            var claimed = await unitOfWork.ExecuteInTransactionAsync(async c =>
                Result.Success(await executions.ClaimNextDueAsync(nowUtc, claimedUntilUtc, c)), CommitPolicy.OnSuccess, ct);
            return claimed.Value;
        });

    public Task<OrganizationTurnItemOutcome> ProcessAsync(ExecuteFormAction turn, OrganizationTurnItem item, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, nameof(ExecuteFormAction), async () =>
        {
            if (!Owns(turn) || await executions.FindAsync(item.Id, ct) is not { } execution)
                return OrganizationTurnItemOutcome.Done;
            switch (execution.State)
            {
                case FormActionExecutionState.Pending:
                    await RunAsync(execution, reconcile: false, ct);
                    break;
                case FormActionExecutionState.InProgress:
                    // Si sigue en duda o la consulta falla, lanza: el turno anota la falla y la vuelve a consultar más tarde.
                    await RunAsync(execution, reconcile: true, ct);
                    break;
                default:
                    await NotifyStallAsync(execution, ct);
                    break;
            }

            return OrganizationTurnItemOutcome.Done;
        });

    /// <summary>
    /// Anota la falla de la etapa en curso. Una consulta en duda sigue sus propias esperas
    /// (<see cref="FormsQueuedMessageContributor.ReconciliationDelays"/>), contadas en la fila; las demás etapas, las del turno.
    /// Agotadas, la ejecución falla o queda «En duda».
    /// </summary>
    public Task RecordRetryAsync(ExecuteFormAction turn, OrganizationTurnItem item, DateTime? nextAttemptAtUtc, CancellationToken ct) =>
        OperationLog.RunQuietAsync(logger, clock, "RetryFormAction", async () =>
        {
            if (!Owns(turn) || await executions.FindAsync(item.Id, ct) is not { } candidate) return Result.Success();
            var reconciliations = FormsQueuedMessageContributor.ReconciliationDelays;
            var next = candidate.State != FormActionExecutionState.InProgress ? nextAttemptAtUtc
                : candidate.Attempts < reconciliations.Count ? NowUtc + reconciliations[candidate.Attempts]
                : null;
            if (next is not { } atUtc) return await GiveUpAsync(candidate, ct);
            return await unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                if (await executions.LockAsync(item.Id, c) is { } action && action.Version == candidate.Version)
                    action.ScheduleRetry(atUtc);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    public async Task<TimeSpan?> RequeueIfPendingAsync(ExecuteFormAction turn, Guid turnId, Func<DateTime, TimeSpan> delayUntil, CancellationToken ct)
    {
        TimeSpan? delay = null;
        var (_, sent) = await SendTurnAsync("RequeueFormActionTurn", async c =>
        {
            if (!await plan.TryReleaseForHandoffAsync(turn, turnId, c)) return null;
            if (!Owns(turn) || await executions.FindNextDueAtUtcAsync(c) is not { } dueAtUtc) return null;
            delay = delayUntil(dueAtUtc);
            return await plan.SendTurnAsync(c, delay);
        }, ct);
        return sent ? delay : null;
    }

    public async Task<Result> ResumeTurnAsync(DateTime readyBeforeUtc, int limit, CancellationToken ct)
    {
        if (_effects.Count == 0 || tenant.TenantId is null || !await module.IsEnabledAsync(ct)) return Result.Success();
        var dormant = await executions.ListDormantReadyAsync(readyBeforeUtc, _effects.Keys, limit, ct);
        var (result, _) = await SendTurnAsync("ResumeFormActionTurn", async c =>
        {
            if (dormant.Count > 0 && await plan.WakeDormantAsync(dormant, c) is { } woken) return woken;
            return await executions.FindNextDueAtUtcAsync(c) is { } dueAtUtc ? await plan.SendTurnAsync(c, Wait(dueAtUtc)) : null;
        }, ct);
        return result;
    }

    // Un sobre por ejecución de la versión anterior (ADR 0060): solo despierta la fila; el turno hace lo que su estado pida.
    public Task<Result> ConsumeAsync(ReconcileFormAction message, CancellationToken ct) =>
        WakeLegacyAsync(nameof(ReconcileFormAction), message.TenantId, message.ExecutionId, ct);

    public Task<Result> ConsumeAsync(NotifyStalledFormAction message, CancellationToken ct) =>
        WakeLegacyAsync(nameof(NotifyStalledFormAction), message.TenantId, message.ExecutionId, ct);

    private async Task<Result> WakeLegacyAsync(string operation, Guid? tenantId, Guid executionId, CancellationToken ct)
    {
        var (result, _) = await SendTurnAsync(operation, async c =>
            tenantId is not null && tenantId == tenant.TenantId && await executions.LockAsync(executionId, c) is { } action
                ? await plan.WakeAsync(action, c)
                : null, ct);
        return result;
    }

    private async Task RunAsync(FormActionExecution execution, bool reconcile, CancellationToken ct)
    {
        if (!await module.IsEnabledAsync(ct) || !_effects.TryGetValue(execution.Kind, out var effect)
            || await records.FindAsync(execution.RecordId, ct) is not { } record)
        {
            await ChangeIfUnchangedAsync(execution, Park, ct);
            return;
        }

        if (await executions.HasUnfinishedPredecessorAsync(execution, ct))
        {
            await WaitForPredecessorAsync(execution, ct);
            return;
        }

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

        await CommitAsync(execution, record.Version, prepared, reconcile, ct);
    }

    private async Task<Result<bool>> CommitAsync(FormActionExecution candidate, uint recordVersion, IFormPreparedAction? prepared,
        bool reconcile, CancellationToken ct)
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
                if (!await CanApplyAsync(record, action, recordVersion, reconcile, token))
                    return false;

                action.Settle();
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

    /// <summary>
    /// Bajo el bloqueo: si algo cambió desde que se preparó el efecto, deja la fila con su próxima vez y no aplica nada.
    /// </summary>
    private async Task<bool> CanApplyAsync(FormRecord record, FormActionExecution action, uint recordVersion, bool reconcile,
        CancellationToken ct)
    {
        if (!await module.IsEnabledAsync(ct))
        {
            Park(action);
            return false;
        }
        if ((IsCurrent(record) || reconcile) && record.Version != recordVersion)
        {
            // La respuesta cambió mientras se preparaba: se vuelve a preparar con lo de ahora.
            action.Wake(NowUtc);
            return false;
        }
        if (await executions.HasUnfinishedPredecessorAsync(action, ct))
        {
            Park(action);
            return false;
        }
        return true;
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
                // Se reintenta la consulta de evidencia, nunca el efecto original: lo que escribió esta vuelta se descarta.
                throw new FormActionReconciliationPendingException();
            case FormActionExecutionState.Uncertain:
                action.Start();
                action.Wake(NowUtc + FormsQueuedMessageContributor.FormActionFirstReconciliationDelay);
                return;
            default:
                throw new InvalidOperationException("The prepared form action returned an invalid outcome.");
        }
        await ContinueAsync(action, ct);
    }

    /// <summary>Agotó sus reintentos: falla la ejecución, o deja «En duda» la consulta. La siguiente de la regla sigue igual que si terminara.</summary>
    private async Task<Result> GiveUpAsync(FormActionExecution candidate, CancellationToken ct) =>
        candidate.State switch
        {
            FormActionExecutionState.Pending => await GiveUpAsync(candidate, reconcile: false, ct),
            FormActionExecutionState.InProgress => await GiveUpAsync(candidate, reconcile: true, ct),
            // El aviso no se pudo encolar: sale de lo pendiente y el rescate lo vuelve a intentar más tarde.
            _ => await ChangeIfUnchangedAsync(candidate, action => action.Settle(), ct),
        };

    private async Task<Result> GiveUpAsync(FormActionExecution candidate, bool reconcile, CancellationToken ct)
    {
        if (!await module.IsEnabledAsync(ct))
            return await ChangeIfUnchangedAsync(candidate, Park, ct);
        // La consulta de una respuesta anulada o corregida termina con lo que encuentra: hecho si salió, «No aplica» si no.
        if (reconcile && await records.FindAsync(candidate.RecordId, ct) is { } current && !IsCurrent(current))
        {
            await RunAsync(candidate, reconcile: true, ct);
            return Result.Success();
        }
        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var record = await records.LockAsync(candidate.RecordId, token);
            var action = await executions.LockAsync(candidate.Id, token);
            if (record is null || action is null || action.State != ExpectedState(reconcile) || action.Version != candidate.Version)
                return Result.Success();
            if (!await module.IsEnabledAsync(token))
            {
                Park(action);
                return Result.Success();
            }

            if (!IsCurrent(record) && reconcile)
            {
                // Se anuló o corrigió recién: se vuelve a consultar en lugar de cerrarla sin mirar.
                action.Wake(NowUtc);
                return Result.Success();
            }
            action.Settle();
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

    /// <summary>Una frenada avisa una vez a quien cargó la respuesta; sin nada que avisar, sale de lo pendiente.</summary>
    private async Task NotifyStallAsync(FormActionExecution execution, CancellationToken ct)
    {
        if (execution.StallNoticedAtUtc is not null || !await IsUnresolvedAsync(execution, ct) || !await module.IsEnabledAsync(ct)
            || await records.FindAsync(execution.RecordId, ct) is not { SupersededAtUtc: null, VoidedAtUtc: null } record)
        {
            await ChangeIfUnchangedAsync(execution, action => action.Settle(), ct);
            return;
        }

        var notice = await stalls.PrepareAsync(execution.Id, record, ct);
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var currentRecord = await records.LockAsync(record.Id, token);
            // Si la fila cambió (un reintento, el aviso de otra vuelta), quien la cambió dejó su próxima vez.
            if (await executions.LockAsync(execution.Id, token) is not { } current || current.Version != execution.Version)
                return Result.Success();
            current.Settle();
            if (currentRecord is not { SupersededAtUtc: null, VoidedAtUtc: null } || current.StallNoticedAtUtc is not null
                || !await IsUnresolvedAsync(current, token) || !await module.IsEnabledAsync(token))
                return Result.Success();

            await stalls.SendAsync(notice, currentRecord, token);
            current.MarkStallNoticed(NowUtc);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
    }

    private async Task ContinueAsync(FormActionExecution action, CancellationToken ct)
    {
        if (action.Unresolved && action.StallNoticedAtUtc is null)
            action.Wake(NowUtc);
        if (await executions.FindNextAsync(action, ct) is { } nextId)
            await plan.WakeAsync(nextId, ct);
    }

    /// <summary>
    /// Espera a la anterior de su regla. Bajo el bloqueo de la respuesta, el mismo que toma la anterior al terminar y despertar a
    /// esta: si ya terminó, vuelve a vencer ya; si no, sale de lo pendiente y la despierta ella.
    /// </summary>
    private Task<Result> WaitForPredecessorAsync(FormActionExecution candidate, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await records.LockAsync(candidate.RecordId, token);
            if (await executions.LockAsync(candidate.Id, token) is not { } action || action.Version != candidate.Version)
                return Result.Success();
            if (await executions.HasUnfinishedPredecessorAsync(action, token)) Park(action);
            else action.Wake(NowUtc);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

    /// <summary>Cambia la próxima vez de la fila solo si nadie la tocó desde que se leyó; si la tocaron, quien lo hizo dejó la suya.</summary>
    private Task<Result> ChangeIfUnchangedAsync(FormActionExecution candidate, Action<FormActionExecution> change, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            if (await executions.LockAsync(candidate.Id, token) is { } action && action.Version == candidate.Version)
                change(action);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

    /// <summary>
    /// Sin poder correr ahora (módulo apagado, sin efecto, la anterior sin terminar): una pendiente sale de lo pendiente (la
    /// despierta la anterior, o el rescate cuando el módulo vuelve) y una consulta espera <see cref="ReconciliationDeferredFor"/>.
    /// </summary>
    private void Park(FormActionExecution action)
    {
        if (action.State == FormActionExecutionState.InProgress) action.Postpone(NowUtc + ReconciliationDeferredFor);
        else action.Settle();
    }

    /// <summary>
    /// Encola el turno que arma <paramref name="send"/> en su propia transacción; si no se confirma, suelta la marca que tomó
    /// para que el rescate no espere a que venza. Sent dice si el turno quedó en la cola.
    /// </summary>
    private async Task<(Result Result, bool Sent)> SendTurnAsync(string operation, Func<CancellationToken, Task<ExecuteFormAction?>> send,
        CancellationToken ct)
    {
        ExecuteFormAction? sent = null;
        var committed = false;
        try
        {
            var result = await OperationLog.RunAsync(logger, clock, operation, () => unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                sent = await send(c);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));
            committed = result.IsSuccess;
            return (result, committed && sent is not null);
        }
        finally
        {
            if (!committed && sent is not null) await plan.ReleaseAsync(sent);
        }
    }

    private async Task<bool> IsUnresolvedAsync(FormActionExecution action, CancellationToken ct) =>
        action.Unresolved || await executions.HasUnresolvedRecipientsAsync(action.Id, ct);

    private bool Owns(ExecuteFormAction turn) => turn.TenantId is { } tenantId && tenantId == tenant.TenantId;

    private TimeSpan Wait(DateTime dueAtUtc)
    {
        var wait = dueAtUtc - NowUtc;
        return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
    }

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
