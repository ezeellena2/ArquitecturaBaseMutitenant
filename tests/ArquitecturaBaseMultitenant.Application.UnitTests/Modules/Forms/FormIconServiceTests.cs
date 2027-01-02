using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>El tipo y la versión del recurso, el permiso vigente y el valor anterior protegen la escritura.</summary>
public sealed class FormIconServiceTests
{
    private readonly FormDefinition form = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar", [], []).Value;
    private readonly FormCatalog catalog = FormCatalog.CreateManual("Zonas", null, FormCatalogValueType.Text);
    private readonly FakeUnitOfWork work;

    public FormIconServiceTests() => work = new() { OnCommit = () => afterCommit?.Invoke() };

    private Action? afterCommit;
    private readonly List<string> checks = [];
    private bool allowed = true;
    private int refreshes;

    [Fact]
    public void The_default_registration_does_not_advertise_icon_actions_during_rollout()
    {
        var registrations = new ServiceCollection().AddFormsModule();
        Assert.Contains(registrations, entry => entry.ImplementationType == typeof(FormFolderActionSource));
        Assert.DoesNotContain(registrations, entry => entry.ImplementationType == typeof(FormIconActionSource));
    }

    [Theory]
    [InlineData("", null)]
    [InlineData(null, "✅✅")]
    [InlineData("papel", null)]
    public void Both_values_are_checked_before_locking(string? icon, string? expected)
    {
        var validator = new ChangeFormIconRequestValidator();
        Assert.False(validator.Validate(new ChangeFormIconRequest(form.Id, icon, expected, 12)).IsValid);
        Assert.True(validator.Validate(new ChangeFormIconRequest(form.Id, null, "👩🏽‍💻", 12)).IsValid);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_valid_choice_checks_the_correct_permission_again_after_commit(bool isCatalog)
    {
        var result = await SaveAsync(isCatalog);
        Assert.True(result.IsSuccess);
        Assert.Equal(isCatalog ? catalog.Id : form.Id, result.Value.Id);
        Assert.Equal("✅", result.Value.Icon);
        Assert.Equal(1, work.Commits);
        Assert.True(refreshes >= 2);
        Assert.All(checks, p => Assert.Equal(isCatalog ? Permissions.Forms.CatalogsManage : Permissions.Forms.Manage, p));
        Assert.Equal(refreshes, checks.Count);
        Assert.Null(isCatalog ? form.Icon : catalog.Icon);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Losing_permission_while_waiting_prevents_the_write(bool isCatalog)
    {
        var result = await SaveAsync(isCatalog, onLock: () => allowed = false);
        Assert.True(result.IsFailure);
        Assert.Equal(0, work.Commits);
        Assert.Null(form.Icon);
        Assert.Null(catalog.Icon);
    }

    [Theory]
    [InlineData(false, 1u, null)]
    [InlineData(true, 1u, null)]
    [InlineData(false, 0u, "📌")]
    [InlineData(true, 0u, "📌")]
    public async Task A_stale_version_or_icon_rolls_back(bool isCatalog, uint version, string? expected)
    {
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => SaveAsync(isCatalog, version, expected));
        Assert.Equal(1, work.Rollbacks);
        Assert.Null(form.Icon);
        Assert.Null(catalog.Icon);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_revocation_after_commit_withholds_the_receipt(bool isCatalog)
    {
        afterCommit = () => allowed = false;

        var result = await SaveAsync(isCatalog);

        Assert.True(result.IsFailure);
        Assert.Equal(1, work.Commits);
        Assert.Equal("✅", isCatalog ? catalog.Icon : form.Icon);
    }

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, true, true)]
    public async Task Exporting_the_contract_never_enables_writes(bool exporter, bool isolated, bool enabled, bool advertised)
    {
        var registrations = new ServiceCollection().AddFormsModule(exporter, new FormsOptions { IconEditingEnabled = isolated });
        var current = Assert.IsType<FormIconAvailability>(
            Assert.Single(registrations, item => item.ServiceType == typeof(FormIconAvailability)).ImplementationInstance);
        Assert.Equal(enabled, current.EditingEnabled);
        Assert.Equal(advertised, registrations.Any(entry => entry.ImplementationType == typeof(FormIconActionSource)));
        foreach (var isCatalog in new[] { false, true })
        {
            var result = await SaveAsync(isCatalog, icons: current);
            Assert.Equal(enabled, result.IsSuccess);
        }
        Assert.Equal(enabled ? 2 : 0, work.Commits);
        if (!enabled)
        {
            Assert.Empty(checks);
            Assert.Null(form.Icon);
            Assert.Null(catalog.Icon);
        }
    }

    private Task<Result<FormIconResponse>> SaveAsync(bool isCatalog, uint version = 0, string? expected = null,
        Action? onLock = null, FormIconAvailability? icons = null)
    {
        var userId = Guid.CreateVersion7();
        var tenantId = Guid.CreateVersion7();
        var user = InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_UserId"] = _ => userId,
            ["get_Access"] = _ => Access.Business,
            ["get_IntegrationCredentialId"] = _ => null,
        });
        var guard = new FormExportAccessGuard(user,
            InterfaceStub.Of<ITenantContext>(new() { ["get_TenantKind"] = _ => TenantKind.Business, ["get_TenantId"] = _ => tenantId }),
            InterfaceStub.Of<IFormWorkLease>([]),
            InterfaceStub.Of<IRequestCacheGenerations>(new() { ["RefreshOnNextRead"] = _ => { refreshes++; return null; } }),
            InterfaceStub.Of<IAccessStatusCache>(new()
            {
                ["GetUserStatusAsync"] = _ => Task.FromResult<UserStatus?>(UserStatus.Active),
                ["GetMemberStatusAsync"] = _ => Task.FromResult<MemberStatus?>(MemberStatus.Active),
            }),
            InterfaceStub.Of<ITenantStatusCache>(new() { ["GetStatusAsync"] = _ => Task.FromResult<TenantStatus?>(TenantStatus.Active) }),
            InterfaceStub.Of<IFeatureService>(new() { ["IsEnabledAsync"] = _ => Task.FromResult(true) }),
            InterfaceStub.Of<IPermissionService>(new()
            {
                ["HasPermissionAsync"] = args => { checks.Add((string)args[1]!); return Task.FromResult(allowed); },
            }));
        var service = new FormIconService(
            InterfaceStub.Of<IFormDefinitionRepository>(new()
            {
                ["LockStateAsync"] = _ => { onLock?.Invoke(); return Task.FromResult(FormDefinitionState.Create(form.Id)); },
                ["GetByIdAsync"] = _ => Task.FromResult(form),
            }),
            InterfaceStub.Of<IFormCatalogRepository>(new()
            {
                ["LockAsync"] = _ => { onLock?.Invoke(); return Task.CompletedTask; },
                ["GetByIdAsync"] = _ => Task.FromResult(catalog),
            }),
            user, guard, InterfaceStub.Of<IRequestValidator>(new() { ["ValidateAsync"] = _ => Task.FromResult<ValidationError?>(null) }),
            work, TimeProvider.System, NullLogger<FormIconService>.Instance, icons ?? new(true));
        var request = new ChangeFormIconRequest(isCatalog ? catalog.Id : form.Id, "✅", expected, version);
        return isCatalog ? service.ChangeCatalogAsync(request, CancellationToken.None) : service.ChangeFormAsync(request, CancellationToken.None);
    }
}
