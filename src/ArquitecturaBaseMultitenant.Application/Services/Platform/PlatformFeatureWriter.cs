using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Adapta la edición validada de la ficha de Plataforma a la escritura común de habilitaciones.</summary>
internal sealed class PlatformFeatureWriter(TenantFeatureWriter writer)
{
    internal Task<Result<TenantFeature>> UpdateAsync(Guid tenantId, string key, UpdatePlatformFeatureRequest request,
        CancellationToken ct) =>
        writer.WriteAsync(tenantId, key, request.Enabled!.Value, request.DomainSource!.Value, request.ExpiresOn,
            request.Version!.Value, request.Reason!, (request.ApprovedVersion, request.SelfTrialVersion), ct);
}
