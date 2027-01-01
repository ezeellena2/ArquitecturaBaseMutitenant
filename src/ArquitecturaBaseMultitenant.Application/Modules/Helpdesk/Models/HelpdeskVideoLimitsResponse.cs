using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Capacidad del destino actual. Se omite si el almacenamiento o la limpieza no están disponibles.</summary>
public sealed record HelpdeskVideoLimitsResponse(long MaxBytes, int MaxDurationSeconds, int BlockBytes,
    IReadOnlyList<string> MediaTypes)
{
    private static readonly IReadOnlyList<string> SupportedTypes = Array.AsReadOnly(new[] { FileMediaTypes.VideoMp4 });

    internal static HelpdeskVideoLimitsResponse? From(HelpdeskVideoLimits? limits, bool available)
    {
        if (!available || limits is null || !limits.Allows(1, FileMediaTypes.VideoMp4)
            || limits.MaxDuration.TotalSeconds is < 1 or > int.MaxValue) return null;
        return new(limits.MaxBytes, (int)limits.MaxDuration.TotalSeconds, FileUploadGrant.BlockSize, SupportedTypes);
    }
}
