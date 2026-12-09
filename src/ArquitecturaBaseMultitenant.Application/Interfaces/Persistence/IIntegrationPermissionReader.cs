namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Roles asignados a una credencial vigente en la organización del pedido.</summary>
public interface IIntegrationPermissionReader
{
    Task<IntegrationPermissionGrantsRow?> FindActiveGrantsAsync(Guid credentialId, CancellationToken cancellationToken);
}

public sealed record IntegrationPermissionGrantsRow(IReadOnlyList<string> Organization,
    IReadOnlyDictionary<Guid, IReadOnlyList<string>> ByCompany);
