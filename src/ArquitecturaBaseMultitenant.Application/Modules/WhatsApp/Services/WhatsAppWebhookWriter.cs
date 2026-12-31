using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Registra los eventos de números vigentes y vincula las respuestas con el aviso citado.</summary>
internal sealed class WhatsAppWebhookWriter(IWhatsAppMessageRepository messages, IPayloadProtector protector,
    WhatsAppChannelUsageWriter usage, WhatsAppDeliveryStatusWriter deliveryStatuses, WhatsAppModulePolicy module,
    WhatsAppWebhookContactWriter contactWriter, WhatsAppFlowReplyLossWriter replyLoss, TimeProvider clock)
{
    internal async Task<Result> WriteAsync(WhatsAppWebhookBatch received, CancellationToken ct)
    {
        // Solo la entrada de un número vigente (de Plataforma o de una organización con el módulo prendido); los ecos solo de una
        // organización con el módulo prendido; los estados bajo su lock (KAN-57).
        var candidates = await usage.FindActiveAsync(
            received.Messages.Select(value => value.PhoneNumberId)
                .Concat(received.MessageEchoes.Select(value => value.PhoneNumberId)), ct);
        var routes = await FilterEnabledRoutesAsync(candidates, ct);
        var batch = received with
        {
            Messages = [.. received.Messages.Where(value => routes.ContainsKey(value.PhoneNumberId))],
            Echoes = [.. received.MessageEchoes.Where(value => routes.TryGetValue(value.PhoneNumberId, out var route) && route.OrganizationId is not null)],
        };
        var phones = batch.Messages.Select(value => value.Sender)
            .Concat(batch.MessageEchoes.Select(value => value.Recipient))
            .Concat(batch.Statuses.Where(value => value.IsLostReplyCandidate).Select(value => value.RecipientWaId!))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var owners = await contactWriter.LockAndFindOwnersAsync(phones, ct);
        var streams = batch.Messages.Select(value => (value.PhoneNumberId, value.Wamid))
            .Concat(batch.MessageEchoes.Select(value => (value.PhoneNumberId, value.Wamid)))
            .Concat(batch.Statuses.Select(value => (value.PhoneNumberId, value.Wamid))).Distinct()
            .OrderBy(value => value.PhoneNumberId, StringComparer.Ordinal).ThenBy(value => value.Wamid, StringComparer.Ordinal);
        foreach (var (number, id) in streams) await messages.LockStreamAsync(number, id, ct);
        var activeChannels = await usage.LockActiveAsync(batch.Statuses, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var resolved = new Dictionary<string, WhatsAppContact>(StringComparer.Ordinal);
        var seen = new HashSet<(string, string, string)>();
        await WriteInboundAsync(batch.Messages, routes, resolved, owners, seen, nowUtc, ct);
        await WriteEchoesAsync(batch.MessageEchoes, routes, resolved, owners, seen, nowUtc, ct);
        var delivered = new HashSet<(string, string)>();
        foreach (var status in batch.Statuses)
        {
            if (!activeChannels.TryGetValue(status.PhoneNumberId, out var channel)) continue;
            var eventType = status.Status.ToString().ToLowerInvariant();
            if (!seen.Add((status.PhoneNumberId, status.Wamid, eventType))
                || await messages.GetEventAsync(status.PhoneNumberId, status.Wamid, eventType, ct) is not null) continue;
            var accepted = await messages.GetEventAsync(status.PhoneNumberId, status.Wamid, "accepted", ct);
            var lostContactId = accepted is null ? await replyLoss.FindContactIdAsync(status, channel, ct) : null;
            var callback = WhatsAppMessage.Create(status.PhoneNumberId, status.Wamid, eventType, WhatsAppMessageDirection.Outbound,
                WhatsAppMessageKind.Delivery, status.Status, status.OccurredAtUtc, nowUtc,
                contactId: lostContactId, outboxMessageId: accepted?.OutboxMessageId, originalUserId: accepted?.OriginalUserId,
                channelId: lostContactId.HasValue ? channel.Id : null);
            var failureReason = status.Status == WhatsAppMessageStatus.Failed ? WhatsAppSendFailures.ForWebhookError(status.ErrorCode) : null;
            if (failureReason is not null) callback.RecordDeliveryFailureReason(failureReason);
            callback.MarkOutboundAccepted(nowUtc); messages.Add(callback);
            if (lostContactId.HasValue && channel.OrganizationId is { } organizationId)
                await replyLoss.ScheduleAsync(organizationId, callback.Id, ct);
            if (accepted?.ApplyDeliveryStatus(status.Status, status.OccurredAtUtc) == true
                && status.Status is WhatsAppMessageStatus.Delivered or WhatsAppMessageStatus.Read or WhatsAppMessageStatus.Failed
                && accepted.OutboxMessageId is { } outboxMessageId)
                await RecordDeliveryStatusAsync(channel, status, failureReason, outboxMessageId, nowUtc, ct);
            // Leído implica entregado: se cuenta una sola vez por mensaje, sea cual sea el primero que llegue.
            var firstDelivery = status.Status is WhatsAppMessageStatus.Delivered or WhatsAppMessageStatus.Read
                && delivered.Add((status.PhoneNumberId, status.Wamid))
                && await messages.GetEventAsync(status.PhoneNumberId, status.Wamid,
                    status.Status == WhatsAppMessageStatus.Delivered ? "read" : "delivered", ct) is null;
            await usage.RecordAsync(status, firstDelivery, ct);
        }
        await usage.ApplyAccountAndQualityUpdatesAsync(received.AccountUpdates, received.QualityUpdates, ct);
        return Result.Success();
    }

    private async Task WriteInboundAsync(IReadOnlyList<WhatsAppWebhookMessage> inboundMessages,
        IReadOnlyDictionary<string, WhatsAppChannel> routes, Dictionary<string, WhatsAppContact> resolved,
        Dictionary<string, LoginMethodLookup?> owners, HashSet<(string, string, string)> seen, DateTime nowUtc, CancellationToken ct)
    {
        foreach (var inbound in inboundMessages.OrderBy(value => value.OccurredAtUtc))
        {
            if (!seen.Add((inbound.PhoneNumberId, inbound.Wamid, WhatsAppMessage.InboundEventType))
                || await messages.GetEventAsync(inbound.PhoneNumberId, inbound.Wamid, WhatsAppMessage.InboundEventType, ct) is not null) continue;
            var contact = await contactWriter.ResolveAsync(inbound.Sender, resolved, owners, nowUtc, ct);
            contact.RecordInbound(inbound.OccurredAtUtc > nowUtc ? nowUtc : inbound.OccurredAtUtc);
            var route = routes[inbound.PhoneNumberId];
            // El número de Plataforma no conserva códigos ni enlaces; el de una organización guarda el texto del cliente.
            var text = route.OrganizationId is null ? WhatsAppSafeTextPolicy.Retain(inbound.Text) : inbound.Text;
            // El nombre del perfil solo completa un contacto de la organización (C14 de la E12): el de Plataforma no lo guarda.
            var profileName = route.OrganizationId is null ? null : inbound.ProfileName;
            // La respuesta de un Flow existe solo en números de organización y se cifra atada a su alcance (E14, §3 y B9).
            var protectedFlowResponse = route.OrganizationId is { } orgId && inbound.FlowResponse is not null
                ? protector.Protect(inbound.FlowResponse, orgId)
                : null;
            var original = owners[inbound.Sender];
            var replyId = await ResolveReplyAsync(inbound, route, ct);
            var kind = inbound.Text is not null && text is null ? WhatsAppMessageKind.Authentication : inbound.Kind;
            var encryptedText = ProtectInbound(inbound, route.OrganizationId, text);
            var message = WhatsAppMessage.Create(inbound.PhoneNumberId, inbound.Wamid, WhatsAppMessage.InboundEventType, WhatsAppMessageDirection.Inbound,
                kind, WhatsAppMessageStatus.Pending, inbound.OccurredAtUtc, nowUtc, contact.Id,
                encryptedText, originalUserId: original?.UserId,
                originalMethodId: original?.MethodId, replyId: replyId, channelId: route.Id, contentType: inbound.ContentType,
                encryptedProfileName: profileName is null ? null : protector.Protect(profileName),
                protectedFlowResponse: protectedFlowResponse);
            RecordMedia(message, inbound.Media, route.OrganizationId);
            messages.Add(message);
        }
    }

    private async Task<string?> ResolveReplyAsync(WhatsAppWebhookMessage inbound, WhatsAppChannel channel, CancellationToken ct)
    {
        if (channel.OrganizationId is null && inbound.QuotedWamid is { } quote &&
            await messages.FindServiceNoticeAsync(channel.PhoneNumberId, quote, ct) is { } id)
            return WhatsAppServiceNoticeReply.Mark(id);
        return inbound.ReplyId;
    }

    private string? ProtectInbound(WhatsAppWebhookMessage inbound, Guid? organizationId, string? text)
    {
        if (organizationId is { } organization)
        {
            if (inbound.Location is { } point)
                return protector.Protect(WhatsAppFlowLocationPayload.Write(new WhatsAppSharedLocation(
                    point.Latitude, point.Longitude, point.AccuracyMeters, inbound.LocationAddress)), organization);
            if (inbound.SharedContact is { } contact)
                return protector.Protect(WhatsAppFlowLocationPayload.Write(contact), organization);
        }
        return text is null ? null : protector.Protect(text);
    }

    private async Task WriteEchoesAsync(IReadOnlyList<WhatsAppWebhookEcho> echoes,
        IReadOnlyDictionary<string, WhatsAppChannel> routes, Dictionary<string, WhatsAppContact> resolved,
        Dictionary<string, LoginMethodLookup?> owners, HashSet<(string, string, string)> seen, DateTime nowUtc, CancellationToken ct)
    {
        foreach (var echo in echoes.OrderBy(value => value.OccurredAtUtc))
        {
            if (!seen.Add((echo.PhoneNumberId, echo.Wamid, WhatsAppMessage.EchoEventType))
                || await messages.GetEventAsync(echo.PhoneNumberId, echo.Wamid, WhatsAppMessage.EchoEventType, ct) is not null) continue;
            var contact = await contactWriter.ResolveAsync(echo.Recipient, resolved, owners, nowUtc, ct);
            var route = routes[echo.PhoneNumberId];
            var message = WhatsAppMessage.Create(echo.PhoneNumberId, echo.Wamid, WhatsAppMessage.EchoEventType, WhatsAppMessageDirection.Outbound,
                echo.Kind, WhatsAppMessageStatus.Pending, echo.OccurredAtUtc, nowUtc, contact.Id,
                echo.Text is null ? null : protector.Protect(echo.Text), channelId: route.Id, contentType: echo.ContentType);
            RecordMedia(message, echo.Media, route.OrganizationId);
            messages.Add(message);
        }
    }

    private void RecordMedia(WhatsAppMessage message, WhatsAppWebhookMedia? media, Guid? organizationId)
    {
        if (media is null) return;
        var name = media.FileName is not { } fileName ? null
            : organizationId is { } scope ? protector.Protect(fileName, scope) : protector.Protect(fileName);
        message.RecordMedia(media.Id, media.MediaType, media.Sha256, name);
    }

    private async Task<IReadOnlyDictionary<string, WhatsAppChannel>> FilterEnabledRoutesAsync(
        IReadOnlyDictionary<string, WhatsAppChannel> candidates, CancellationToken ct)
    {
        if (candidates.Count == 0) return candidates;
        var enabledOrganizations = new Dictionary<Guid, bool>();
        foreach (var organizationId in candidates.Values
            .Select(route => route.OrganizationId)
            .OfType<Guid>()
            .Distinct())
        {
            enabledOrganizations[organizationId] = await module.IsEnabledAsync(organizationId, ct);
        }
        return candidates
            .Where(pair => pair.Value.OrganizationId is not { } organizationId || enabledOrganizations[organizationId])
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
    }

    // El de Plataforma se anota acá; el de una organización queda en la cola durable, en esta misma transacción, y lo anota el
    // procesador dentro de su alcance: si algo falla después del commit, la cola lo reintenta.
    private Task RecordDeliveryStatusAsync(WhatsAppChannel channel, WhatsAppWebhookStatus status, string? failureReason,
        Guid outboxMessageId, DateTime nowUtc, CancellationToken ct)
    {
        if (channel.OrganizationId is null)
            return deliveryStatuses.RecordPlatformStatusAsync(outboxMessageId, status.Status, status.Wamid, failureReason, ct);
        var queued = status.Status == WhatsAppMessageStatus.Failed
            ? WhatsAppMessage.DeliveryFailure(status.PhoneNumberId, status.Wamid, outboxMessageId, channel.Id, failureReason!,
                status.OccurredAtUtc, nowUtc)
            : WhatsAppMessage.DeliveryStatus(status.PhoneNumberId, status.Wamid, outboxMessageId, channel.Id, status.Status,
                status.OccurredAtUtc, nowUtc);
        messages.Add(queued);
        return Task.CompletedTask;
    }
}
