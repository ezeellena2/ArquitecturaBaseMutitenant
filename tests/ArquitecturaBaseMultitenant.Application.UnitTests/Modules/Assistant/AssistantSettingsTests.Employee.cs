using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>Configuración y controles del acceso de empleados con la identidad de la organización ya vinculada.</summary>
public sealed partial class AssistantSettingsTests
{
    [Fact]
    public async Task Employee_channel_defaults_off_and_the_settings_response_reflects_the_organization()
    {
        var fixture = new Fixture();
        var ct = TestContext.Current.CancellationToken;
        Assert.False((await fixture.Builder.BuildAsync(ct)).EmployeeWhatsAppEnabled);
        fixture.Organization = EnabledOrganization(fixture);
        Assert.True((await fixture.Builder.BuildAsync(ct)).EmployeeWhatsAppEnabled);
    }

    [Fact]
    public async Task Employee_channel_requires_an_explicit_change_and_survives_an_older_settings_request()
    {
        var fixture = new Fixture();
        var row = AssistantOrganizationSettings.Create();
        var repository = InterfaceStub.Of<IAssistantSettingsRepository>(new()
        {
            ["GetOrganizationAsync"] = _ => Task.FromResult<AssistantOrganizationSettings?>(row),
            ["FindOrganizationIssueAsync"] = _ => Task.FromResult<AssistantOrganizationProviderIssue?>(null),
            ["MarkUpdated"] = _ => null,
        });
        var writer = new AssistantSettingsWriter(repository, fixture, fixture.Builder, new(fixture),
            new(fixture, fixture, fixture), fixture, null!, new FakeTimeProvider());
        var legacy = new UpdateOrganizationAssistantSettingsRequest(AssistantMode.PlatformKey, fixture.Model.Id,
            AssistantEffort.Low, null, null, AssistantKeyAction.Keep, null, 1);
        var ct = TestContext.Current.CancellationToken;
        Assert.False(row.EmployeeWhatsAppEnabled);
        Assert.True((await writer.UpdateOrganizationAsync(legacy with { EmployeeWhatsAppEnabled = true }, ct)).Value.EmployeeWhatsAppEnabled);
        Assert.True((await writer.UpdateOrganizationAsync(legacy, ct)).Value.EmployeeWhatsAppEnabled);
        Assert.False((await writer.UpdateOrganizationAsync(legacy with { EmployeeWhatsAppEnabled = false }, ct)).Value.EmployeeWhatsAppEnabled);
    }

    [Theory]
    [InlineData("channel")]
    [InlineData("membership")]
    [InlineData("permission")]
    [InlineData("organization")]
    [InlineData("legal")]
    [InlineData("module")]
    [InlineData("notice")]
    public async Task Employee_access_rechecks_the_bound_actor_and_each_requirement(string revoked)
    {
        var fixture = new Fixture();
        var owner = fixture.UserId!.Value;
        var ct = TestContext.Current.CancellationToken;
        var lost = string.Empty;
        var access = new EmployeeAssistantAccessPolicy(fixture, fixture, fixture, BusinessAccess(fixture, () => lost),
            Options.Create(new AssistantOptions { Channel = { PersonQuestionsEnabled = true } }));
        Assert.False(await access.CanUseAsync(owner, ct));
        fixture.Organization = EnabledOrganization(fixture);
        Assert.False(await access.CanUseAsync(Guid.CreateVersion7(), ct));
        Assert.True(await access.CanUseAsync(owner, ct));

        lost = revoked;
        if (revoked == "channel") fixture.Organization = fixture.Organization with { EmployeeWhatsAppEnabled = false };
        Assert.False(await access.CanUseAsync(owner, ct));
    }

    private static AssistantOrganizationSettingsRow EnabledOrganization(Fixture fixture) =>
        new(AssistantMode.PlatformKey, fixture.Model.Id, AssistantEffort.Low, 50, fixture.Price, 30, false, null, 1)
        {
            EmployeeWhatsAppEnabled = true,
        };

    private static AssistantAccessPolicy BusinessAccess(Fixture fixture, Func<string> lost)
    {
        var session = InterfaceStub.Of<IActiveSessionReader>(new()
        {
            ["IsActiveAsync"] = args => Task.FromResult(lost() != "membership" && Equals(args[0], fixture.UserId)
                && args[1] is Access.Business && Equals(args[2], fixture.TenantId) && args[3] is TenantKind.Business),
        });
        var legal = InterfaceStub.Of<ILegalAcceptanceService>(new()
        {
            ["GetPendingAsync"] = _ => Task.FromResult(Result.Success<IReadOnlyList<PendingLegalDocumentResponse>>(
                lost() == "legal" ? [new(Guid.CreateVersion7(), LegalDocumentKind.Terms, 1)] : [])),
        });
        var features = InterfaceStub.Of<IFeatureService>(new()
        {
            ["IsEnabledAsync"] = args => Task.FromResult(args[0] is "assistant" && lost() != "module"),
        });
        var permissions = InterfaceStub.Of<IPermissionService>(new()
        {
            ["GetBusinessPermissionsAsync"] = args => Task.FromResult(new BusinessPermissions(
                lost() == "permission" || !Equals(args[0], fixture.UserId) ? [] : [Permissions.Assistant.Use],
                new Dictionary<Guid, IReadOnlyList<string>>(), [])
            {
                TenantId = lost() == "organization" ? Guid.CreateVersion7() : fixture.TenantId,
            }),
        });
        var notices = InterfaceStub.Of<IAssistantNoticeReader>(new()
        {
            ["get_CurrentVersion"] = _ => lost() == "notice" ? "2" : "1",
            ["ExistsAsync"] = args => Task.FromResult(Equals(args[0], fixture.UserId) && args[1] is "1"),
        });
        return new(fixture, new(fixture, fixture, session, legal), features, permissions,
            InterfaceStub.Of<IPlatformPermissionService>([]), notices);
    }
}
