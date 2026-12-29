using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>Comprueba la versión antes de comparar valores y guarda la revisión en la misma transacción.</summary>
internal sealed class OrganizationBrandWriter(IOrganizationBrandRepository repository, ICurrentUser actor, TimeProvider time)
{
    internal async Task<Result<OrganizationBrand>> SaveAsync(uint expectedVersion, BrandColorChoices colors,
        BrandFont font, CancellationToken cancellationToken)
    {
        var current = await repository.GetCurrentAsync(expectedVersion, cancellationToken);
        // Sin cambios no se emite UPDATE y por eso también hay que comprobar la versión leída.
        if ((current?.Version ?? 0) != expectedVersion) throw new ConcurrencyConflictException();
        if (current is null)
        {
            current = OrganizationBrand.Create(colors, font);
            if (colors.IsEmpty && font.Key == BrandFont.InterKey) return current;
            repository.Add(current);
        }
        else
        {
            if (current.Matches(colors, font)) return current;
            current.Update(colors, font);
        }

        var credential = actor.IntegrationCredentialId;
        await repository.SaveRevisionAsync(current, credential is null ? actor.UserId : null, credential,
            time.GetUtcNow().UtcDateTime, cancellationToken);
        return current;
    }
}
