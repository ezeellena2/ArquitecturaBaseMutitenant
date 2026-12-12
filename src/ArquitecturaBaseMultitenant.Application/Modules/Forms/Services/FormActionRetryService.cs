using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormActionRetryService(IFormActionRepository executions, IFormRecordRepository records,
    FormActionDefinitionResolver definitions, FormActionRetryGuard guard, FormActionPlanBuilder plan,
    FormActionDeliveryHistoryWriter history, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<FormActionRetryService> logger) : IFormActionRetryService
{
    public Task<Result<VersionResponse>> RetryAsync(Guid definitionId, Guid recordId, Guid executionId, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "RetryFormAction", async () =>
        {
            if (await guard.FindActorAsync(ct) is not { } userId)
                return Error.Forbidden("Http.Forbidden", "You do not have permission to retry a form action.");

            var result = await unitOfWork.ExecuteInTransactionAsync<Result<FormActionExecution>>(async token =>
            {
                var record = await records.LockAsync(recordId, token);
                if (record is null || record.DefinitionId != definitionId
                    || await executions.LockAsync(executionId, token) is not { } action || action.RecordId != recordId)
                    return FormRecordErrors.NotFound;
                if (action.Version != version)
                    throw new ConcurrencyConflictException("The action changed since it was read.");
                if (!await CanRetryActionAsync(record, action, token))
                    return FormActionExecutionErrors.NotRetryable;

                var reconcile = action.State == FormActionExecutionState.Uncertain && !FormActionRetryGuard.RebuildsOnRetry(action);
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                await history.RecordRetryAsync(action, recipientId: null, userId, nowUtc, token);
                action.RequestRetry(FormExecutionLastRequestKind.Retry, userId, nowUtc);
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
            if (await guard.FindActorAsync(ct) is not { } userId)
                return Error.Forbidden("Http.Forbidden", "You do not have permission to retry a form action.");
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<FormActionRecipient>>(async token =>
            {
                var candidate = await records.FindAsync(recordId, token);
                if (candidate is null || candidate.DefinitionId != definitionId)
                    return FormRecordErrors.NotFound;
                if (!await guard.LockRecipientsAsync(candidate, token)) return FormActionExecutionErrors.NotRetryable;
                var record = await records.LockAsync(recordId, token);
                if (record is null || record.DefinitionId != definitionId
                    || await executions.LockAsync(executionId, token) is not { } action || action.RecordId != recordId
                    || await executions.LockRecipientAsync(action.Id, recipientId, token) is not { } recipient)
                    return FormRecordErrors.NotFound;
                if (recipient.Version != version)
                    throw new ConcurrencyConflictException("The recipient changed since it was read.");
                if (!FormActionRetryGuard.IsCurrent(record) || record.LocationAccountId != candidate.LocationAccountId
                    || !await guard.IsModuleEnabledAsync(token)
                    || guard.FindChannel(recipient.Channel) is not { } channel)
                    return FormActionExecutionErrors.NotRetryable;
                var delivery = await channel.ReadDeliveryAsync(recipient, token);
                if (!await guard.CanRetryRecipientAsync(recipient, delivery, action, token))
                    return FormActionExecutionErrors.NotRetryable;

                var (_, definition) = await definitions.ResolveAsync(action, record, token);
                var queued = await channel.EnqueueRetryAsync(new FormActionContext(action, record, definition), recipient, token);
                if (queued.IsFailure) return FormActionExecutionErrors.NotRetryable;
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                if (recipient.Channel == FormActionRecipientChannel.WhatsApp)
                    await history.RecordReviewAsync(recipient, delivery, token);
                await history.RecordRetryAsync(action, recipient.Id, userId, nowUtc, token);
                recipient.SetOutboxMessage(queued.Value);
                recipient.UpdateDelivery(FormActionRecipientState.Pending);
                action.RecordRecipientRetry(userId, nowUtc);
                return recipient;
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(saved);
        });

    private async Task<bool> CanRetryActionAsync(FormRecord record, FormActionExecution action, CancellationToken ct)
    {
        if (!FormActionRetryGuard.IsCurrent(record) || !await guard.IsModuleEnabledAsync(ct) || !guard.HasEffect(action.Kind))
            return false;
        if (action.State == FormActionExecutionState.Uncertain || FormActionRetryGuard.IsTechnicalFailure(action)) return true;
        if (!FormActionRetryGuard.IsFailedApproval(action)) return false;
        var definition = await definitions.ResolveMatchingAsync(action, record, ct);
        return await guard.HasApprovalDecidersAsync(record, definition, ct);
    }
}
