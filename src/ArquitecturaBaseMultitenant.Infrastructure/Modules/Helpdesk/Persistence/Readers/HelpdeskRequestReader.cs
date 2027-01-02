using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Aplica organización y período antes de buscar, contar y paginar. La descripción se busca y nunca se carga.</summary>
internal sealed class HelpdeskRequestReader(ApplicationDbContext context, ITenantContext tenant) : IHelpdeskRequestReader
{
    public async Task<HelpdeskRequestPageRow> ListAsync(HelpdeskRequestsQuery query, HelpdeskReadAccess access,
        bool own, string? privateTitle, CancellationToken ct)
    {
        var unseen = 0;
        if (own)
        {
            if (access is not { Member: { CanRequest: true } member, CredentialId: null }
                || access.TenantId != member.TenantId || member.TenantId != tenant.RequiredTenantId)
                return new(new([], null, false), 0);
            // El contador web precede incluso a la búsqueda y al filtro de novedades.
            if (privateTitle is null)
                unseen = await OwnInbox(member).Pending.Take(HelpdeskRequestPageResponse.CountLimit + 1).CountAsync(ct);
        }
        else if (!CanListAll(access))
            return new(new([], null, false), 0);

        var visible = Visible(query, access, own, privateTitle);
        var count = await visible.Take(HelpdeskRequestPageResponse.CountLimit + 1).CountAsync(ct);
        // La tanda siguiente parte de una fila que la persona ve, aunque ya no cumpla los filtros.
        var page = query.Sort is null or HelpdeskRequestsQuery.DefaultSort
            ? await visible.ToCursorResultAsync(query, item => item.CreatedAtUtc, item => item.Id, ct)
            : await visible.ToSortedCursorResultAsync(Visible(query.WithoutFilters(), access, own, privateTitle), query,
                SortDescriptor.Parse(query.Sort), Sort, DefaultSort, (item => item.CreatedAtUtc, item => item.Id), ct);
        return Page(page, own, count, unseen);
    }

    private static readonly SortDescriptor DefaultSort = SortDescriptor.Parse(HelpdeskRequestsQuery.DefaultSort)!;
    private static readonly SortMap<ListRow> Sort = new()
    {
        ["createdAt"] = row => row.CreatedAtUtc,
        ["title"] = row => row.Title,
        ["type"] = row => row.Improvement,
        ["status"] = row => row.Status,
        // SOP-9 va antes que SOP-10.
        ["number"] = row => new { Length = row.Number == null ? 0 : row.Number.Length, row.Number },
    };

    private IQueryable<ListRow> Visible(HelpdeskRequestsQuery query, HelpdeskReadAccess access, bool own, string? privateTitle)
    {
        var inbox = Requests().Where(item => item.TenantId == access.TenantId).Select(item => new { Request = item, Unseen = false });
        if (own)
        {
            var (mine, pending) = OwnInbox(access.Member!);
            inbox = mine.Select(item => new { Request = item, Unseen = (privateTitle == null || query.OnlyUnseen) && pending.Contains(item.Id) });
        }

        if (!own && query.RequestedByUserId is { } authorId)
            inbox = inbox.Where(row => row.Request.AuthorId == authorId);
        if (query.OnlyUnseen) inbox = inbox.Where(row => row.Unseen);
        if (query.Type is { } type) inbox = inbox.Where(row => row.Request.Type == type);

        // Primero se sustituyen los privados. No se puede buscar ni contar por un título o una descripción ocultos.
        var canOwn = access.Member is { CanRequest: true };
        var userId = access.Member?.UserId;
        var periodId = access.Member?.PeriodId;
        var visible = inbox.Select(row => new
        {
            row.Request,
            row.Unseen,
            Hidden = privateTitle != null && row.Request.Visibility == HelpdeskVisibility.Private
                && !(canOwn && row.Request.AuthorId == userId && row.Request.AuthorPeriodId == periodId),
        }).Select(row => new
        {
            row.Request,
            row.Unseen,
            Title = row.Hidden ? privateTitle : row.Request.Title,
            Description = row.Hidden ? null : row.Request.Description,
        }).ApplySearch(query.Search, row => row.Title, row => row.Request.JiraKey, row => row.Description).Select(row => new ListRow
        {
            Id = row.Request.Id,
            CreatedAtUtc = row.Request.CreatedAtUtc,
            Number = row.Request.JiraKey,
            Improvement = row.Request.Type == HelpdeskRequestType.Improvement,
            Title = row.Title!,
            Status = row.Request.Status,
            StatusChangedAtUtc = row.Request.StatusChangedAtUtc,
            TenantId = row.Request.TenantId,
            AuthorId = row.Request.AuthorId,
            AuthorPeriodId = row.Request.AuthorPeriodId,
            IsPrivate = row.Request.Visibility == HelpdeskVisibility.Private,
            Unseen = row.Unseen,
            Incident = false,
        });
        if (!own && query is { RequestedByUserId: null, OnlyUnseen: false, Type: null or HelpdeskRequestType.Problem })
            visible = visible.Concat(Incidents(access.TenantId).ApplySearch(query.Search, item => item.Title, item => item.Number));
        if (query.CreatedFromUtc is { } from) visible = visible.Where(row => row.CreatedAtUtc >= from);
        if (query.CreatedToUtc is { } to) visible = visible.Where(row => row.CreatedAtUtc < to);
        return query.SelectedStatuses() is { } statuses ? visible.Where(row => statuses.Contains(row.Status)) : visible;
    }

    private bool CanListAll(HelpdeskReadAccess access) =>
        access.CanReadAll && access.TenantId != Guid.Empty && access.TenantId == tenant.RequiredTenantId
        && (access is { CredentialId: null, Member: { CanReadAll: true } actor } && actor.TenantId == access.TenantId
                && actor.UserId != Guid.Empty && actor.PeriodId != Guid.Empty
            || access is { Member: null, CredentialId: { } key } && key != Guid.Empty);

    // H4. La única fuente de Sistema es la proyección de la organización. Ni siquiera se lee la tabla del diagnóstico.
    private IQueryable<ListRow> Incidents(Guid tenantId)
    {
        var title = HelpdeskTexts.Get("Request.SystemFailureTitle", CultureInfo.CurrentUICulture);
        return context.Set<HelpdeskIncidentSummary>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.Status != HelpdeskRequestStatus.Deleted)
            .Select(row => new ListRow
            {
                Id = row.Id,
                CreatedAtUtc = row.OccurredAtUtc,
                Number = row.Reference,
                Improvement = false,
                Title = title,
                Status = row.Status,
                StatusChangedAtUtc = row.OccurredAtUtc,
                TenantId = row.TenantId,
                AuthorId = null,
                AuthorPeriodId = null,
                IsPrivate = false,
                Unseen = false,
                Incident = true,
            });
    }

    private static HelpdeskRequestPageRow Page(CursorResult<ListRow> page, bool own, int count, int unseen)
    {
        var rows = page.Items.Select(item => new HelpdeskRequestRow(
            new HelpdeskRequestListItemResponse(item.Id, item.Number,
                item.Improvement ? HelpdeskRequestType.Improvement : HelpdeskRequestType.Problem, item.Title,
                item.Status, item.StatusChangedAtUtc, item.CreatedAtUtc, item.IsPrivate, null, item.Unseen)
            {
                SystemFailure = item.Incident ? new(item.Number!, item.CreatedAtUtc, item.Status) : null,
            },
            new HelpdeskRequestScope(item.TenantId, item.AuthorId, item.AuthorPeriodId,
                item.IsPrivate ? HelpdeskVisibility.Private : HelpdeskVisibility.Shared, item.Status), own)).ToArray();
        return new HelpdeskRequestPageRow(new(rows, page.NextCursor, page.HasMore), count, unseen);
    }

    private sealed class ListRow
    {
        public Guid Id { get; init; }
        public DateTime CreatedAtUtc { get; init; }
        public string? Number { get; init; }
        public bool Improvement { get; init; }
        public required string Title { get; init; }
        public HelpdeskRequestStatus Status { get; init; }
        public DateTime StatusChangedAtUtc { get; init; }
        public Guid TenantId { get; init; }
        public Guid? AuthorId { get; init; }
        public Guid? AuthorPeriodId { get; init; }
        public bool IsPrivate { get; init; }
        public bool Unseen { get; init; }
        public bool Incident { get; init; }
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
                (from link in context.Set<HelpdeskRequestFile>().AsNoTracking()
                 join file in context.Set<StoredFile>().AsNoTracking()
                     on new { link.TenantId, link.FileId } equals new { file.TenantId, FileId = file.Id }
                 where link.TenantId == item.TenantId && link.RequestId == item.Id
                     && file.PrimaryReleasedAtUtc == null && file.ReleasedAtUtc == null
                     && (file.Use == HelpdeskCapture.Use || file.Use == HelpdeskVideoGrant.Use)
                 orderby link.Position
                 select new HelpdeskCaptureResponse(link.FileId, link.Position, file.Use == HelpdeskVideoGrant.Use))
                    .Take(HelpdeskSettingsLimits.MaxCaptures + 1).ToArray(),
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
