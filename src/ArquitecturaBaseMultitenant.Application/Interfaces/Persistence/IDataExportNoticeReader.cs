namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Identifica al titular del aviso de exportación pendiente sin leer ni descifrar el correo.</summary>
public interface IDataExportNoticeReader
{
    Task<Guid?> FindOwnerAsync(Guid messageId, DateTime nowUtc, CancellationToken ct);
}
