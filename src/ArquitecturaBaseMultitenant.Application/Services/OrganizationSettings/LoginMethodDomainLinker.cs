using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

/// <summary>Marca solo métodos cuyo correo coincide con un dominio verificado, sin crear un acceso.</summary>
internal sealed class LoginMethodDomainLinker(ITenantDomainRepository domains, ILoginMethodRepository methods)
{
    public async Task AssignIfVerifiedAsync(LoginMethod method, Email? email,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(method);
        if (DomainOf(email) is not { } emailDomain) return;
        await domains.LockDomainAsync(emailDomain, cancellationToken);
        var organizationId = await domains.FindVerifiedOrganizationIdAsync(emailDomain, cancellationToken);
        if (organizationId is { } id) method.AssignManagedByOrganization(id);
    }

    /// <summary>
    /// Una cuenta que deja de ser operadora de Plataforma pasa a ser como cualquier otra: sus métodos verificados de un
    /// dominio ya verificado, que la verificación salteó mientras era operadora (ADR 0042), quedan administrados. Toma,
    /// en orden, el lock de cada dominio antes de leerlo, el mismo que <see cref="OrganizationDomainVerifier"/>, para
    /// que verificar el dominio a la vez no los deje sin administrar.
    /// </summary>
    public async Task AssignAccountAsync(Guid userId, CancellationToken cancellationToken)
    {
        var byDomain = (await methods.ListByUserIdAsync(userId, cancellationToken))
            .Where(method => method.VerifiedAtUtc is not null && method.ManagedByTenantId is null)
            .Select(method => (Method: method, Domain: DomainOf(method.Type == LoginMethodType.Email
                ? Email.Create(method.Value).Value : method.ContactEmail)))
            .Where(item => item.Domain is not null)
            .GroupBy(item => item.Domain!.Value, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal);
        foreach (var group in byDomain)
        {
            var domain = group.First().Domain!;
            await domains.LockDomainAsync(domain, cancellationToken);
            if (await domains.FindVerifiedOrganizationIdAsync(domain, cancellationToken) is not { } organizationId)
                continue;
            foreach (var item in group) item.Method.AssignManagedByOrganization(organizationId);
        }
    }

    private static OrganizationEmailDomain? DomainOf(Email? email)
    {
        if (email is null) return null;
        var address = email.Value;
        var separator = address.LastIndexOf('@');
        if (separator < 1) return null;
        var emailDomain = OrganizationEmailDomain.Create(address[(separator + 1)..]);
        return emailDomain.IsSuccess ? emailDomain.Value : null;
    }
}
