using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Integrations;

public sealed class IntegrationCredentialTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Expiry_is_inclusive_and_rotation_can_replace_an_expired_secret()
    {
        var credential = Create();
        Assert.Equal(IntegrationCredentialStatus.Active, credential.GetStatus(Now));
        Assert.Equal(IntegrationCredentialStatus.Expired, credential.GetStatus(Now.AddDays(30)));

        var renewed = credential.Rotate("newPrefx", "New5", Now.AddDays(60));

        Assert.True(renewed.IsSuccess);
        Assert.Equal(IntegrationCredentialStatus.Active, credential.GetStatus(Now.AddDays(30)));
        Assert.Equal("newPrefx", credential.Prefix);
        Assert.Equal("New5", credential.Last4);
    }

    [Fact]
    public void Revocation_cannot_be_reverted_or_edited()
    {
        var credential = Create();

        Assert.True(credential.Revoke(Now.AddDays(31)).IsSuccess);
        Assert.Equal(IntegrationCredentialStatus.Revoked, credential.GetStatus(Now.AddDays(32)));
        Assert.Equal(IntegrationCredentialErrors.AlreadyRevoked.Code, credential.Revoke(Now.AddDays(32)).Error.Code);
        Assert.Equal(IntegrationCredentialErrors.AlreadyRevoked.Code,
            credential.Rotate("newPrefx", "New5", Now.AddDays(60)).Error.Code);
        Assert.Equal(IntegrationCredentialErrors.AlreadyRevoked.Code, credential.Edit("Nuevo nombre", null).Error.Code);
    }

    [Fact]
    public void Assignment_uses_the_same_scope_rules_and_never_accepts_the_owner()
    {
        var credentialId = Create().Id;
        var owner = SystemRoles.CreateTenantAdmin();
        var scoped = SystemRoles.CreateCompanyAdmin();
        var companyId = Guid.CreateVersion7();

        Assert.Equal(IntegrationCredentialErrors.OwnerRoleNotAllowed.Code,
            IntegrationCredentialRole.Assign(credentialId, owner.Id, owner.Scope, owner.CompanyId, owner.Name, null).Error.Code);
        Assert.Equal(RoleAssignmentErrors.CompanyRequired.Code,
            IntegrationCredentialRole.Assign(credentialId, scoped.Id, scoped.Scope, scoped.CompanyId, scoped.Name, null).Error.Code);
        var assigned = IntegrationCredentialRole.Assign(credentialId, scoped.Id, scoped.Scope, scoped.CompanyId, scoped.Name, companyId);

        Assert.True(assigned.IsSuccess);
        Assert.Equal(companyId, assigned.Value.CompanyId);
    }

    private static IntegrationCredential Create() =>
        IntegrationCredential.Create("Tablero BI", null, "oldPrefx", "OLD4", Now.AddDays(30),
            Guid.CreateVersion7(), IntegrationCredentialCreatorKind.User);
}
