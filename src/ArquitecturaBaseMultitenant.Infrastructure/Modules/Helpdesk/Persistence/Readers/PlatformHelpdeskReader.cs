using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>La bandeja solo lee datos centrales. Los topes limitan los conteos y nunca el historial.</summary>
internal sealed class PlatformHelpdeskReader(ApplicationDbContext context, IOptions<HelpdeskOptions> options, IJiraConnectionRepository connection) : IPlatformHelpdeskReader
{
    public async Task<IReadOnlyList<HelpdeskDelayedDeliveryRow>> ListDelayedAsync(DateTime beforeUtc, int limit, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, NotificationListResponse.Limit);
        // Un pedido ya vinculado puede estar frenado por un problema de lectura. En ese caso ya llegó a Jira.
        return await Tickets().Where(row => row.CreatedAtUtc < beforeUtc && row.JiraId == null
                && (row.DeliveryState == HelpdeskDeliveryState.Pending || row.DeliveryState == HelpdeskDeliveryState.Uncertain
                    || row.DeliveryState == HelpdeskDeliveryState.Stopped))
            .OrderByDescending(row => row.CreatedAtUtc).ThenBy(row => row.Id)
            .Select(row => new HelpdeskDelayedDeliveryRow(row.Id, row.CreatedAtUtc)).Take(limit).ToArrayAsync(ct);
    }

    public async Task<PlatformHelpdeskRequestResponse?> FindAsync(Guid id, CancellationToken ct)
    {
        var row = await Tickets().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return null;
        var name = await context.Set<Tenant>().AsNoTracking().Where(x => x.Id == row.OrganizationId)
            .Select(x => x.Name).SingleOrDefaultAsync(ct);
        return name is null ? null : Response(row, name, await connection.FindSiteAsync(ct) ?? options.Value.Jira.BaseUrl);
    }

    public async Task<PlatformHelpdeskPageResponse> ListAsync(PlatformHelpdeskQuery query, CancellationToken ct)
    {
        var tickets = Tickets();
        if (query.RequestId is { } id) tickets = tickets.Where(x => x.Id == id);
        if (query.OrganizationId is { } org) tickets = tickets.Where(x => x.OrganizationId == org);
        if (query.DeliveryState is { } delivery) tickets = tickets.Where(x => x.DeliveryState == delivery);
        if (query.Filters.Type is { } type) tickets = tickets.Where(x => x.Type == type);
        if (query.Filters.CreatedFromUtc is { } from) tickets = tickets.Where(x => x.CreatedAtUtc >= from);
        if (query.Filters.CreatedToUtc is { } to) tickets = tickets.Where(x => x.CreatedAtUtc < to);
        if (query.Filters.SelectedStatuses() is { } statuses)
        {
            tickets = tickets.Where(x => statuses.Contains(x.Status));
        }
        // Un acierto en un título oculto revelaría su contenido aun si solo se entregara el contador.
        tickets = query.HidePrivateTitles
            ? tickets.ApplySearch(query.Filters.Search, x => x.IsPrivate ? null : x.Title, x => x.JiraKey)
            : tickets.ApplySearch(query.Filters.Search, x => x.Title, x => x.JiraKey);
        const int cap = HelpdeskRequestPageResponse.CountLimit;
        var total = await tickets.Take(cap + 1).CountAsync(ct);
        var open = await Open(tickets).Take(cap + 1).CountAsync(ct);
        var pending = await tickets.Where(x => x.DeliveryState == HelpdeskDeliveryState.Pending
            || x.DeliveryState == HelpdeskDeliveryState.Uncertain).Take(cap + 1).CountAsync(ct);
        var page = query.Sort == "-receivedAt"
            ? await tickets.ToCursorResultAsync(query.Filters, x => x.CreatedAtUtc, x => x.Id, ct)
            : await tickets.ToSortedCursorResultAsync(Tickets(), query.Filters, SortDescriptor.Parse(query.Sort), Sorts,
                new SortDescriptor("receivedAt", true), (x => x.CreatedAtUtc, x => x.Id), ct);
        var ids = page.Items.Select(ticket => ticket.OrganizationId).Distinct().ToArray();
        var names = await context.Set<Tenant>().AsNoTracking().Where(org => ids.Contains(org.Id))
            .ToDictionaryAsync(org => org.Id, org => org.Name, ct);
        var site = await connection.FindSiteAsync(ct) ?? options.Value.Jira.BaseUrl;
        var items = page.Items.Select(row => Response(row, names[row.OrganizationId], site)).ToArray();
        return new(new(items, page.NextCursor, page.HasMore, Math.Min(cap, total), total > cap),
            Math.Min(cap, open), Math.Min(cap, pending), open > cap, pending > cap);
    }

    private static IQueryable<HelpdeskTicket> Open(IQueryable<HelpdeskTicket> tickets) =>
        tickets.Where(x => x.Status == HelpdeskRequestStatus.Received || x.Status == HelpdeskRequestStatus.InProgress);

    private IQueryable<HelpdeskTicket> Tickets() => context.Set<HelpdeskTicket>().AsNoTracking();

    private static PlatformHelpdeskRequestResponse Response(HelpdeskTicket row, string organizationName, string? site)
    {
        var link = row.JiraKey is { Length: > 0 } key && site is not null
            ? $"{site.TrimEnd('/')}/browse/{Uri.EscapeDataString(key)}" : null;
        return new(row.Id, row.OrganizationId, organizationName, row.Title, row.Type, row.Status, row.JiraKey,
            row.CreatedAtUtc, row.IsPrivate, row.DeliveryState, link)
        { StatusChangedAtUtc = row.StatusChangedAtUtc };
    }

    private static readonly IReadOnlyDictionary<string, Expression<Func<HelpdeskTicket, object?>>> Sorts =
        new Dictionary<string, Expression<Func<HelpdeskTicket, object?>>>(StringComparer.OrdinalIgnoreCase)
        {
            ["receivedAt"] = row => row.CreatedAtUtc,
            ["title"] = row => row.Title,
            ["type"] = row => row.Type,
            ["status"] = row => row.Status,
            ["code"] = row => row.JiraKey,
            ["number"] = row => row.JiraKey,
        };
}
