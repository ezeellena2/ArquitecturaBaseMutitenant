using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>El envío usa la reserva del despachador. La referencia protegida debe corresponder a la entrada de ese chat.</summary>
internal sealed class WhatsAppServiceRequestReader(ApplicationDbContext db, IWhatsAppBotReader bots,
    IPayloadProtector protector, OutboxOrderingKeyHasher ordering, ICultureCatalog cultures, TimeProvider clock)
    : IWhatsAppServiceRequestReader
{
    public async Task<WhatsAppServiceRequestRouteRow?> ReadAsync(ServiceRequestReplyKey key, Guid outboxId, CancellationToken ct)
    {
        if (outboxId == Guid.Empty || key.ChatId == Guid.Empty || key.MessageId == Guid.Empty
            || (await bots.FindPlatformAsync(ct))?.Options.Any(o => o.Action == WhatsAppBotAction.Support) != true) return null;

        var now = clock.GetUtcNow().UtcDateTime;
        var reservation = await Reserved(key.ChatId, outboxId, now)
            .Select(item => new { item.UserId, item.EncryptedPayload, item.LeaseId, item.LeaseExpiresAtUtc, item.DiscardAfterUtc })
            .SingleOrDefaultAsync(ct);
        if (reservation?.LeaseId is not { } lease || lease == Guid.Empty
            || protector.TryUnprotect(reservation.EncryptedPayload) != JsonSerializer.Serialize(key)) return null;

        var floor = now - WhatsAppChatBase.Window;
        var numbers = db.Set<WhatsAppChannel>().AsNoTracking().Where(WhatsAppChannelReader.Shows(WhatsAppNumberStatus.Connected, now));
        var entry = await (
            from number in numbers
            join chat in db.Set<PlatformWhatsAppChat>().AsNoTracking() on number.Id equals chat.ChannelId
            join marker in db.Set<PlatformWhatsAppChatMessage>().AsNoTracking() on chat.Id equals marker.ChatId
            join message in db.Set<WhatsAppMessage>().AsNoTracking() on marker.Wamid equals message.Wamid
            where number.OrganizationId == null && number.ConsultationsEnabled && chat.Id == key.ChatId
                && chat.TeamId == null && chat.AssigneeUserId == null && marker.Direction == WhatsAppMessageDirection.Inbound
                && message.Id == key.MessageId && message.ChannelId == number.Id && message.PhoneNumberId == number.PhoneNumberId
                && message.EventType == WhatsAppMessage.InboundEventType && message.Direction == WhatsAppMessageDirection.Inbound
                && message.Status == WhatsAppMessageStatus.Processed && message.ProcessedAtUtc != null
                && message.OccurredAtUtc > floor && message.OccurredAtUtc <= now
            select new
            {
                number.Id,
                number.PhoneNumberId,
                chat.WaId,
                message.OccurredAtUtc,
                message.OriginalUserId,
                message.OriginalMethodId
            }).SingleOrDefaultAsync(ct);
        if (entry is null || entry.OriginalUserId != reservation.UserId) return null;

        var account = entry.OriginalUserId is { } userId && entry.OriginalMethodId is { } methodId
            ? await LoginMethodReader.FindNoticeAccountAsync(db, userId, null, methodId, ct) : null;
        if (entry.OriginalUserId is not null && account?.Phone is null) return null;
        var profile = await new CultureProfiles(cultures).LoadAsync(account?.Culture, ct);
        var owner = await LoginMethodReader.FindVerifiedContactAsync(db, db.Set<PlatformWhatsAppChat>().AsNoTracking()
            .Where(c => c.Id == key.ChatId && c.ChannelId == entry.Id && c.WaId == entry.WaId
                && c.TeamId == null && c.AssigneeUserId == null).Select(c => c.WaId), ct);
        if (owner?.UserId != entry.OriginalUserId || owner?.MethodId != entry.OriginalMethodId
            || owner?.VerifiedAtUtc > entry.OccurredAtUtc) return null;

        return new(key, outboxId, new(entry.Id, owner?.UserId, owner?.MethodId, owner?.VerifiedAtUtc),
            entry.PhoneNumberId, entry.WaId, profile.Entry.LanguageCode, entry.OccurredAtUtc,
            reservation.DiscardAfterUtc!.Value, lease, reservation.LeaseExpiresAtUtc!.Value);
    }

    private IQueryable<OutboxMessage> Reserved(Guid chatId, Guid outboxId, DateTime now)
    {
        var destination = ordering.Hash(ServiceRequestReplyKey.Channel, chatId.ToString("N"));
        return db.OutboxMessages.AsNoTracking().Where(item => item.Id == outboxId
                && item.TenantId == null && item.Channel == ServiceRequestReplyKey.Channel && item.OrderingKey == destination
                && item.Priority == OutboxPriority.Reply && (item.Status == OutboxStatus.Pending || item.Status == OutboxStatus.Failed)
                && item.LeaseId != null && item.LeaseExpiresAtUtc > now && item.DiscardAfterUtc > now);
    }
}
