using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormActionDeliveryEventRepository(ApplicationDbContext context, ITenantContext tenant)
    : IFormActionDeliveryEventRepository
{
    public void Add(FormActionDeliveryEvent entry)
    {
        context.RequireTransaction();
        context.Set<FormActionDeliveryEvent>().Add(entry);
    }

    public Task<bool> ExistsAsync(Guid id, CancellationToken ct) =>
        context.Set<FormActionDeliveryEvent>().Local.Any(row => row.Id == id)
            ? Task.FromResult(true)
            : Current().AnyAsync(row => row.Id == id, ct);

    public Task<bool> ContainsRetryAsync(FormActionDeliveryEvent request, CancellationToken ct) =>
        Current().AnyAsync(row => row.RecordId == request.RecordId && row.AtUtc == request.AtUtc
            && row.ExecutionId == request.ExecutionId && row.Kind == request.Kind && row.ActorUserId == request.ActorUserId, ct);

    private IQueryable<FormActionDeliveryEvent> Current() =>
        context.Set<FormActionDeliveryEvent>().AsNoTracking().Where(row => row.TenantId == tenant.RequiredTenantId);
}
