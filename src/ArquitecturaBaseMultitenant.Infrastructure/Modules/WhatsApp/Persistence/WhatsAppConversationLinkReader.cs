using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>«Mensajes» de la persona: el filtro de partes deja ver solo sus vínculos, con las tarjetas cifradas verificadas por fila (ADR 0065).</summary>
internal sealed class WhatsAppConversationLinkReader(ApplicationDbContext context, TimeProvider clock) : IWhatsAppConversationLinkReader
{
    public async Task<PagedResult<WhatsAppConversationLinkRow>> ListAsync(PagedRequest request, CancellationToken ct)
    {
        var page = await Rows(Linked()
            .OrderByDescending(link => link.LastMessageAtUtc ?? link.LinkedAtUtc).ThenByDescending(link => link.Id))
            .ToPagedResultAsync(request, ct);
        if (page.Items.Count == 0) return page;
        var cutoffs = await CutoffsAsync([.. page.Items.Select(row => row.Id)], ct);
        return page.Map(row => Visible(row, cutoffs));
    }

    public async Task<WhatsAppConversationLinkRow?> FindAsync(Guid id, CancellationToken ct)
    {
        var row = await Rows(Linked().Where(link => link.Id == id)).SingleOrDefaultAsync(ct);
        if (row is null) return null;
        var cutoffs = await CutoffsAsync([id], ct);
        return cutoffs.ContainsKey(id) ? Visible(row, cutoffs) : null;
    }

    private static WhatsAppConversationLinkRow Visible(WhatsAppConversationLinkRow row, Dictionary<Guid, DateTime> cutoffs) =>
        cutoffs.TryGetValue(row.Id, out var cutoffUtc) && row.LastMessageAtUtc > cutoffUtc
            ? row : row with { LastMessagePreview = null, LastFormName = null };

    private Task<Dictionary<Guid, DateTime>> CutoffsAsync(Guid[] ids, CancellationToken ct) =>
        context.Database.SqlQuery<LinkCutoff>($"""
            SELECT "LinkId", "CutoffUtc" FROM engagement.whatsapp_link_cutoffs({ids}, {clock.GetUtcNow().UtcDateTime})
            """).ToDictionaryAsync(row => row.LinkId, row => row.CutoffUtc, ct);

    private sealed record LinkCutoff(Guid LinkId, DateTime CutoffUtc);

    public async Task<PagedResult<WhatsAppChatMessageResponse>> ListMessagesAsync(Guid linkId, PagedRequest request, CancellationToken ct)
    {
        var cutoffs = await CutoffsAsync([linkId], ct);
        if (!cutoffs.TryGetValue(linkId, out var cutoffUtc)) return PagedResult.Empty<WhatsAppChatMessageResponse>(request);
        var page = await context.Set<WhatsAppLinkedMessage>().AsNoTracking()
            .Where(message => message.LinkId == linkId && message.CreatedAtUtc > cutoffUtc && Linked().Any(link => link.Id == message.LinkId))
            .OrderByDescending(message => message.CreatedAtUtc)
            .ThenByDescending(message => message.Id)
            .Select(message => new LinkedMessageProjection(
                message.Id,
                message.Direction,
                message.Text,
                message.FormCard,
                message.MediaKind,
                message.CreatedAtUtc))
            .ToPagedResultAsync(request, ct);

        if (page.Items.Count == 0)
        {
            return page.Map(row => ToResponse(row, form: null));
        }

        var cards = page.Items.Select(row => WhatsAppLinkedFormCard.TryDeserialize(row.Id, row.FormCard)).ToArray();
        var answeredSessions = page.Items
            .Zip(cards, (row, card) => (row.Direction, Card: card))
            .Where(entry => entry.Direction == WhatsAppMessageDirection.Inbound
                && entry.Card is { State: WhatsAppMessageFormState.Saved, SessionId: not null })
            .Select(entry => entry.Card!.SessionId!.Value)
            .ToHashSet();

        var items = new List<WhatsAppChatMessageResponse>(page.Items.Count);
        for (var i = 0; i < page.Items.Count; i++)
        {
            var row = page.Items[i];
            var card = cards[i];
            if (row.Direction == WhatsAppMessageDirection.Outbound
                && card is { State: WhatsAppMessageFormState.Waiting, SessionId: { } sessionId }
                && answeredSessions.Contains(sessionId))
            {
                card = card with { State = WhatsAppMessageFormState.Answered };
            }

            items.Add(ToResponse(row, card));
        }

        return page.WithItems(items);
    }

    private static WhatsAppChatMessageResponse ToResponse(LinkedMessageProjection row, WhatsAppChatMessageFormResponse? form)
    {
        var kind = form is not null
            ? WhatsAppChatMessageKind.Form
            : row.MediaKind is null ? WhatsAppChatMessageKind.Text : WhatsAppChatMessageKind.Media;
        var status = row.Direction == WhatsAppMessageDirection.Inbound
            ? WhatsAppChatMessageStatus.Received
            : WhatsAppChatMessageStatus.Sent;
        return new WhatsAppChatMessageResponse(row.Id, kind, row.Direction, null, row.Text, row.MediaKind, status, null, row.CreatedAtUtc)
        {
            Form = form,
        };
    }

    private IQueryable<WhatsAppConversationLink> Linked() => context.Set<WhatsAppConversationLink>().AsNoTracking()
        .Where(link => link.State == WhatsAppConversationLinkState.Linked);

    private static IQueryable<WhatsAppConversationLinkRow> Rows(IQueryable<WhatsAppConversationLink> links) =>
        links.Select(link => new WhatsAppConversationLinkRow(link.Id, link.BusinessTenantId, link.OrganizationName, link.LinkedAtUtc,
            link.LastMessageAtUtc, link.LastMessagePreview, link.DisplayNumber, link.LastFormName));

    private sealed record LinkedMessageProjection(
        Guid Id,
        WhatsAppMessageDirection Direction,
        string? Text,
        string? FormCard,
        WhatsAppMediaKind? MediaKind,
        DateTime CreatedAtUtc)
    {
        public override string ToString() => nameof(LinkedMessageProjection);
    }
}
