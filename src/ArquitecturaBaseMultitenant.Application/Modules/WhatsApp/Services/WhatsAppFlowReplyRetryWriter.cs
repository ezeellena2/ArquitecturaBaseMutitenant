using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Reprograma la entrada con su señal y cierra la sesión de Flow si agotó sus intentos.</summary>
internal sealed class WhatsAppFlowReplyRetryWriter(
    IWhatsAppMessageRepository messages,
    WhatsAppFlowReplyClaimWriter claims,
    WhatsAppLiveNoticeIssuer notices,
    WhatsAppInboundRetryWriter inbound,
    TimeProvider clock)
{
    public async Task<Result<bool>> WriteAsync(WhatsAppInboundClaim claim, Error? error, CancellationToken ct)
    {
        var message = await messages.GetForUpdateAsync(claim.MessageId, ct);
        if (message is null || message.ProcessedAtUtc is not null || message.LeaseId != claim.LeaseId)
            return Result.Success(false);

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (claim.OrganizationId is not null
            && await claims.FindReceivingSessionAsync(message, ct) is { } receiving)
        {
            if (message.LeaseUntilUtc <= nowUtc) return Result.Success(false);
            return Result.Success(await RetryFilesAsync(message, claim, receiving, nowUtc, error, ct));
        }

        var exhausted = message.Attempts > WhatsAppFlowReplySchedule.MinRetriesBeforeReject
            && (nowUtc - message.ReceivedAtUtc) >= WhatsAppFlowReplySchedule.MinTechnicalWindow;
        TimeSpan? next = exhausted ? null : WhatsAppFlowReplySchedule.NextDelay(message.Attempts);
        if (!await inbound.RescheduleFlowAsync(message, claim.LeaseId, nowUtc, next, WhatsAppMessageStatus.Failed, ct))
            return Result.Success(false);

        if (exhausted && claim.OrganizationId is { } owner
            && await claims.RejectExhaustedSessionAsync(message, owner, nowUtc, ct) is { } chatId)
            await notices.OrganizationAsync([chatId], ct);

        return Result.Success(exhausted);
    }

    private async Task<bool> RetryFilesAsync(WhatsAppMessage message, WhatsAppInboundClaim claim,
        WhatsAppFlowSession session, DateTime nowUtc, Error? error, CancellationToken ct)
    {
        var next = WhatsAppFlowReplySchedule.NextFileDelay(message.Attempts, nowUtc - message.ReceivedAtUtc);
        if (!await inbound.RescheduleFlowAsync(message, claim.LeaseId, nowUtc, next, WhatsAppMessageStatus.Failed, ct)) return false;

        if (next is null)
        {
            var fieldLabel = error?.Metadata?.GetValueOrDefault("fieldLabel") as string;
            var code = error?.Code == StructuredAnswerRules.FileDownloadFailedCode
                ? StructuredAnswerRules.FileDownloadFailedCode : WhatsAppErrors.FlowProviderRejectedCode;
            session.Reject(session.ResponseMessageId!.Value, code, fieldLabel);
        }

        await notices.OrganizationAsync([session.ConversationId], ct);
        return next is null;
    }
}
