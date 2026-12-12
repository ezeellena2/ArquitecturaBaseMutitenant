using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormRecordActionReader(ApplicationDbContext context, ITenantContext tenant) : IFormRecordActionReader
{
    public Task<FormRecordActionRow?> FindByIdAsync(Guid formId, Guid recordId, CancellationToken ct) =>
        ReadAsync(InForm(formId).Where(record => record.Id == recordId), ct);

    public Task<FormRecordActionRow?> FindCurrentByNumberAsync(Guid formId, int number, CancellationToken ct) =>
        ReadAsync(InForm(formId).Where(record => record.Number == number && record.SupersededAtUtc == null), ct);

    private IQueryable<FormRecord> InForm(Guid formId) => context.Set<FormRecord>().AsNoTracking()
        .Where(record => record.TenantId == tenant.RequiredTenantId && record.DefinitionId == formId);

    private static Task<FormRecordActionRow?> ReadAsync(IQueryable<FormRecord> query, CancellationToken ct) => query
        .Select(record => new FormRecordActionRow(record.Id, record.Number, record.Version, record.State, record.RespondentUserId))
        .SingleOrDefaultAsync(ct);
}
