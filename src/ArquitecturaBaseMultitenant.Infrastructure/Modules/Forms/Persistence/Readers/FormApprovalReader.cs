using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Consulta las aprobaciones de la organización activa con los mismos filtros para la cola, Inicio y la campana.</summary>
internal sealed class FormApprovalReader(ApplicationDbContext context, ITenantContext tenant) : IFormApprovalReader
{
    public Task<Guid?> FindReviewerAsync(Guid documentId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<FormDocument>().AsNoTracking().Where(row => row.TenantId == tenantId && row.Id == documentId)
            .Select(row => row.ReviewedByUserId).SingleOrDefaultAsync(ct);
    }

    public Task<Guid?> FindRespondentAsync(Guid recordId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<FormRecord>().AsNoTracking().Where(row => row.TenantId == tenantId && row.Id == recordId)
            .Select(row => row.RespondentUserId).SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> ListCorrectorsAsync(Guid definitionId, Guid revisionId, CancellationToken ct) =>
        await Correctors(definitionId, revisionId).Distinct().ToArrayAsync(ct);

    public Task<bool> HasCorrectedAsync(Guid definitionId, Guid revisionId, Guid userId, CancellationToken ct) =>
        Correctors(definitionId, revisionId).AnyAsync(id => id == userId, ct);

    private IQueryable<Guid> Correctors(Guid definitionId, Guid revisionId) =>
        FormApprovalQueryFilters.Correctors(context, tenant.RequiredTenantId)
            .Where(row => row.DefinitionId == definitionId && row.HeadId == revisionId)
            .Select(row => row.UserId);

    public Task<string?> FindRejectionReasonAsync(Guid definitionId, Guid recordId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<FormApprovalTask>().AsNoTracking().Where(task => task.TenantId == tenantId
                && task.DefinitionId == definitionId && task.RecordId == recordId && task.State == FormApprovalState.Rejected)
            .OrderByDescending(task => task.RequestedAtUtc).ThenByDescending(task => task.Id).Select(task => task.Reason)
            .FirstOrDefaultAsync(ct);
    }

    public Task<bool> CanSeeFormAsync(Guid definitionId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return (from form in context.Set<FormDefinition>().AsNoTracking()
                join state in context.Set<FormDefinitionState>().AsNoTracking().Where(state => state.TenantId == tenantId)
                    on form.Id equals state.DefinitionId
                where form.TenantId == tenantId && form.Id == definitionId && state.ActiveVersionId != null
                select form.Id).AnyAsync(ct);
    }

    public Task<PagedResult<FormApprovalQueueRow>> ListAsync(Guid definitionId, FormApprovalViewer viewer,
        FormApprovalPageRequest request, CancellationToken ct) =>
        Queue(Pending(viewer).Where(task => task.DefinitionId == definitionId)
            .OrderBy(task => task.RequestedAtUtc).ThenBy(task => task.Id), viewer).ToPagedResultAsync(request, ct);

    public Task<FormApprovalQueueRow?> FindAsync(Guid definitionId, Guid taskId, FormApprovalViewer viewer, CancellationToken ct) =>
        Queue(Pending(viewer).Where(task => task.DefinitionId == definitionId && task.Id == taskId), viewer).SingleOrDefaultAsync(ct);

    public async Task<FormApprovalQueueContinuationRow?> ContinueAsync(Guid definitionId, Guid taskId, FormApprovalViewer viewer,
        FormApprovalContinuationRequest request, CancellationToken ct)
    {
        var tasks = Pending(viewer).Where(task => task.DefinitionId == definitionId);
        var anchor = await tasks.Where(task => task.Id == taskId).Select(task => new { task.Id, task.RequestedAtUtc }).SingleOrDefaultAsync(ct);
        if (anchor is null) return null;

        var older = tasks.Where(task => task.RequestedAtUtc < anchor.RequestedAtUtc
            || (task.RequestedAtUtc == anchor.RequestedAtUtc && task.Id.CompareTo(anchor.Id) < 0));
        var position = await older.CountAsync(ct) + 1;
        var total = await tasks.CountAsync(ct);
        var next = request.Direction == "previous"
            ? older.OrderByDescending(task => task.RequestedAtUtc).ThenByDescending(task => task.Id)
            : tasks.Where(task => task.RequestedAtUtc > anchor.RequestedAtUtc
                || (task.RequestedAtUtc == anchor.RequestedAtUtc && task.Id.CompareTo(anchor.Id) > 0))
                .OrderBy(task => task.RequestedAtUtc).ThenBy(task => task.Id);
        var items = await Queue(next.Take(request.Limit), viewer).ToArrayAsync(ct);
        return new FormApprovalQueueContinuationRow(items, position, total);
    }

    public Task<PagedResult<FormApprovalGroupRow>> ListPendingAsync(FormApprovalViewer viewer, FormApprovalPageRequest request,
        CancellationToken ct) =>
        Groups(viewer, request.Search, request.FolderId, request.WithoutFolder).OrderByDescending(group => group.Count).ThenBy(group => group.Name)
            .ThenBy(group => group.DefinitionId).ToPagedResultAsync(request, ct);

    public Task<PagedResult<FormApprovalGroupRow>> ListHomePendingAsync(FormApprovalViewer viewer, FormApprovalPageRequest request,
        CancellationToken ct) =>
        Groups(viewer, search: null).OrderBy(group => group.FirstRequestedAtUtc).ThenBy(group => group.DefinitionId)
            .ToPagedResultAsync(request, ct);

    public async Task<IReadOnlyList<FormApprovalGroupRow>> ListNotificationsAsync(FormApprovalViewer viewer, int limit, CancellationToken ct) =>
        await Groups(viewer, search: null).OrderByDescending(group => group.LastRequestedAtUtc).ThenBy(group => group.DefinitionId)
            .Take(limit).ToArrayAsync(ct);

    public Task<bool> HasPendingAsync(Guid definitionId, FormApprovalViewer viewer, CancellationToken ct) =>
        Pending(viewer).AnyAsync(task => task.DefinitionId == definitionId, ct);

    private IQueryable<FormApprovalTask> Pending(FormApprovalViewer viewer) =>
        FormApprovalQueryFilters.Pending(context, tenant.RequiredTenantId, viewer);

    private IQueryable<FormApprovalQueueRow> Queue(IQueryable<FormApprovalTask> tasks, FormApprovalViewer viewer)
    {
        var tenantId = tenant.RequiredTenantId;
        return from task in tasks
               join record in context.Set<FormRecord>().AsNoTracking().Where(row => row.TenantId == tenantId)
                   on task.RecordId equals record.Id
               join form in context.Set<FormDefinition>().AsNoTracking().Where(row => row.TenantId == tenantId)
                   on task.DefinitionId equals form.Id
               join role in context.Set<Role>().AsNoTracking().Where(row => row.TenantId == tenantId)
                   on task.RoleId equals role.Id
               select new FormApprovalQueueRow(task.Id, record.Id, record.Number, form.Prefix, record.SubmittedAtUtc,
                   role.Name, form.Name, viewer.CanReadRecords ? record.RespondentKind : null,
                   viewer.CanReadRecords ? record.RespondentUserId ?? record.RespondentContactId : null,
                   task.Version, task.RejectReasonRequired);
    }

    private IQueryable<FormApprovalGroupRow> Groups(FormApprovalViewer viewer, string? search,
        Guid? folderId = null, bool withoutFolder = false)
    {
        var tenantId = tenant.RequiredTenantId;
        var forms = FormFolderQueryFilters.FilterForms(
                context, tenantId, context.Set<FormDefinition>().AsNoTracking().Where(form => form.TenantId == tenantId),
                folderId, withoutFolder)
            .ApplySearch(search, form => form.Name);
        var tasks = Pending(viewer);
        var counts = tasks.GroupBy(task => task.DefinitionId).Select(group => new
        {
            DefinitionId = group.Key,
            Count = group.Count(),
            FirstRequestedAtUtc = group.Min(task => task.RequestedAtUtc),
            LastRequestedAtUtc = group.Max(task => task.RequestedAtUtc),
        });
        return from form in forms
               join count in counts on form.Id equals count.DefinitionId
               select new FormApprovalGroupRow
               {
                   DefinitionId = form.Id,
                   Name = form.Name,
                   Count = count.Count,
                   FirstTaskId = tasks.Where(task => task.DefinitionId == form.Id)
                       .OrderBy(task => task.RequestedAtUtc).ThenBy(task => task.Id).Select(task => task.Id).First(),
                   LastTaskId = tasks.Where(task => task.DefinitionId == form.Id)
                       .OrderByDescending(task => task.RequestedAtUtc).ThenByDescending(task => task.Id)
                       .Select(task => task.Id).First(),
                   FirstRequestedAtUtc = count.FirstRequestedAtUtc,
                   LastRequestedAtUtc = count.LastRequestedAtUtc,
               };
    }
}
