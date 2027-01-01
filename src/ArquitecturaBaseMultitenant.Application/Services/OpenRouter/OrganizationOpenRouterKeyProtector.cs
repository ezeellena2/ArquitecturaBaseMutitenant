using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>Comparte el formato de la clave vigente entre administración y uso. Una candidata tiene otro propósito.</summary>
internal static class OrganizationOpenRouterKeyResolver
{
    internal static string ProtectCurrent(IPayloadProtector protector, Guid organization, string key) =>
        protector.Protect(CurrentPrefix(organization) + key, organization);

    internal static string? OpenCurrent(IPayloadProtector protector, OrganizationOpenRouterConnection row)
    {
        if (row.ProtectedKey is null) return null;
        var clear = protector.TryUnprotect(row.ProtectedKey, row.OrganizationId);
        var prefix = CurrentPrefix(row.OrganizationId);
        return clear?.StartsWith(prefix, StringComparison.Ordinal) == true ? clear[prefix.Length..] : null;
    }

    private static string CurrentPrefix(Guid organization) => $"OpenRouter:Organization:{organization:N}:";
}
