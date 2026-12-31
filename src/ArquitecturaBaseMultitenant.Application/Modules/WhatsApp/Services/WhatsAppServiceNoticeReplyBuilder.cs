using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Al despachar vuelve a comprobar el acceso y el vínculo. La respuesta es únicamente el enlace.</summary>
internal sealed class WhatsAppServiceNoticeReplyBuilder(IEnumerable<IServiceNoticeReply> replies,
    IWhatsAppServiceNoticeReader routes, TimeProvider clock) : IWhatsAppServiceNoticeReplyBuilder
{
    public async Task<WhatsAppOutboundMessage?> BuildAsync(WhatsAppServiceNoticeReply reply, CancellationToken ct)
    {
        if (replies.SingleOrDefault() is not { } source || reply.OutboxMessageId == Guid.Empty ||
            reply.UserId == Guid.Empty || reply.PhoneMethodId == Guid.Empty || reply.ChannelId == Guid.Empty) return null;
        var route = await routes.ReadForReplyAsync(reply.UserId, reply.PhoneMethodId, ct);
        if (route is null || route.UserId != reply.UserId || route.ChannelId != reply.ChannelId ||
            route.VerifiedPhoneMethodId != reply.PhoneMethodId || route.VerifiedPhone is null || route.PhoneNumberId is null)
            return null;
        var path = await source.ResolvePathAsync(reply.OutboxMessageId, reply.UserId, reply.PhoneMethodId, ct);
        if (path is null || WhatsAppServiceNoticeRouteRow.Link(route.PublicOrigin, path) is not { } link ||
            await routes.ReadForReplyAsync(reply.UserId, reply.PhoneMethodId, ct) != route ||
            await source.ResolvePathAsync(reply.OutboxMessageId, reply.UserId, reply.PhoneMethodId, ct) != path ||
            route.WindowEnd(clock.GetUtcNow().UtcDateTime) is not { } end)
            return null;
        return new(route.PhoneNumberId, route.VerifiedPhone, string.Empty, route.Language, [],
            Body: link, ReplyExpiresAtUtc: end, ChannelId: route.ChannelId);
    }
}
