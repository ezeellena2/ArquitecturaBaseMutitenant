namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Roles asignados a una credencial vigente en la organización del pedido.</summary>
public interface IIntegrationPermissionReader
{
    Task<IntegrationPermissionGrants?> FindActiveGrantsAsync(Guid credentialId, CancellationToken cancellationToken);
}

public sealed record IntegrationPermissionGrants(IReadOnlyList<string> Organization,
    IReadOnlyDictionary<Guid, IReadOnlyList<string>> ByCompany);
