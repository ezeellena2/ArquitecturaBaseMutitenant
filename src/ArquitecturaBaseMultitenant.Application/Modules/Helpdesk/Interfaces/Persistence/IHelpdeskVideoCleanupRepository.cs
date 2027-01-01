namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>El vencimiento más el margen de reanudación determinan el corte de la limpieza.</summary>
public interface IHelpdeskVideoCleanupRepository
{
    Task<Guid[]> ExpiredOrganizationsAsync(DateTime beforeUtc, Guid after, int take, CancellationToken ct);

    /// <summary>Cuenta todas las reservas retiradas. Solo devuelve los archivos que no pasaron a un pedido.</summary>
    Task<(int Removed, Guid[] FileIds)> RemoveExpiredAsync(DateTime beforeUtc, int take, CancellationToken ct);
}
