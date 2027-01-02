using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Límites vigentes que obtiene el servidor. Un destino sin configuración no emite permisos.</summary>
public sealed record HelpdeskVideoLimits(long MaxBytes, TimeSpan MaxDuration, int GrantsPerHour, TimeSpan Lifetime)
{
    public bool Allows(long byteLength, string mediaType) => byteLength > 0 && byteLength <= MaxBytes
        && FileMediaTypes.ConvertibleVideos.Contains(mediaType) && MaxDuration > TimeSpan.Zero && GrantsPerHour > 0 && Lifetime > TimeSpan.Zero;
}

/// <summary>Destino de la Api por identificador. Nunca entrega la clave privada de almacenamiento.</summary>
public sealed record HelpdeskVideoGrantResponse(Guid GrantId, DateTime ExpiresAtUtc, bool Completed)
{
    internal static HelpdeskVideoGrantResponse From(FileUploadGrant grant) =>
        new(grant.GrantId, grant.ExpiresAtUtc, grant.CompletedFileId.HasValue);
}
