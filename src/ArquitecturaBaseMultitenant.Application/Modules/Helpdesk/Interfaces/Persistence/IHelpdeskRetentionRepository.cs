using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Descubrimiento paginado de vencimientos y dos retiros separados por base.</summary>
public interface IHelpdeskRetentionRepository
{
    Task<Guid[]> OrganizationsAsync(HelpdeskRetentionWindow window, Guid after, int take, CancellationToken ct);
    Task<Guid[]> DueAsync(HelpdeskRetentionWindow window, Guid after, int take, CancellationToken ct);
    Task<HelpdeskRequest[]> LockAsync(Guid[] ids, bool lockRequests, CancellationToken ct);
    Task<Guid[]> UnsettledAsync(Guid[] ids, CancellationToken ct);
    Task WithdrawAsync(Guid[] ids, CancellationToken ct);
    Task<Guid[]> PublishedAsync(Guid[] ids, CancellationToken ct);
    Task<Guid[]> DeleteAsync(HelpdeskRequest[] rows, CancellationToken ct);
}
