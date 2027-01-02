using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Una organización con mucho atraso no deja sin turno a las demás ni ocupa el trabajo sin límite.</summary>
public sealed class HelpdeskRetentionRunnerTests
{
    [Fact]
    public async Task Organizations_take_turns_until_the_time_runs_out_and_the_rest_is_reported()
    {
        var clock = new FakeTimeProvider();
        var tenant = new FakeTenantContext();
        Guid[] organizations = [.. Enumerable.Range(0, 3).Select(_ => Guid.CreateVersion7()).Order()];
        var visited = new List<Guid>();
        var positions = new List<Guid>();
        await using var services = new ServiceCollection()
            .AddSingleton<ITenantContext>(tenant)
            .AddSingleton(InterfaceStub.Of<ITenantScope>(new()
            {
                [nameof(ITenantScope.Enter)] = args => { tenant.TenantId = (Guid)args[0]!; return new Lease(() => tenant.TenantId = null); },
            }))
            .AddSingleton(InterfaceStub.Of<ITenantAvailability>(new()
            {
                [nameof(ITenantAvailability.GetAsync)] = _ => Task.FromResult(TenantAvailability.Always),
            }))
            .AddSingleton(InterfaceStub.Of<IHelpdeskSettingsReader>(new()
            {
                [nameof(IHelpdeskSettingsReader.FindAsync)] = _ => Task.FromResult<HelpdeskSettingsResponse?>(null),
            }))
            .AddSingleton(InterfaceStub.Of<IHelpdeskVideoCleanupRepository>(new()
            {
                [nameof(IHelpdeskVideoCleanupRepository.ExpiredOrganizationsAsync)] = _ => Task.FromResult<Guid[]>([]),
            }))
            .AddSingleton(InterfaceStub.Of<IHelpdeskIncidentProjectionRepository>(new()
            {
                [nameof(IHelpdeskIncidentProjectionRepository.OrganizationsAsync)] = _ => Task.FromResult<Guid[]>([]),
            }))
            .AddSingleton(InterfaceStub.Of<IHelpdeskRetentionRepository>(new()
            {
                [nameof(IHelpdeskRetentionRepository.OrganizationsAsync)] = _ => Task.FromResult(organizations),
            }))
            .AddSingleton(InterfaceStub.Of<IHelpdeskRetentionBatchService>(new()
            {
                [nameof(IHelpdeskRetentionBatchService.DeleteChatStepsAsync)] = _ => Task.FromResult(Result.Success(0)),
            }))
            .AddSingleton(InterfaceStub.Of<IHelpdeskRetentionService>(new()
            {
                [nameof(IHelpdeskRetentionService.CleanIncidentsAsync)] = _ => Task.FromResult(Result.Success<Guid?>(null)),
                [nameof(IHelpdeskRetentionService.CleanRequestsAsync)] = args =>
                {
                    visited.Add(tenant.TenantId!.Value);
                    positions.Add((Guid)args[1]!);
                    clock.Advance(TimeSpan.FromMinutes(1));
                    // Siempre queda otro lote, desde la última posición.
                    return Task.FromResult(Result.Success<Guid?>(tenant.TenantId));
                },
            }))
            .BuildServiceProvider();
        var runner = new HelpdeskRetentionRunner(new TenantJobRunner(services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<TenantJobRunner>.Instance), clock, NullLogger<HelpdeskRetentionRunner>.Instance);

        var result = await runner.RunAsync(true, TestContext.Current.CancellationToken);

        Assert.Equal((JobRunOutcome.Partial, JobRunReason.TimeBudgetExhausted), (result.Outcome, result.Reason));
        Assert.True(result.HasPendingWork);
        Assert.Equal([.. organizations, organizations[0], organizations[1]], visited);
        Assert.Equal([Guid.Empty, Guid.Empty, Guid.Empty, organizations[0], organizations[1]], positions);
    }

    private sealed class Lease(Action leave) : IDisposable
    {
        public void Dispose() => leave();
    }
}
