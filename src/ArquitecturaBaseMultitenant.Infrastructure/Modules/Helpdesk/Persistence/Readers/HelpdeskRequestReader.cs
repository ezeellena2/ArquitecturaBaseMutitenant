using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Aplica organización y período antes de buscar, contar y paginar. La lista nunca carga el cuerpo del pedido.</summary>
internal sealed class HelpdeskRequestReader(ApplicationDbContext context, ITenantContext tenant) : IHelpdeskRequestReader
{
    public async Task<HelpdeskRequestPageRow> ListAsync(HelpdeskRequestsQuery query, HelpdeskReadAccess access,
        bool own, string? privateTitle, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var requests = Requests().Where(item => item.TenantId == access.TenantId);
        if (own)
        {
            if (access.Member is not { CanRequest: true } member) return new(new([], null, false), 0);
            var participation = context.Set<HelpdeskParticipant>().AsNoTracking()
                .Where(row => row.TenantId == tenantId && row.UserId == member.UserId && row.PeriodId == member.PeriodId);
            requests = requests.Where(item => item.AuthorId == member.UserId && item.AuthorPeriodId == member.PeriodId
                && participation.Any(row => row.RequestId == item.Id));
        }
        else if (query.RequestedByUserId is { } authorId)
        {
            requests = requests.Where(item => item.AuthorId == authorId);
        }

        if (query.Type is { } type) requests = requests.Where(item => item.Type == type);
        if (query.CreatedFromUtc is { } from) requests = requests.Where(item => item.CreatedAtUtc >= from);
        if (query.CreatedToUtc is { } to) requests = requests.Where(item => item.CreatedAtUtc < to);
        if (query.Status == "Open")
            requests = requests.Where(item => item.Status == HelpdeskRequestStatus.Received || item.Status == HelpdeskRequestStatus.InProgress);
        else if (query.Status is { } status)
        {
            var exact = Enum.Parse<HelpdeskRequestStatus>(status);
            requests = requests.Where(item => item.Status == exact);
        }

        // El filtro, el total y el cursor operan sobre el título que se puede entregar. Una coincidencia
        // en un título oculto revelaría información aunque se sustituyera después de leer la página.
        var canOwn = access.Member is { CanRequest: true };
        var userId = access.Member?.UserId;
        var periodId = access.Member?.PeriodId;
        var visible = requests.Select(item => new
        {
            item.Id,
            item.CreatedAtUtc,
            item.JiraKey,
            item.Type,
            Title = privateTitle != null && item.Visibility == HelpdeskVisibility.Private
                && !(canOwn && item.AuthorId == userId && item.AuthorPeriodId == periodId) ? privateTitle : item.Title,
            item.Status,
            item.StatusChangedAtUtc,
            item.TenantId,
            item.AuthorId,
            item.AuthorPeriodId,
            item.Visibility,
        }).ApplySearch(query.Search, item => item.Title, item => item.JiraKey);
        var count = await visible.Take(HelpdeskRequestPageResponse.CountLimit + 1).CountAsync(ct);
        var page = await visible.ToCursorResultAsync(query, item => item.CreatedAtUtc, item => item.Id, ct);
        var rows = page.Items.Select(item => new HelpdeskRequestRow(
            new HelpdeskRequestListItemResponse(item.Id, item.JiraKey, item.Type, item.Title, item.Status,
                item.StatusChangedAtUtc, item.CreatedAtUtc, item.Visibility == HelpdeskVisibility.Private, null),
            new HelpdeskRequestScope(item.TenantId, item.AuthorId, item.AuthorPeriodId, item.Visibility, item.Status))).ToArray();
        return new HelpdeskRequestPageRow(new(rows, page.NextCursor, page.HasMore), count);
    }

    public Task<HelpdeskRequestAccessRow?> FindScopeAsync(Guid id, CancellationToken ct) =>
        ScopeAsync(Requests().Where(item => item.Id == id), ct);

    public Task<HelpdeskRequestAccessRow?> FindCaptureScopeAsync(Guid id, Guid fileId, CancellationToken ct) =>
        ScopeAsync(Requests().Where(item => item.Id == id && context.Set<HelpdeskRequestFile>().Any(file =>
            file.TenantId == item.TenantId && file.RequestId == item.Id && file.FileId == fileId)), ct);

    private static Task<HelpdeskRequestAccessRow?> ScopeAsync(IQueryable<HelpdeskRequest> requests, CancellationToken ct) =>
        requests
            .Select(item => new HelpdeskRequestAccessRow(new HelpdeskRequestScope(item.TenantId, item.AuthorId,
                item.AuthorPeriodId, item.Visibility, item.Status)))
            .SingleOrDefaultAsync(ct);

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
                new HelpdeskRequestCapabilities(true))).SingleOrDefaultAsync(ct);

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
