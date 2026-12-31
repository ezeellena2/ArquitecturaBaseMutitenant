using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Vuelve a resolver el método, la ventana y la plantilla del número de Plataforma en cada intento.</summary>
internal sealed class WhatsAppServiceNoticeReader(ApplicationDbContext db, WhatsAppTemplateCatalog catalog,
    ICultureCatalog cultures, IPublicOrigin origin, ITenantContext tenant, TimeProvider clock) : IWhatsAppServiceNoticeReader
{
    public Task<WhatsAppServiceNoticeRouteRow?> ReadAsync(Guid userId, CancellationToken ct) =>
        ReadRouteAsync(userId, null, ct);

    public Task<WhatsAppServiceNoticeRouteRow?> ReadForReplyAsync(Guid userId, Guid methodId, CancellationToken ct) =>
        ReadRouteAsync(userId, methodId, ct);

    private async Task<WhatsAppServiceNoticeRouteRow?> ReadRouteAsync(Guid userId, Guid? quotedMethodId, CancellationToken ct)
    {
        var account = await LoginMethodReader.FindNoticeAccountAsync(db, userId, tenant.TenantId, quotedMethodId, ct);
        if (account is null) return null;
        var profile = await new CultureProfiles(cultures).LoadAsync(account.Culture, ct);
        var language = profile.ResourceLanguages.FirstOrDefault(code => WhatsAppTemplateCatalog.Languages.Contains(code)) ?? "es";
        var name = catalog.Get("HelpdeskUpdate").Name;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var channel = await FindChannelAsync(name, language, nowUtc, ct);
        // El contacto es global. Solo una entrada al mismo número, con el mismo vínculo, abre la ventana.
        var last = channel is not null && account.Phone is { } phone
            ? await LastInboundAsync(userId, phone.Id, phone.VerifiedAtUtc, channel, nowUtc, ct)
            : null;
        return new(userId, channel?.PhoneNumberId, account.Phone?.Value, account.Phone?.Id, last,
            channel?.Approved == true, language, origin.Value, channel?.Id, name);
    }

    private Task<Channel?> FindChannelAsync(string name, string language, DateTime nowUtc, CancellationToken ct) =>
        db.Set<WhatsAppChannel>().AsNoTracking()
            .Where(WhatsAppChannelReader.Shows(WhatsAppNumberStatus.Connected, nowUtc))
            .Where(number => number.OrganizationId == null)
            .Select(number => new Channel(number.Id, number.PhoneNumberId,
                db.Set<WhatsAppTemplateState>().Any(state => state.WabaId == number.WabaId &&
                    state.MetaName == name && state.MetaLanguage == language && state.Category == WhatsAppTemplateCategory.Utility &&
                    state.Status == WhatsAppTemplateStatus.Approved && !state.PendingDeletion && state.RemovalRequestedAtUtc == null &&
                    state.SourceTemplateId == null && state.HeaderFormat == null))).SingleOrDefaultAsync(ct);

    private Task<DateTime?> LastInboundAsync(Guid userId, Guid methodId, DateTime verifiedAtUtc,
        Channel channel, DateTime nowUtc, CancellationToken ct) =>
        db.Set<WhatsAppMessage>().AsNoTracking().Where(message => message.OriginalUserId == userId &&
            message.OriginalMethodId == methodId && message.ChannelId == channel.Id && message.PhoneNumberId == channel.PhoneNumberId &&
            message.Direction == WhatsAppMessageDirection.Inbound && message.EventType == WhatsAppMessage.InboundEventType &&
            message.OccurredAtUtc >= verifiedAtUtc && message.OccurredAtUtc <= nowUtc)
            .MaxAsync(message => (DateTime?)message.OccurredAtUtc, ct);

    private sealed record Channel(Guid Id, string PhoneNumberId, bool Approved);
}
