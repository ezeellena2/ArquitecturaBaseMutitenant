using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Última decisión antes del POST. El transporte se ejecuta fuera de esta transacción.</summary>
internal sealed class WhatsAppBroadcastDeliveryService(IWhatsAppBroadcastRepository broadcasts, IWhatsAppBroadcastDeliveryReader deliveries,
    WhatsAppBroadcastChannelResolver channels, IWhatsAppContactReader contacts, WhatsAppModulePolicy module,
    WhatsAppBroadcastPolicy policy, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppBroadcastDeliveryService> logger) : IWhatsAppBroadcastDeliveryService
{
    public Task<Result<WhatsAppBroadcastPermit>> CheckAsync(Guid outboxMessageId, WhatsAppOutboundMessage message, CancellationToken ct) =>
        OperationLog.RunQuietAsync<WhatsAppBroadcastPermit>(logger, clock, "CheckWhatsAppBroadcastDelivery", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<WhatsAppBroadcastPermit>>(async token =>
            {
                if (message.BroadcastId is not { } id || await broadcasts.GetForUpdateAsync(id, null, token) is not { } campaign
                    || campaign.TenantId != message.BroadcastOrganizationId)
                    return Denied(WhatsAppSendFailures.ReadOnly);

                var row = await deliveries.FindAsync(outboxMessageId, token);
                if (row is null || !MatchesReservation(row, campaign, message)
                    || row.LeaseExpiresAtUtc is not { } leaseEnd || row.DiscardAfterUtc is not { } discard)
                    return Denied(WhatsAppSendFailures.ReadOnly);

                var validity = await channels.BroadcastValidityAsync(token);
                campaign.TightenWindow(validity);
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                if (campaign.EffectiveDeadlineUtc(validity) is not { } deadline || nowUtc >= deadline || nowUtc >= discard)
                    return Denied(OutboxMessage.ExpiredCode);
                if (!CanSendQueued(campaign, nowUtc))
                    return Denied(WhatsAppBroadcastPermit.Stopped);
                if (!await policy.IsOrganizationActiveAsync(token)) return Denied(WhatsAppBroadcastPermit.OrganizationInactive);
                if (!await module.IsCurrentEnabledAsync(token)) return Denied(WhatsAppBroadcastPermit.ModuleOff);

                var resolution = await channels.ResolveAsync(campaign.TemplateId, token);
                if (resolution.Channel is not { } channel || channel.Id != message.ChannelId || channel.PhoneNumberId != message.PhoneNumberId)
                    return Denied(resolution.PauseReason is null && resolution.Channel is null
                        ? WhatsAppSendFailures.TemplateUnavailable : WhatsAppBroadcastPermit.ChannelBlocked);
                if (resolution.Template is not { } template || template.MetaName != message.TemplateName || template.MetaLanguage != message.Language)
                    return Denied(WhatsAppSendFailures.TemplateUnavailable);
                var consents = await contacts.ListConsentsAsync([row.CustomerId], token);
                if (!consents.TryGetValue(row.CustomerId, out var consent) || consent != WhatsAppConsent.Accepted)
                    return Denied(WhatsAppBroadcastPermit.ConsentWithdrawn);
                return new WhatsAppBroadcastPermit(deadline < discard ? deadline : discard, null, leaseEnd);
            }, CommitPolicy.OnSuccess, ct));

    // Antes de las ventanas se marcaba Sent al encolar. Solo esa versión puede conservar salidas sin aceptar.
    private static bool CanSendQueued(WhatsAppBroadcast campaign, DateTime nowUtc) =>
        campaign.WindowStartUtc <= nowUtc && (campaign.Status == WhatsAppBroadcastStatus.Sending
            || campaign.Status == WhatsAppBroadcastStatus.Sent && campaign.ScheduleRevision == 0);

    private static bool MatchesReservation(WhatsAppBroadcastDeliveryRow row, WhatsAppBroadcast campaign, WhatsAppOutboundMessage message)
    {
        var legacy = row.RecipientStatus == WhatsAppRecipientStatus.Sent && row.QueuedAtUtc is null && row.ScheduleRevision == 0;
        return row.BroadcastId == campaign.Id && row.WaId == message.To && row.ScheduleRevision == campaign.ScheduleRevision
            && (row.RecipientStatus == WhatsAppRecipientStatus.Queued || legacy)
            && row.Status is OutboxStatus.Pending or OutboxStatus.Failed && row.NextAttemptAtUtc is not null && row.LeaseId is not null;
    }

    private static WhatsAppBroadcastPermit Denied(string code) => new(null, code);
}
