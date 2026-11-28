using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

/// <summary>Arma la respuesta de un dominio organizacional, incluyendo el registro TXT mientras sigue pendiente.</summary>
internal static class OrganizationDomainResponseBuilder
{
    internal static OrganizationDomainResponse Response(OrganizationDomainRow domain) =>
        new(domain.Id, domain.Domain, domain.Status,
            domain.Status == TenantDomainStatus.Pending ? domain.Domain : null,
            domain.Status == TenantDomainStatus.Pending ? TenantDomain.TxtRecordPrefix + domain.VerificationToken : null,
            domain.CreatedAtUtc, domain.VerifiedAtUtc, domain.Version, domain.ManagedEmailCount);
}
