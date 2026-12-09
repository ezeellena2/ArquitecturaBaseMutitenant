namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Proyección de nombres de actores de integración en la organización activa.</summary>
public interface IIntegrationAuditActorReader
{
    Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IReadOnlyCollection<Guid> credentialIds, CancellationToken cancellationToken);
}
