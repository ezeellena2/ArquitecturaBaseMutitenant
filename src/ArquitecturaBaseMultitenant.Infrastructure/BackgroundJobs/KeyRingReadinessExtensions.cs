using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>Comprueba en una pasada si el anillo de claves de la réplica coincide con el de la instalación (ADR 0064 §11).</summary>
internal static class KeyRingReadinessExtensions
{
    public static async Task<bool> AllMatchAsync(this IEnumerable<IKeyRingReadiness> keyRings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keyRings);
        foreach (var keyRing in keyRings)
        {
            if (!await keyRing.MatchesAsync(cancellationToken))
            {
                return false;
            }
        }

        return true;
    }
}
