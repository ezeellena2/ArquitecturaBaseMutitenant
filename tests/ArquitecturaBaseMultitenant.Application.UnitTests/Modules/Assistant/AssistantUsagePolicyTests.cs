using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// El uso del Asistente leído con una credencial de MCP, que no es una persona ni tiene sesión: en su organización valen el permiso de
/// sus roles y el módulo prendido, y el uso de Plataforma no lo lee nunca.
/// </summary>
public sealed class AssistantUsagePolicyTests
{
    private static readonly Guid Credential = Guid.CreateVersion7();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Permissions.Assistant.Configure, true, null)]
    [InlineData(Permissions.Assistant.Use, true, AccessErrors.WrongCode)]
    [InlineData(Permissions.Assistant.Configure, false, TenantFeatureErrors.NotFoundCode)]
    public async Task A_credential_needs_the_permission_of_its_roles_and_the_module_on(string granted, bool enabled, string? error)
    {
        var result = await Policy(granted, enabled).CheckAsync(Access.Business, Ct);

        Assert.Equal(error, result.IsFailure ? result.Error.Code : null);
    }

    [Fact]
    public async Task A_credential_never_reads_the_usage_of_the_platform() =>
        Assert.Equal(AccessErrors.Wrong, (await Policy(Permissions.Assistant.Configure, enabled: true).CheckAsync(Access.Platform, Ct)).Error);

    private static AssistantUsagePolicy Policy(string granted, bool enabled) => new(
        AssistantAccessPolicyTests.Stub.Of<ICurrentUser>(new()
        {
            ["get_UserId"] = _ => null,
            ["get_Access"] = _ => (Access?)Access.Business,
            ["get_IntegrationCredentialId"] = _ => (Guid?)Credential,
        }),
        null!,
        AssistantAccessPolicyTests.Stub.Of<IFeatureService>(new() { ["IsEnabledAsync"] = _ => Task.FromResult(enabled) }),
        AssistantAccessPolicyTests.Stub.Of<IPermissionService>(new()
        {
            ["GetIntegrationPermissionsAsync"] = arguments => Task.FromResult((Guid)arguments[0]! == Credential
                ? new BusinessPermissions([granted], new Dictionary<Guid, IReadOnlyList<string>>(), [granted])
                : throw new InvalidOperationException("Another credential.")),
        }),
        null!);
}
