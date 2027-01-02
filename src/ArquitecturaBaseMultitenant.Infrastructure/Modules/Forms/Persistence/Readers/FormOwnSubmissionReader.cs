using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Proyecta todas las planillas propias en una página, sin consultar una vez por formulario.</summary>
internal sealed class FormOwnSubmissionReader(ApplicationDbContext context, ITenantContext tenant) : IFormOwnSubmissionReader
{
    public async Task<PagedResult<FormOwnSubmissionRow>> ListAsync(Guid userId, FormOwnSubmissionRequest request, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var rows = from record in context.Set<FormRecord>().AsNoTracking()
                   where record.TenantId == tenantId && record.RespondentUserId == userId && record.SupersededAtUtc == null
                       && (request.State == null || record.State == request.State)
                   join form in context.Set<FormDefinition>().AsNoTracking().Where(row => row.TenantId == tenantId)
                       on record.DefinitionId equals form.Id
                   join state in context.Set<FormDefinitionState>().AsNoTracking().Where(row => row.TenantId == tenantId)
                       on form.Id equals state.DefinitionId
                   where state.ActiveVersionId != null
                   orderby record.SubmittedAtUtc descending, record.Id descending
                   select new { form.Name, form.Prefix, record.Number, record.State, record.SubmittedAtUtc };
        var page = await rows.ToPagedResultAsync(request, ct);
        return page.Map(row => new FormOwnSubmissionRow(row.Name, FormRecord.FormatDisplayNumber(row.Prefix, row.Number),
            row.State.ToString(), row.SubmittedAtUtc));
    }

    public async Task<IReadOnlyCollection<Guid>> ListVisibleFormsAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        Guid[] ids = [.. formIds];
        return await context.Set<FormDefinitionState>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && ids.Contains(row.DefinitionId) && row.ActiveVersionId != null)
            .Select(row => row.DefinitionId).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyCollection<Guid>> ListPresentAsync(Guid userId, IReadOnlyCollection<Guid> recordIds, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        Guid[] ids = [.. recordIds];
        return await context.Set<FormRecord>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && ids.Contains(row.Id) && row.RespondentUserId == userId && row.SupersededAtUtc == null)
            .Select(row => row.Id).ToArrayAsync(ct);
    }
}
