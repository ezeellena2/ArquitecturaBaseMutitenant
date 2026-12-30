using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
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
        if (query.Filters.Status == "Open") tickets = Open(tickets);
        else if (query.Filters.Status is { } status)
        {
            var exact = Enum.Parse<HelpdeskRequestStatus>(status);
            tickets = tickets.Where(x => x.Status == exact);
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
            : await OrderedAsync(tickets, query, ct);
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

    // El cursor no expone el título. El punto de partida se busca bajo los mismos filtros, sin contar offsets.
    private static async Task<CursorResult<HelpdeskTicket>> OrderedAsync(
        IQueryable<HelpdeskTicket> tickets, PlatformHelpdeskQuery query, CancellationToken ct)
    {
        var sort = SortDescriptor.Parse(query.Sort);
        var fallback = new SortDescriptor("receivedAt", true);
        if (query.Filters.After is { } after)
        {
            if (!CursorCodec.TryDecode(after, out var position)) throw new InvalidCursorException();
            var anchor = tickets.Where(row => row.Id == position.Id && row.CreatedAtUtc == position.SortUtc);
            if (!await anchor.AnyAsync(ct)) throw new InvalidCursorException();
            // Ambos lados de la comparación se resuelven en SQL, con el mismo orden que la lista.
            var precedes = QueryableExtensions.SortPrecedes(sort, Sorts, fallback, x => x.Id);
            var before = Expression.Lambda<Func<HelpdeskTicket, bool>>(precedes.Body, precedes.Parameters[0]);
            var later = Expression.Call(typeof(Queryable), nameof(Queryable.Any), [typeof(HelpdeskTicket)],
                anchor.Expression, Expression.Quote(before));
            tickets = tickets.Where(Expression.Lambda<Func<HelpdeskTicket, bool>>(later, precedes.Parameters[1]));
        }
        var ordered = tickets.ApplySort(sort, Sorts, fallback, x => x.Id);
        var rows = await ordered.Take(query.Filters.Limit + 1).ToListAsync(ct);
        var more = rows.Count > query.Filters.Limit;
        if (more) rows.RemoveAt(query.Filters.Limit);
        return new(rows, more ? CursorCodec.Encode(rows[^1].CreatedAtUtc, rows[^1].Id) : null, more);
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
