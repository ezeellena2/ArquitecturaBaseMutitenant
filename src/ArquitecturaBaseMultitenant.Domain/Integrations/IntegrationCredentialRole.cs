using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Integrations;

/// <summary>Asignación privada al rol de organización o al rol de una empresa activa.</summary>
public sealed class IntegrationCredentialRole : Entity, ITenantOwned, IAuditable
{
    private IntegrationCredentialRole() { }

    public Guid TenantId { get; private set; }
    public Guid CredentialId { get; private set; }
    public Guid RoleId { get; private set; }
    public Guid? CompanyId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public static Result<IntegrationCredentialRole> Assign(Guid credentialId, Guid roleId, RoleScope scope,
        Guid? roleCompanyId, string systemRoleName, Guid? companyId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(credentialId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(roleId, Guid.Empty);
        if (systemRoleName == SystemRoles.TenantAdmin) return IntegrationCredentialErrors.OwnerRoleNotAllowed;
        if (RoleAssignment.Check(scope, roleCompanyId, companyId) is { } error) return error;
        return new IntegrationCredentialRole { CredentialId = credentialId, RoleId = roleId, CompanyId = companyId };
    }
}
