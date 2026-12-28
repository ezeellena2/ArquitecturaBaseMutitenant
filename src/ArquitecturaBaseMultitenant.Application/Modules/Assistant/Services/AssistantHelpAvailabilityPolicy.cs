using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Profile;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantHelpAvailabilityPolicy(IFeatureService features, IFeatureCatalog catalog,
    IEnumerable<ILoginCodeChannel> channels)
{
    // Una guía general sobre miembros no incluye datos de ninguna empresa. La lectura de la ficha exige su empresa concreta.
    internal static IReadOnlyList<string> ForHelp(Access access, EffectivePermissions granted) => access switch
    {
        Access.Platform => granted.Platform,
        Access.Business => [.. granted.Organization.Concat(granted.Companies.Values.SelectMany(values => values)
            .Where(Permissions.CompanyScoped.Contains)).Distinct(StringComparer.Ordinal)],
        _ => [],
    };

    internal async Task<bool> IsAvailableAsync(string key, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ct.ThrowIfCancellationRequested();
        // A defined feature remains authoritative even when a channel happens to share its key.
        if (catalog.All.Any(feature => string.Equals(feature.Key, key, StringComparison.Ordinal)))
            return await features.IsEnabledAsync(key, ct);
        foreach (var channel in channels)
            if (string.Equals(channel.Key, key, StringComparison.Ordinal) && await channel.IsAvailableAsync(ct))
                return true;
        return false;
    }
}
