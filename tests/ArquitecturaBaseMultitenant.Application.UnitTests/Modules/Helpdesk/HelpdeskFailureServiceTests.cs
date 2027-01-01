using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Comprueba el límite transaccional de una captura sin iniciar la cola, PostgreSQL ni Jira.</summary>
public sealed class HelpdeskFailureServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider _clock = new();
    private readonly FakeUnitOfWork _unit = new();
    private readonly FakeTenantContext _tenant = new() { TenantId = Guid.CreateVersion7(), TenantKind = TenantKind.Business };
    private bool _enabled = true;
    private int _checks;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_capture_stages_and_commits_once_in_its_own_scope(bool platform)
    {
        if (platform) (_tenant.TenantId, _tenant.TenantKind) = (null, null);
        var repository = new Repository(_unit);
        var result = await Build(repository).ConsumeAsync(Capture(_tenant.TenantId), Ct);
        Assert.Equal(HelpdeskFailureAction.Create, result.Value);
        Assert.Equal((1, 1, 0), (_unit.Transactions, _unit.Commits, _unit.Rollbacks));
        Assert.Equal(_tenant.TenantId, Assert.Single(repository.Staged).Incident.Key.OrganizationId);
        Assert.Equal(platform ? 0 : 2, _checks);
    }

    [Fact]
    public async Task A_global_capture_and_an_organization_capture_never_switch_scopes()
    {
        var repository = new Repository(_unit);
        var service = Build(repository);
        var local = Capture(_tenant.TenantId);
        Assert.True((await service.ConsumeAsync(Capture(null), Ct)).IsFailure);
        Assert.True((await service.ConsumeAsync(Capture(Guid.CreateVersion7()), Ct)).IsFailure);
        _enabled = false;
        Assert.True((await service.ConsumeAsync(local, Ct)).IsFailure);
        (_tenant.TenantId, _tenant.TenantKind) = (null, null);
        Assert.True((await service.ConsumeAsync(local, Ct)).IsFailure);
        Assert.True((await Build(repository, installed: false).ConsumeAsync(Capture(null), Ct)).IsFailure);
        Assert.Equal(0, _unit.Transactions);
        Assert.Empty(repository.Staged);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_withdrawal_while_waiting_for_the_lock_aborts_the_whole_change(bool changeScope)
    {
        var repository = new Repository(_unit)
        {
            OnLock = () =>
            {
                if (changeScope) _tenant.TenantId = Guid.CreateVersion7();
                else _enabled = false;
            },
        };
        var result = await Build(repository).ConsumeAsync(Capture(_tenant.TenantId), Ct);
        Assert.Equal(HelpdeskRequestErrors.NotFound, result.Error);
        Assert.Equal((1, 0, 1), (_unit.Transactions, _unit.Commits, _unit.Rollbacks));
    }

    [Fact]
    public async Task Missing_authority_under_lock_returns_no_action_and_rolls_back()
    {
        var repository = new Repository(_unit) { Missing = true };
        var result = await Build(repository).ConsumeAsync(Capture(_tenant.TenantId), Ct);
        Assert.Equal(HelpdeskRequestErrors.NotFound, result.Error);
        Assert.Empty(repository.Staged);
        Assert.Equal((0, 1), (_unit.Commits, _unit.Rollbacks));
    }

    private HelpdeskFailure Capture(Guid? id) =>
        new(new(id, "same"), _clock.GetUtcNow().UtcDateTime, "source", 42, null, null);

    private HelpdeskFailureService Build(Repository repository, bool installed = true)
    {
        var tenants = InterfaceStub.Of<ITenantReader>(new()
        {
            [nameof(ITenantReader.FindByIdAsync)] = _ =>
                Task.FromResult<TenantRow?>(new(_tenant.RequiredTenantId, TenantKind.Business, TenantStatus.Active, "Sur")),
        });
        var features = InterfaceStub.Of<IPlatformTenantFeatureAvailability>(new()
        {
            [nameof(IPlatformTenantFeatureAvailability.IsBusinessModuleEnabledAsync)] = args =>
            {
                Assert.Equal(_tenant.RequiredTenantId, args[0]);
                Assert.Equal(HelpdeskFeature.Key, args[1]);
                _checks++;
                return Task.FromResult(_enabled);
            },
        });
        var availability = new HelpdeskAvailability(installed, false);
        return new(new(repository, _clock), new(_tenant, tenants, features, availability),
            availability, _unit, _clock, NullLogger<HelpdeskFailureService>.Instance, new Projection(_unit));
    }

    private sealed class Projection(FakeUnitOfWork unit) : IHelpdeskIncidentProjectionService
    {
        public Task<Result<HelpdeskIncidentWorkRow?>> ProjectAsync(HelpdeskFailureKey key, bool cleanup, bool reconciled, CancellationToken ct)
        {
            Assert.False(unit.InTransaction);
            Assert.Equal(1, unit.Commits);
            Assert.NotNull(key.OrganizationId);
            return Task.FromResult(Result.Success<HelpdeskIncidentWorkRow?>(null));
        }

        public Task<Result> ConfirmAsync(HelpdeskIncidentWorkRow expected, CancellationToken ct) =>
            throw new InvalidOperationException();
    }

    /// <summary>Registra intenciones dentro de la transacción. El doble de unidad decide su confirmación.</summary>
    private sealed class Repository(FakeUnitOfWork unit) : IHelpdeskFailureRepository
    {
        public Action? OnLock { get; init; }
        public bool Missing { get; init; }
        public List<HelpdeskFailureWrite> Staged { get; } = [];

        public Task<(HelpdeskFailureQuota? Quota, HelpdeskFailureIncident? Incident)> LockAsync(
            HelpdeskFailureKey key, DateOnly day, CancellationToken ct)
        {
            Assert.True(unit.InTransaction);
            OnLock?.Invoke();
            HelpdeskFailureQuota? quota = Missing ? null : new(key.OrganizationId, day, 0, 1);
            return Task.FromResult<(HelpdeskFailureQuota?, HelpdeskFailureIncident?)>((quota, null));
        }

        public void Stage(HelpdeskFailureWrite change)
        {
            Assert.True(unit.InTransaction);
            Staged.Add(change);
        }
    }
}
