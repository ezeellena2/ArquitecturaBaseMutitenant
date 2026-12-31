using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Aplica organización y período antes de buscar, contar y paginar. La lista nunca carga el cuerpo del pedido.</summary>
internal sealed class HelpdeskRequestReader(ApplicationDbContext context, ITenantContext tenant) : IHelpdeskRequestReader
{
    public async Task<HelpdeskRequestPageRow> ListAsync(HelpdeskRequestsQuery query, HelpdeskReadAccess access,
        bool own, string? privateTitle, CancellationToken ct)
    {
        var requests = Requests().Where(item => item.TenantId == access.TenantId);
        var inbox = requests.Select(item => new { Request = item, Unseen = false });
        var unseen = 0;
        if (own)
        {
            if (access is not { Member: { CanRequest: true } member, CredentialId: null }
                || access.TenantId != member.TenantId || member.TenantId != tenant.RequiredTenantId)
                return new(new([], null, false), 0);
            var (mine, pending) = OwnInbox(member);
            inbox = mine.Select(item => new { Request = item, Unseen = privateTitle == null && pending.Contains(item.Id) });
            // El contador web precede incluso a la búsqueda y al filtro de novedades.
            if (privateTitle is null)
                unseen = await pending.Take(HelpdeskRequestPageResponse.CountLimit + 1).CountAsync(ct);
        }
        else if (query.RequestedByUserId is { } authorId)
            inbox = inbox.Where(row => row.Request.AuthorId == authorId);

        if (query.OnlyUnseen) inbox = inbox.Where(row => row.Unseen);
        if (query.Type is { } type) inbox = inbox.Where(row => row.Request.Type == type);
        if (query.CreatedFromUtc is { } from) inbox = inbox.Where(row => row.Request.CreatedAtUtc >= from);
        if (query.CreatedToUtc is { } to) inbox = inbox.Where(row => row.Request.CreatedAtUtc < to);
        if (query.Status == "Open")
            inbox = inbox.Where(row => row.Request.Status == HelpdeskRequestStatus.Received || row.Request.Status == HelpdeskRequestStatus.InProgress);
        else if (query.Status is { } status)
        {
            var exact = Enum.Parse<HelpdeskRequestStatus>(status);
            inbox = inbox.Where(row => row.Request.Status == exact);
        }

        // El filtro, el total y el cursor operan sobre el título que se puede entregar. Una coincidencia
        // en un título oculto revelaría información aunque se sustituyera después de leer la página.
        var canOwn = access.Member is { CanRequest: true };
        var userId = access.Member?.UserId;
        var periodId = access.Member?.PeriodId;
        var visible = inbox.Select(row => new
        {
            row.Request.Id,
            row.Request.CreatedAtUtc,
            row.Request.JiraKey,
            row.Request.Type,
            Title = privateTitle != null && row.Request.Visibility == HelpdeskVisibility.Private
                && !(canOwn && row.Request.AuthorId == userId && row.Request.AuthorPeriodId == periodId) ? privateTitle : row.Request.Title,
            row.Request.Status,
            row.Request.StatusChangedAtUtc,
            row.Request.TenantId,
            row.Request.AuthorId,
            row.Request.AuthorPeriodId,
            row.Request.Visibility,
            row.Unseen,
        }).ApplySearch(query.Search, item => item.Title, item => item.JiraKey);
        var count = await visible.Take(HelpdeskRequestPageResponse.CountLimit + 1).CountAsync(ct);
        var page = await visible.ToCursorResultAsync(query, item => item.CreatedAtUtc, item => item.Id, ct);
        var rows = page.Items.Select(item => new HelpdeskRequestRow(
            new HelpdeskRequestListItemResponse(item.Id, item.JiraKey, item.Type, item.Title, item.Status,
                item.StatusChangedAtUtc, item.CreatedAtUtc, item.Visibility == HelpdeskVisibility.Private, null, item.Unseen),
            new HelpdeskRequestScope(item.TenantId, item.AuthorId, item.AuthorPeriodId, item.Visibility, item.Status), own)).ToArray();
        return new HelpdeskRequestPageRow(new(rows, page.NextCursor, page.HasMore), count, unseen);
    }

    private (IQueryable<HelpdeskRequest> Mine, IQueryable<Guid> Pending) OwnInbox(HelpdeskMemberAccess member)
    {
        var tenantId = tenant.RequiredTenantId;
        var mine = HelpdeskParticipationPolicy.Current(context, tenantId, member);
        var facts = context.Set<HelpdeskFact>().AsNoTracking()
            .Where(fact => fact.TenantId == tenantId && fact.WithdrawnAtUtc == null);
        // La clave de participación es única por pedido, cuenta y período. Varios hechos cuentan una sola vez.
        var pending = mine.Where(row => facts.Any(fact =>
            fact.RequestId == row.RequestId && fact.Revision > row.SeenRevision));
        return (mine.Select(row => row.Request), pending.Select(row => row.RequestId));
    }

    public Task<HelpdeskRequestAccessRow?> FindScopeAsync(Guid id, CancellationToken ct, HelpdeskMemberAccess? member = null) =>
        ScopeAsync(Requests().Where(item => item.Id == id), member, ct);

    public Task<HelpdeskRequestAccessRow?> FindCaptureScopeAsync(Guid id, Guid fileId, CancellationToken ct,
        HelpdeskMemberAccess? member = null) =>
        ScopeAsync(Requests().Where(item => item.Id == id && context.Set<HelpdeskRequestFile>().Any(file =>
            file.TenantId == item.TenantId && file.RequestId == item.Id && file.FileId == fileId)), member, ct);

    private Task<HelpdeskRequestAccessRow?> ScopeAsync(IQueryable<HelpdeskRequest> requests,
        HelpdeskMemberAccess? member, CancellationToken ct)
    {
        var participation = HelpdeskParticipationPolicy.Current(context, tenant.RequiredTenantId, member);
        return requests.Select(item => new HelpdeskRequestAccessRow(new HelpdeskRequestScope(item.TenantId, item.AuthorId,
                item.AuthorPeriodId, item.Visibility, item.Status), participation.Any(row => row.RequestId == item.Id)))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> ListFollowerIdsAsync(Guid requestId, Guid? afterUserId, int limit, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, PagedRequest.MaxPageSize);
        var tenantId = tenant.RequiredTenantId;
        var followers =
            from row in context.Set<HelpdeskParticipant>().AsNoTracking()
            join request in Requests() on row.RequestId equals request.Id
            join member in MemberDirectoryReader.ActiveNoticePeriods(context, tenantId)
                on new { row.UserId, row.PeriodId } equals new { member.UserId, member.PeriodId }
            where row.TenantId == tenantId && row.RequestId == requestId && request.Visibility == HelpdeskVisibility.Shared
                && request.Status != HelpdeskRequestStatus.Deleted
                && (request.AuthorId != row.UserId || request.AuthorPeriodId != row.PeriodId)
            select row.UserId;
        if (afterUserId is { } after) followers = followers.Where(id => id.CompareTo(after) > 0);
        return await followers.OrderBy(id => id).Take(limit).ToArrayAsync(ct);
    }

    public Task<string?> FindTitleAsync(Guid id, HelpdeskRequestScope scope, CancellationToken ct) =>
        SameAuthor(id, scope).Select(item => item.Title).SingleOrDefaultAsync(ct);

    public Task<HelpdeskRequestListItemResponse?> FindSummaryAsync(Guid id, HelpdeskRequestScope scope, CancellationToken ct) =>
        SameAuthor(id, scope).Where(item => item.Visibility == scope.Visibility && item.Status == scope.Status)
            .Select(item => new HelpdeskRequestListItemResponse(item.Id, item.JiraKey, item.Type, item.Title,
                item.Status, item.StatusChangedAtUtc, item.CreatedAtUtc, item.Visibility == HelpdeskVisibility.Private, null))
            .SingleOrDefaultAsync(ct);

    public Task<HelpdeskRequestDetailResponse?> FindDetailAsync(Guid id, HelpdeskRequestScope scope, CancellationToken ct) =>
        SameAuthor(id, scope).Where(item => item.Status == scope.Status && item.Visibility == scope.Visibility)
            .Select(item => new HelpdeskRequestDetailResponse(
                new HelpdeskRequestListItemResponse(item.Id, item.JiraKey, item.Type, item.Title, item.Status,
                    item.StatusChangedAtUtc, item.CreatedAtUtc, item.Visibility == HelpdeskVisibility.Private, null),
                item.Description, item.Origin, item.Screen,
                context.Set<HelpdeskRequestFile>().AsNoTracking()
                    .Where(file => file.TenantId == item.TenantId && file.RequestId == item.Id)
                    .OrderBy(file => file.Position).Take(HelpdeskSettingsLimits.MaxCaptures)
                    .Select(file => new HelpdeskCaptureResponse(file.FileId, file.Position)).ToArray(),
                new HelpdeskRequestCapabilities(true))
            { Version = item.Version }).SingleOrDefaultAsync(ct);

    public Task<HelpdeskConversationStateRow?> ConversationAsync(Guid id, HelpdeskMemberAccess member, CancellationToken ct)
    {
        var participation = HelpdeskParticipationPolicy.Current(context, tenant.RequiredTenantId, member);
        return Requests().Where(r => r.Id == id && r.TenantId == member.TenantId)
            .Select(r => new HelpdeskConversationStateRow(
                new HelpdeskRequestScope(r.TenantId, r.AuthorId, r.AuthorPeriodId, r.Visibility, r.Status),
                r.Type, r.Version, r.DeliveryState, r.JiraId != null,
                participation.Any(row => row.RequestId == r.Id),
                context.Set<HelpdeskMessage>().Any(m => m.TenantId == r.TenantId && m.RequestId == r.Id
                    && (m.DeliveryState == HelpdeskDeliveryState.Pending || m.DeliveryState == HelpdeskDeliveryState.Uncertain)),
                r.Resolution, r.ConfirmedResolution, r.ClosedAtUtc,
                r.Origin == HelpdeskRequestOrigin.Web || r.Origin == HelpdeskRequestOrigin.Assistant || r.Origin == HelpdeskRequestOrigin.WhatsApp))
            .SingleOrDefaultAsync(ct);
    }

    private IQueryable<HelpdeskRequest> Requests()
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<HelpdeskRequest>().AsNoTracking().Where(item => item.TenantId == tenantId);
    }

    // Un cambio de estado no invalida el recibo original. El detalle sí requiere el estado autorizado.
    private IQueryable<HelpdeskRequest> SameAuthor(Guid id, HelpdeskRequestScope scope) =>
        Requests().Where(item => item.Id == id && item.TenantId == scope.TenantId && item.AuthorId == scope.AuthorId
            && item.AuthorPeriodId == scope.AuthorPeriodId);
}
