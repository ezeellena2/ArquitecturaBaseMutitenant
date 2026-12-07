namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;

/// <summary>Batch display metadata for an already authorized page. Accounts whose deletion has begun have no display metadata.</summary>
public interface IUserDisplayNameReader
{
    Task<IReadOnlyDictionary<Guid, string>> FindAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>
    /// Para un reporte que se descarga: el nombre, o el correo a medias (<see cref="Domain.ValueObjects.Email.MaskedDisplayValue"/>)
    /// cuando la persona no tiene nombre, así dos personas sin nombre no quedan como filas iguales.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>> FindLabelsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
