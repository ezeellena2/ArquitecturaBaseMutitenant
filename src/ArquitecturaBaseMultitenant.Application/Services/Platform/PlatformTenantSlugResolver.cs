using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

internal sealed class PlatformTenantSlugResolver(ITenantSlugAvailabilityReader slugs)
{
    internal async Task<Result<string>> AllocateAsync(string name, Guid operationId, CancellationToken ct)
    {
        var proposed = TenantSlug.Create(IdentifierNormalizer.ToAsciiIdentifier(name, '-'));
        if (proposed.IsSuccess && !await slugs.IsReservedAsync(proposed.Value.Value, ct)
            && !await slugs.IsTakenAsync(proposed.Value.Value, ct)) return proposed.Value.Value;
        var fallback = "org-" + operationId.ToString("N");
        if (await slugs.IsReservedAsync(fallback, ct)) return TenantSlugErrors.Reserved;
        if (await slugs.IsTakenAsync(fallback, ct)) return TenantSlugErrors.Taken;
        return fallback;
    }
}
