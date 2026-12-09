namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;

/// <summary>Comprueba que un token de acceso de una conexión abierta sigue vigente en el almacén de sesiones.</summary>
public interface ILiveNoticeTokenReader
{
    Task<bool> IsValidAsync(Guid tokenId, CancellationToken cancellationToken);
}
