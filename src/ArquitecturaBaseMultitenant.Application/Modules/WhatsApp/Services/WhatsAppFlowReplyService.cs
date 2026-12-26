using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Orquesta en fases con una única UoW cada una la recepción y el cierre de respuestas <c>interactive.nfm_reply</c> en WhatsApp (E14, §6.7 y §16),
/// sin exponer nunca el <c>flow_token</c> ni los valores en registros de diagnóstico.
/// </summary>
internal sealed partial class WhatsAppFlowReplyService(
    IWhatsAppMessageRepository messages,
    IWhatsAppFlowSessionRepository sessions,
    WhatsAppFlowReplyClaimWriter claimWriter,
    WhatsAppFlowReplyCompletionWriter completion,
    WhatsAppModulePolicy module,
    WhatsAppInboundRetryWriter inbound,
    WhatsAppLiveNoticeIssuer liveNotices,
    WhatsAppFlowReplyRetryWriter retries,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<WhatsAppFlowReplyService> logger) : IWhatsAppFlowReplyService
{
    private const string FieldLabelMetadataKey = "fieldLabel";
    internal const int OfferCleanupBatchSize = 100;

    public Task<Result<WhatsAppFlowReplyClaimResult>> ClaimAsync(WhatsAppInboundClaim claim, CancellationToken ct) =>
        OperationLog.RunAsync<WhatsAppFlowReplyClaimResult>(logger, clock, "ClaimWhatsAppFlowReply", async () =>
        {
            ArgumentNullException.ThrowIfNull(claim);
            var postpone = claim.OrganizationId is { } orgId && !await module.IsEnabledAsync(orgId, ct);
            var pause = await inbound.FindPauseAsync(claim, ct);

            return await unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                if (claim.OrganizationId is not { } organizationId)
                {
                    var platformMsg = await messages.GetForUpdateAsync(claim.MessageId, c);
                    platformMsg?.Complete(claim.LeaseId, clock.GetUtcNow().UtcDateTime);
                    return Result.Success(WhatsAppFlowReplyClaimResult.NoOp);
                }

                if (postpone && await inbound.PostponeIfDisabledAsync(claim, c))
                    return Result.Success(WhatsAppFlowReplyClaimResult.NoOp);
                if (pause is { } wait)
                {
                    await inbound.PostponePausedAsync(claim, wait, c);
                    return Result.Success(WhatsAppFlowReplyClaimResult.NoOp);
                }

                var claimed = await claimWriter.WriteClaimAsync(claim, organizationId, inbound, completion, c);
                if (claimed is { IsSuccess: true, Value.IsClosed: true }) await completion.ReleaseAsync(claim.MessageId, clock.GetUtcNow().UtcDateTime, c);
                return claimed;
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result> CompleteAsync(
        WhatsAppPendingFlowCapture pending,
        Result<StructuredRecordReceipt> captureResult,
        CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "CompleteWhatsAppFlowReply", async () =>
        {
            ArgumentNullException.ThrowIfNull(pending);
            var outcome = await unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                var message = await messages.GetForUpdateAsync(pending.Claim.MessageId, c);
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                if (message is null || message.ProcessedAtUtc is not null)
                {
                    return Result.Success();
                }

                if (message.LeaseId != pending.Claim.LeaseId || message.LeaseUntilUtc <= nowUtc)
                {
                    return WhatsAppErrors.LeaseExpired;
                }

                var session = await sessions.GetForUpdateAsync(pending.SessionId, c);
                if (session is not null && session.ResponseMessageId == pending.ChatMessageId
                    && session.State is WhatsAppFlowSessionState.Pending or WhatsAppFlowSessionState.Receiving)
                {
                    if (captureResult.IsSuccess)
                    {
                        await completion.CompleteAsync(pending, session, captureResult.Value, nowUtc, c);
                    }
                    else
                    {
                        var fieldLabel = captureResult.Error.Metadata?.GetValueOrDefault(FieldLabelMetadataKey) as string;
                        session.Reject(pending.ChatMessageId, captureResult.Error.Code, fieldLabel);
                    }
                }

                if (session is not null)
                    await liveNotices.OrganizationAsync([pending.ConversationId], c);

                if (!message.Complete(pending.Claim.LeaseId, nowUtc))
                {
                    return WhatsAppErrors.LeaseExpired;
                }

                await completion.ReleaseAsync(message.Id, nowUtc, c);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);

            if (outcome.IsSuccess)
            {
                if (captureResult.IsSuccess)
                {
                    LogReplyCompleted(logger, pending.SessionId, captureResult.Value.RecordId);
                }
                else
                {
                    LogReplyRejected(logger, pending.SessionId, captureResult.Error.Code);
                }
            }

            return outcome;
        });

    public Task<Result> FailAsync(WhatsAppInboundClaim claim, CancellationToken ct, Error? error = null) =>
        OperationLog.RunAsync(logger, clock, "FailWhatsAppFlowReply", async () =>
        {
            ArgumentNullException.ThrowIfNull(claim);
            // Si la organización se quedó sin sus datos a la mitad, no fue un intento.
            var pause = await inbound.FindPauseAsync(claim, ct);
            var result = await unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                if (pause is { } wait)
                {
                    await inbound.PostponePausedAsync(claim, wait, c);
                    return Result.Success(false);
                }
                var exhausted = await retries.WriteAsync(claim, error, c);
                if (exhausted is { IsSuccess: true, Value: true } && claim.OrganizationId is not null) await completion.ReleaseAsync(claim.MessageId, clock.GetUtcNow().UtcDateTime, c);
                return exhausted;
            }, CommitPolicy.OnSuccess, ct);

            if (result.IsSuccess && result.Value)
            {
                LogReplyExhausted(logger, claim.MessageId);
            }

            return result.IsSuccess ? Result.Success() : result.Error;
        });

    public Task<Result<IReadOnlyList<Guid>>> ListOrganizationsWithExpiredOffersAsync(CancellationToken ct) =>
        OperationLog.RunQuietAsync<IReadOnlyList<Guid>>(logger, clock, "DiscoverExpiredWhatsAppFlowOffers", async () =>
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            return Result.Success(await sessions.ListOrganizationIdsWithExpiredOffersAsync(nowUtc, ct));
        });

    public Task<Result<RetentionBatch>> ClearExpiredOffersAsync(RetentionCursor? after, CancellationToken ct) =>
        OperationLog.RunAsync<RetentionBatch>(logger, clock, "ClearExpiredWhatsAppFlowOffers", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<RetentionBatch>>(async c =>
            {
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                var (expired, next) = await sessions.LockExpiredOffersAsync(nowUtc, after, OfferCleanupBatchSize, c);
                foreach (var session in expired) session.ClearOffer();
                return Result.Success(new RetentionBatch(expired.Count, next));
            }, CommitPolicy.OnSuccess, ct));

    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp Flow session {SessionId} captured record {RecordId}.")]
    private static partial void LogReplyCompleted(ILogger logger, Guid sessionId, Guid recordId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp Flow session {SessionId} rejected with {ErrorCode}.")]
    private static partial void LogReplyRejected(ILogger logger, Guid sessionId, string errorCode);

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp Flow reply message {MessageId} exhausted technical retries and was marked rejected.")]
    private static partial void LogReplyExhausted(ILogger logger, Guid messageId);
}
