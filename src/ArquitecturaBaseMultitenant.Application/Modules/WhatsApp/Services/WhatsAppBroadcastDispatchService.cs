using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Manda una tanda de la difusión que más espera, dentro del alcance de la organización. Respeta el tope de Meta por 24
/// horas (<c>whatsapp_business_manager_messaging_limit</c>): lo que no entra sale en otra vuelta. Al salir vuelve a mirar el
/// consentimiento: quien ya no acepta promociones no recibe. Sin un número que la mande (plantilla que dejó de estar
/// aprobada o sin medio de pago), sus destinatarios quedan como no enviados con el motivo. Con el módulo apagado no encola
/// nada y saca de la cola lo que todavía no salió (<see cref="PauseNextAsync"/>): la difusión queda en pausa, no cancelada.
/// </summary>
internal sealed class WhatsAppBroadcastDispatchService(IWhatsAppBroadcastReader reader, IWhatsAppBroadcastRepository broadcasts,
    WhatsAppBroadcastChannelResolver channels, IWhatsAppTemplateClient client, IWhatsAppTokenProtector protector,
    IWhatsAppContactReader contacts, IOutbox outbox, WhatsAppModulePolicy module, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<WhatsAppBroadcastDispatchService> logger)
    : IWhatsAppBroadcastDispatchService
{
    internal const int BatchSize = 500;

    public Task<Result<bool>> DispatchNextAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<bool>(logger, clock, "WhatsAppBroadcastDispatch", async () =>
        {
            if (!await module.IsCurrentEnabledAsync(cancellationToken)) return false;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (await reader.FindNextDueAsync(nowUtc, cancellationToken) is not { } due) return false;
            var template = await channels.FindTemplateAsync(due.TemplateId, cancellationToken);
            var templateApproved = template is { Status: WhatsAppTemplateStatus.Approved };
            var resolution = templateApproved
                ? await channels.ResolveDetailedAsync(template!, cancellationToken)
                : new WhatsAppBroadcastResolution(null, WhatsAppErrors.TemplateNotApproved, null, null);
            var healthyChannel = resolution.Channel;
            var pauseReason = templateApproved ? resolution.PauseReason : null;
            var blockerChannelId = resolution.BlockerChannelId;
            string? reconnectPhoneNumberId = null;
            var budget = BatchSize;
            if (healthyChannel is not null)
            {
                // Las consultas a Meta van antes de la transacción; si no responde, se prueba en la vuelta siguiente.
                if (protector.TryUnprotect(healthyChannel.Id, healthyChannel.EncryptedToken) is not { } token) return false;
                var limit = await client.GetMessagingLimitAsync(healthyChannel.PhoneNumberId, token, cancellationToken);
                if (limit.IsFailure)
                {
                    if (!WhatsAppMetaErrors.IsTokenInvalid(limit.Error)) return false;
                    reconnectPhoneNumberId = healthyChannel.PhoneNumberId;
                    blockerChannelId = healthyChannel.Id;
                    healthyChannel = null;
                    pauseReason = WhatsAppBroadcastPauseReason.ChannelReconnectRequired;
                }
                else if (limit.Value is { } max)
                {
                    budget = Math.Min(BatchSize, max - await reader.CountContactsSentSinceAsync(nowUtc.AddHours(-24), cancellationToken));
                    if (budget <= 0) return false;
                }
            }
            return await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async ct =>
            {
                if (reconnectPhoneNumberId is not null)
                    await channels.MarkReconnectRequiredAsync(reconnectPhoneNumberId, ct);
                if (await broadcasts.GetForUpdateAsync(due.Id, null, ct) is not { } broadcast || !broadcast.IsDue(nowUtc)) return false;
                if (pauseReason is { } reason)
                {
                    broadcast.Pause(blockerChannelId, reason, nowUtc);
                    return true;
                }
                broadcast.Start(nowUtc);
                // Pide uno más que el presupuesto para saber en esta misma vuelta si ya no queda nadie pendiente.
                var fetched = await broadcasts.ListPendingAsync(broadcast.Id, budget + 1, ct);
                var hasMore = fetched.Count > budget;
                var pending = hasMore ? fetched.Take(budget).ToArray() : fetched;
                if (healthyChannel is null)
                    foreach (var recipient in pending) recipient.Fail(resolution.Error?.Code ?? WhatsAppErrors.TemplateNotApprovedCode, nowUtc);
                else
                {
                    var currentSecondStartUtc = WhatsAppFeature.TruncateToSecond(nowUtc);
                    var queueWindow = await reader.FindQueueWindowAsync(healthyChannel.Id, currentSecondStartUtc, ct);
                    var perSecondLimit = WhatsAppFeature.MessagesPerSecond(queueWindow.Coexistence);
                    var slotSecondUtc = queueWindow.TailAtUtc is { } tail ? WhatsAppFeature.TruncateToSecond(tail) : currentSecondStartUtc;
                    var countInSlot = queueWindow.TailAtUtc is null ? 0 : queueWindow.TailCount;
                    var consents = await contacts.ListConsentsAsync([.. pending.Select(recipient => recipient.CustomerId)], ct);
                    foreach (var recipient in pending)
                    {
                        if (!consents.TryGetValue(recipient.CustomerId, out var consent) || consent != WhatsAppConsent.Accepted)
                        {
                            recipient.MarkUnsubscribed(nowUtc);
                            continue;
                        }
                        if (countInSlot >= perSecondLimit)
                        {
                            slotSecondUtc = slotSecondUtc.AddSeconds(1);
                            countInSlot = 0;
                        }
                        var notBeforeUtc = slotSecondUtc <= currentSecondStartUtc ? nowUtc : slotSecondUtc;
                        // Lleva la organización: la cola no lo manda mientras su módulo esté apagado o su canal bloqueado.
                        var message = new WhatsAppOutboundMessage(healthyChannel.PhoneNumberId, recipient.WaId, template!.MetaName, template.MetaLanguage,
                            broadcast.Variables, ChannelId: healthyChannel.Id,
                            QuickReplyPayload: template.HasUnsubscribeButton ? BotButtons.Unsubscribe : null, BroadcastOrganizationId: broadcast.TenantId);
                        recipient.MarkSent(outbox.Enqueue("whatsapp", JsonSerializer.Serialize(message),
                            options: message.QueueOptions(OutboxPriority.Notice, notBeforeUtc)), nowUtc);
                        countInSlot++;
                    }
                }
                if (!hasMore) broadcast.Finish(nowUtc);
                return true;
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<bool>> PauseNextAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<bool>(logger, clock, "WhatsAppBroadcastPause", async () =>
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (!await module.IsCurrentEnabledAsync(cancellationToken))
            {
                if (await reader.FindNextQueuedAsync(cancellationToken) is not { } broadcastId) return false;
                return await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async ct =>
                {
                    // El lock de la difusión no deja que una tanda la dé por enviada mientras le devuelve destinatarios.
                    if (await broadcasts.GetForUpdateAsync(broadcastId, null, ct) is not { } broadcast) return false;
                    var queued = await broadcasts.ListQueuedAsync(broadcast.Id, BatchSize, ct);
                    var withdrawn = await outbox.WithdrawAsync([.. queued.Select(recipient => recipient.OutboxMessageId!.Value)], ct);
                    foreach (var recipient in queued)
                        if (withdrawn.Contains(recipient.OutboxMessageId!.Value)) recipient.ReturnToPending(nowUtc);
                    if (withdrawn.Count > 0) broadcast.Reopen();
                    // Lo que otra copia está reservando no sale (la cola lo posterga) y vuelve en la próxima vuelta.
                    return withdrawn.Count > 0 && queued.Count == BatchSize;
                }, CommitPolicy.OnSuccess, cancellationToken);
            }
            if (await reader.FindNextBlockedQueuedAsync(nowUtc, cancellationToken) is not { } blocked) return false;
            return await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async ct =>
            {
                if (await broadcasts.GetForUpdateAsync(blocked.BroadcastId, null, ct) is not { } broadcast) return false;
                var queued = await broadcasts.ListQueuedAsync(broadcast.Id, BatchSize, ct);
                if (queued.Count == 0)
                {
                    if (broadcast.Status != WhatsAppBroadcastStatus.Paused)
                        broadcast.Pause(blocked.ChannelId, blocked.Reason, nowUtc);
                    return false;
                }
                var withdrawn = await outbox.WithdrawAsync([.. queued.Select(recipient => recipient.OutboxMessageId!.Value)], ct);
                foreach (var recipient in queued)
                    if (withdrawn.Contains(recipient.OutboxMessageId!.Value)) recipient.ReturnToPending(nowUtc);
                if (withdrawn.Count > 0) broadcast.Pause(blocked.ChannelId, blocked.Reason, nowUtc);
                return withdrawn.Count > 0 && queued.Count == BatchSize;
            }, CommitPolicy.OnSuccess, cancellationToken);
        });
}
