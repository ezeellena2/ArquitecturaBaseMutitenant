using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Prepara cada efecto sin una transacción y lo confirma bajo el bloqueo de la respuesta y su ejecución.</summary>
internal sealed class FormActionService(
    IFormActionRepository executions,
    IFormRecordRepository records,
    FormActionDefinitionResolver definitions,
    FormActionModuleGuard module,
    IEnumerable<IFormActionEffect> effects,
    IEnumerable<IFormActionRecipientRetryChannel> recipientChannels,
    FormActionPlanBuilder plan,
    FormActionRoleGuard roles,
    IUnitOfWork unitOfWork,
    IMessageQueue queue,
    ITenantContext tenant,
    ICurrentUser currentUser,
    IPermissionService permissions,
    TimeProvider clock,
    ILogger<FormActionService> logger) : IFormActionService
{
    private static readonly ActivitySource Trace = new(FormActionTracing.SourceName);
    private static readonly TimeSpan ReconciliationDeferredFor = TimeSpan.FromMinutes(15);
    private readonly Dictionary<FormRuleActionKind, IFormActionEffect> _effects = effects.ToDictionary(effect => effect.Kind);
    private readonly Dictionary<FormActionRecipientChannel, IFormActionRecipientRetryChannel> _recipientChannels =
        recipientChannels.ToDictionary(channel => channel.Channel);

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

    public Task<Result<VersionResponse>> RetryAsync(Guid definitionId, Guid recordId, Guid executionId, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "RetryFormAction", async () =>
        {
            if (await RetryActorAsync(ct) is not { } userId)
                return Error.Forbidden("Http.Forbidden", "You do not have permission to retry a form action.");

            var result = await unitOfWork.ExecuteInTransactionAsync<Result<FormActionExecution>>(async token =>
            {
                var record = await records.LockAsync(recordId, token);
                if (record is null || record.DefinitionId != definitionId
                    || await executions.LockAsync(executionId, token) is not { } action || action.RecordId != recordId)
                    return FormRecordErrors.NotFound;
                if (action.Version != version)
                    throw new ConcurrencyConflictException("The action changed since it was read.");
                if (!IsCurrent(record) || !await CanRetryAsync(record, action, token))
                    return FormActionExecutionErrors.NotRetryable;

                var reconcile = action.State == FormActionExecutionState.Uncertain;
                action.RequestRetry(FormExecutionLastRequestKind.Retry, userId, clock.GetUtcNow().UtcDateTime);
                if (reconcile) action.Start();
                await plan.EnqueueAsync(new FormActionReadyRow(action.Id, action.State), token);
                return action;
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(result);
        });

    public Task<Result<VersionResponse>> RetryRecipientAsync(Guid definitionId, Guid recordId, Guid executionId, Guid recipientId,
        uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "RetryFormActionRecipient", async () =>
        {
            if (await RetryActorAsync(ct) is not { } userId)
                return Error.Forbidden("Http.Forbidden", "You do not have permission to retry a form action.");
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<FormActionRecipient>>(async token =>
            {
                var candidate = await records.FindAsync(recordId, token);
                if (candidate is null || candidate.DefinitionId != definitionId)
                    return FormRecordErrors.NotFound;
                if (!await LockRecipientRetryAsync(candidate, token)) return FormActionExecutionErrors.NotRetryable;
                var record = await records.LockAsync(recordId, token);
                if (record is null || record.DefinitionId != definitionId
                    || await executions.LockAsync(executionId, token) is not { } action || action.RecordId != recordId
                    || await executions.LockRecipientAsync(action.Id, recipientId, token) is not { } recipient)
                    return FormRecordErrors.NotFound;
                if (recipient.Version != version)
                    throw new ConcurrencyConflictException("The recipient changed since it was read.");
                if (!IsCurrent(record) || record.LocationAccountId != candidate.LocationAccountId || !HasDestination(recipient)
                    || !await module.IsEnabledAsync(token)
                    || !_recipientChannels.TryGetValue(recipient.Channel, out var channel))
                    return FormActionExecutionErrors.NotRetryable;
                var delivery = await channel.ReadDeliveryAsync(recipient, token);
                if (!CanRetryRecipient(recipient.Channel, delivery))
                    return FormActionExecutionErrors.NotRetryable;

                var (_, definition) = await definitions.ResolveAsync(action, record, token);
                var queued = await channel.EnqueueRetryAsync(new FormActionContext(action, record, definition), recipient, token);
                if (queued.IsFailure) return FormActionExecutionErrors.NotRetryable;
                recipient.SetOutboxMessage(queued.Value);
                recipient.UpdateDelivery(FormActionRecipientState.Pending);
                action.RecordRecipientRetry(userId, clock.GetUtcNow().UtcDateTime);
                return recipient;
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(saved);
        });

    private async Task<Guid?> RetryActorAsync(CancellationToken ct) =>
        currentUser is { UserId: { } userId, Access: Access.Business }
        && await permissions.HasPermissionAsync(userId, Domain.Authorization.Permissions.Forms.RulesManage, ct) ? userId : null;

    private async Task<bool> LockRecipientRetryAsync(FormRecord record, CancellationToken ct)
    {
        if (record.LocationAccountId is null) return true;
        foreach (var channel in _recipientChannels.Values)
            if (!await channel.LockRetryAsync(record, ct)) return false;
        return true;
    }

    private static bool CanRetryRecipient(FormActionRecipientChannel channel, FormActionRecipientDeliveryRow delivery) =>
        delivery.State switch
        {
            FormActionRecipientState.Failed =>
                delivery.FailureCode is "WindowClosed" or "TemplateUnavailable" or "NoConversation" or "SendFailed"
                || (channel == FormActionRecipientChannel.Email && FormActionEmailDelivery.IsRetryableFailure(delivery.FailureCode)),
            FormActionRecipientState.Unconfirmed => channel == FormActionRecipientChannel.Email || delivery.ReviewedAtUtc.HasValue,
            _ => false,
        };

    private static bool HasDestination(FormActionRecipient recipient) => recipient.Kind switch
    {
        FormActionRecipientKind.Member => recipient.UserId.HasValue,
        FormActionRecipientKind.Contact => recipient.ContactId.HasValue,
        FormActionRecipientKind.Address => recipient.Address is not null,
        _ => false,
    };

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
        if (IsCurrent(record) && await LoadActionAsync(execution, record, ct) is { } action)
        {
            var context = new FormActionContext(execution, record, action);
            prepared = reconcile ? await effect.ReconcileAsync(context, ct) : await effect.PrepareAsync(context, ct);
        }

        return await CommitAsync(execution, record.Version, prepared, reconcile, ct);
    }

    private async Task<FormRuleAction?> LoadActionAsync(FormActionExecution execution, FormRecord record, CancellationToken ct)
    {
        var (rule, action) = await definitions.ResolveAsync(execution, record, ct);
        var version = await records.GetVersionAsync(record.VersionId, ct)
            ?? throw new InvalidOperationException("The execution refers to a missing sealed form.");
        var conditions = FormActionConditionsPolicy.Prepare(rule, version);
        return conditions is not null && await executions.MatchesAsync(record.Id, conditions, ct) ? action : null;
    }

    private async Task<bool> CanRetryAsync(FormRecord record, FormActionExecution action, CancellationToken ct)
    {
        if (!_effects.ContainsKey(action.Kind) || !await module.IsEnabledAsync(ct))
            return false;
        if (action.State == FormActionExecutionState.Uncertain) return true;
        if (action.State != FormActionExecutionState.Failed || action.FailureCode != "RoleWithoutMembers"
            || await LoadActionAsync(action, record, ct) is not { Kind: FormRuleActionKind.RequestApproval, RoleId: { } roleId } rule)
            return false;
        return await roles.ApprovalFailureAsync(roleId, record, rule.SubmitterMayDecide == true, ct) is null;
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
                if (IsCurrent(record) && record.Version != recordVersion)
                {
                    await plan.EnqueueAsync(new FormActionReadyRow(action.Id, action.State), token);
                    return false;
                }
                if (await executions.HasUnfinishedPredecessorAsync(action, token))
                    return false;

                var outcome = FormActionOutcome.NotApplicable;
                if (IsCurrent(record) && prepared is not null)
                {
                    status = FormActionCommitStatus.Unknown;
                    outcome = await prepared.ApplyAsync(record, action, token);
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
                await queue.SendAsync(new ReconcileFormAction(tenant.RequiredTenantId, action.Id),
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

            if (!IsCurrent(record))
                action.Skip();
            else if (reconcile)
                action.MarkUncertain();
            else
                action.Fail("ExecutionFailed");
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
        queue.SendAsync(new ReconcileFormAction(tenant.RequiredTenantId, executionId), ReconciliationDeferredFor, ct);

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
