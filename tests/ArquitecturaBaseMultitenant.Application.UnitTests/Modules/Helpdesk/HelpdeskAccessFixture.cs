using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>La cuenta activa de los casos de Soporte. Permite cambiar su acceso durante la operación.</summary>
internal sealed class HelpdeskAccessFixture
{
    // Dos lecturas de la petición conservan los permisos hasta renovar las generaciones.
    private IReadOnlyList<string>? snapshot;
    public Guid UserId { get; } = Guid.CreateVersion7();
    public Guid? CredentialId { get; set; }
    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid PeriodId { get; set; } = Guid.CreateVersion7();
    public bool Enabled { get; set; } = true;
    public MemberStatus Membership { get; set; } = MemberStatus.Active;
    public UserStatus Account { get; set; } = UserStatus.Active;
    public IReadOnlyList<string> Granted { get; set; } = [Permissions.Helpdesk.Request];

    public HelpdeskAccessGuard Guard => new(
        InterfaceStub.Of<IFeatureService>(new()
        {
            [nameof(IFeatureService.IsEnabledAsync)] = _ => Task.FromResult(Enabled),
        }),
        InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_UserId"] = _ => CredentialId is null ? UserId : null,
            ["get_Access"] = _ => Access.Business,
            ["get_IntegrationCredentialId"] = _ => CredentialId,
        }),
        InterfaceStub.Of<IMemberReader>(new()
        {
            [nameof(IMemberReader.FindByUserIdAsync)] = _ => Task.FromResult<MemberRow?>(
                new MemberRow(TenantId, UserId, Membership, Account, "Lucía", PeriodId)),
        }),
        InterfaceStub.Of<IPermissionService>(new()
        {
            [nameof(IPermissionService.GetOrganizationPermissionsAsync)] = _ => Task.FromResult(snapshot ??= Granted),
            [nameof(IPermissionService.GetIntegrationPermissionsAsync)] = args =>
            {
                Assert.Equal(CredentialId, args[0]);
                return Task.FromResult(new BusinessPermissions(Granted, new Dictionary<Guid, IReadOnlyList<string>>(), Granted)
                { TenantId = TenantId });
            },
        }),
        new FakeTenantContext { TenantId = TenantId, TenantKind = TenantKind.Business },
        InterfaceStub.Of<IRequestCacheGenerations>(new()
        {
            [nameof(IRequestCacheGenerations.RefreshOnNextRead)] = _ => snapshot = null,
        }));
}
