using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Resuelve un pedido dentro de la transacción del chat y deja listo el Flow que ya había sellado el envío.</summary>
internal sealed class WhatsAppFlowLocationWriter(IWhatsAppFlowSessionRepository sessions, IPayloadProtector protector,
    IOutbox outbox, WhatsAppConversationMessageWriter messages, IUserStatusReader users, IStructuredFormSource forms,
    WhatsAppChatPrefillWriter? prefill = null)
{
    public async Task<WhatsAppChatMessage?> RecordAsync(WhatsAppInboundContext context, WhatsAppChat chat, Guid organizationId,
        DateTime occurredAtUtc, DateTime nowUtc, CancellationToken ct, bool allowChatPrefill = true)
    {
        var source = context.Message;
        var location = source.ContentType == WhatsAppMessage.LocationContentType && source.EncryptedText is { } protectedPoint
            ? WhatsAppFlowLocationPayload.Read<WhatsAppSharedLocation>(protector.TryUnprotect(protectedPoint, organizationId))
            : null;
        var point = location?.Point();
        var isSkip = WhatsAppFlowLocationReply.TryParse(source.ReplyId, out var target);
        if (point is null && !isSkip) return null;

        // Un número reasignado nunca atribuye la ubicación a su dueño actual. Si la baja ya reclamó
        // la cuenta original, se conserva el mensaje de ubicación sin guardar el punto recibido.
        var locationAccountId = context.OriginalMethodOwned ? source.OriginalUserId : null;
        if (point is not null && source.OriginalUserId is { } original &&
            (locationAccountId is null || !await CanRetainLocationAsync(original, ct)))
        {
            return WhatsAppChatMessage.InboundLocation(chat.Id, source.Wamid, null, null, occurredAtUtc);
        }

        var session = await sessions.FindWaitingLocationAsync(chat.Id, isSkip ? target : null, occurredAtUtc, nowUtc, ct);
        var resolved = session is not null && await forms.IsAvailableAsync(ct)
            && await ResolveAsync(session, chat, point, locationAccountId, organizationId, occurredAtUtc, nowUtc, ct);
        if (point is null && !resolved) return null;
        var sent = resolved ? session!.Id : allowChatPrefill && session is null && point is not null && location is not null && prefill is not null
            ? await prefill.RecordLocationAsync(chat, organizationId, occurredAtUtc, nowUtc, location, locationAccountId, ct) : null;
        return WhatsAppChatMessage.InboundLocation(chat.Id, source.Wamid, sent,
            point is null ? null : WhatsAppFlowLocationPayload.Write(point), occurredAtUtc, locationAccountId);
    }

    private async Task<bool> CanRetainLocationAsync(Guid userId, CancellationToken ct)
    {
        var states = await users.LockDeletionStatesAsync([userId], ct);
        return states.IsSuccess && states.Value.Any(state => state.UserId == userId && !state.HasDeletionStarted);
    }

    private async Task<bool> ResolveAsync(WhatsAppFlowSession session, WhatsAppChat chat, StructuredRecordLocation? point,
        Guid? locationAccountId, Guid organizationId, DateTime occurredAtUtc, DateTime nowUtc, CancellationToken ct)
    {
        if (!session.CanResolveLocation(occurredAtUtc, nowUtc) || session.ProtectedLocation is not { } protectedPending)
            return false;
        var pending = WhatsAppFlowLocationPayload.Read<WhatsAppWaitingLocation>(protector.TryUnprotect(protectedPending, organizationId));
        if (pending is null || (point is null && pending.Required)) return false;
        var replyUntil = occurredAtUtc + WhatsAppChatBase.Window;
        var expires = replyUntil < session.ExpiresAtUtc ? replyUntil : session.ExpiresAtUtc;
        if (expires <= nowUtc) return false;

        session.ResolveLocation(point is null ? null
            : protector.Protect(WhatsAppFlowLocationPayload.Write(new WhatsAppCapturedLocation(pending.FieldId, point)), organizationId),
            locationAccountId);
        var outbound = pending.Outbound with { ReplyExpiresAtUtc = expires };
        var outboxId = outbox.Enqueue("whatsapp", JsonSerializer.Serialize(outbound), session.SentByUserId,
            outbound.QueueOptions(OutboxPriority.Reply, expires));
        var text = outbound.Body ?? WhatsAppTexts.Get("Flow.DefaultMessage", session.Culture)
            .Replace("{0}", session.FormName, StringComparison.Ordinal);
        var sent = WhatsAppChatMessage.OutboundForm(chat.Id, session.SentByUserId, null, text, outboxId, session.Id, nowUtc);
        await messages.SaveSentFormAsync(chat, sent, session.FormName, session.VersionNumber, text, nowUtc, ct);
        return true;
    }
}
