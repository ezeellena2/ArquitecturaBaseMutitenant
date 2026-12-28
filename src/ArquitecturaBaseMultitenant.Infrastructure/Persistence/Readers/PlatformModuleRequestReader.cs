using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Bandeja de Plataforma. Pagina antes de traer las vías, y busca por nombre o dirección de la organización.</summary>
internal sealed class PlatformModuleRequestReader(ApplicationDbContext context) : IPlatformModuleRequestReader
{
    private static readonly SortMap<RequestSortRow> Sort = new()
    {
        ["organizationName"] = row => row.Organization.Name,
        ["state"] = row => row.Request.State,
        ["requestedAtUtc"] = row => row.Request.RequestedAtUtc,
    };

    public Task<ModuleRequestTargetRow?> FindTargetAsync(Guid id, string[] keys, CancellationToken ct) =>
        context.ModuleRequests.AsNoTracking().Where(row => row.Id == id && keys.Contains(row.FeatureKey))
            .Select(row => new ModuleRequestTargetRow(row.TenantId, row.FeatureKey)).SingleOrDefaultAsync(ct);

    public Task<PagedResult<PlatformModuleRequestRow>> ListAsync(ListModuleRequestsRequest request, string[] keys, CancellationToken ct)
    {
        var rows = Filter(request, keys);
        var ordered = SortDescriptor.Parse(request.Sort) is { } sort
            ? rows.ApplySort(sort, Sort, new SortDescriptor("requestedAtUtc", true), row => row.Request.Id)
            : rows.OrderByDescending(row => row.Request.State == ModuleRequestState.Pending)
                .ThenByDescending(row => row.Request.RequestedAtUtc).ThenBy(row => row.Request.Id);
        return Project(ordered).ToPagedResultAsync(request, ct);
    }

    public async Task<ModuleRequestFilterCounts> CountAsync(ListModuleRequestsRequest request, string[] keys, CancellationToken ct)
    {
        var statuses = await Filter(request with { Status = null }, keys).GroupBy(row => row.Request.State)
            .OrderBy(group => group.Key).Select(group => new ModuleRequestStatusCount(group.Key, group.Count())).ToArrayAsync(ct);
        var modules = await Filter(request with { Key = null }, keys).GroupBy(row => row.Request.FeatureKey)
            .OrderBy(group => group.Key).Select(group => new ModuleRequestKeyCount(group.Key, group.Count())).ToArrayAsync(ct);
        return new ModuleRequestFilterCounts(await Filter(request, keys).CountAsync(ct), statuses, modules);
    }

    private IQueryable<RequestSortRow> Filter(ListModuleRequestsRequest request, string[] keys)
    {
        var tenants = context.Tenants.AsNoTracking().Where(row => row.Kind == TenantKind.Business)
            .ApplySearch(request.Search, row => row.Name, row => row.Slug);
        var query = context.ModuleRequests.AsNoTracking().Where(row => keys.Contains(row.FeatureKey));
        if (request.Status is { } state) query = query.Where(row => row.State == state);
        if (!string.IsNullOrWhiteSpace(request.Key)) query = query.Where(row => row.FeatureKey == request.Key);
        return from row in query
               join tenant in tenants on row.TenantId equals tenant.Id
               select new RequestSortRow { Request = row, Organization = tenant };
    }

    private IQueryable<PlatformModuleRequestRow> Project(IQueryable<RequestSortRow> rows) =>
        from item in rows
        let request = item.Request
        select new PlatformModuleRequestRow(request.Id, request.TenantId, item.Organization.Name, item.Organization.Slug,
            item.Organization.Status, request.FeatureKey,
            context.ModuleOffers.Any(offer => offer.FeatureKey == request.FeatureKey && offer.IsOffered), request.State,
            new ModuleRequestActor(request.RequestedByUserId, context.Users
                .Where(user => user.Id == request.RequestedByUserId && user.DeletedAtUtc == null)
                .Select(user => user.DisplayName).FirstOrDefault()), request.RequestedAtUtc,
            request.DecidedByUserId == null ? null : new ModuleRequestActor(request.DecidedByUserId.Value, context.Users
                .Where(user => user.Id == request.DecidedByUserId && user.DeletedAtUtc == null)
                .Select(user => user.DisplayName).FirstOrDefault()),
            request.DecidedAtUtc, request.Reason, request.PublicReason, request.ExpiresOn,
            context.ModuleRequests.Where(previous => previous.TenantId == request.TenantId && previous.FeatureKey == request.FeatureKey
                    && previous.Id != request.Id && previous.DecidedAtUtc != null && previous.DecidedAtUtc <= request.RequestedAtUtc)
                .OrderByDescending(previous => previous.DecidedAtUtc).ThenByDescending(previous => previous.Id)
                .Select(previous => new ModulePreviousDecision(previous.State, previous.DecidedAtUtc!.Value,
                    previous.Reason, previous.PublicReason, previous.ExpiresOn)).FirstOrDefault(), request.Version,
            context.TenantFeatures.Where(grant => grant.TenantId == request.TenantId && grant.FeatureKey == request.FeatureKey)
                .Select(grant => new TenantFeatureRow(grant.FeatureKey, grant.Enabled, grant.Source, grant.ExpiresAtUtc,
                    grant.Version, grant.ExpiresOn, grant.EnabledSinceUtc, grant.EndedAtUtc)).ToArray());

    /// <summary>Las claves de orden vienen del pedido y de su organización.</summary>
    private sealed class RequestSortRow
    {
        public required ModuleRequest Request { get; init; }
        public required Tenant Organization { get; init; }
    }
}
