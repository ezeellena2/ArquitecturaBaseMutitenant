using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Un corte en una organización debe informarse después de ofrecer turno a las otras, también en la página siguiente.</summary>
public sealed class HelpdeskSafetyNetParticipantTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Recovery_checks_installation_and_visits_only_the_discovered_organizations(bool enabled)
    {
        var cutoff = new DateTime(2026, 12, 28, 15, 32, 0, DateTimeKind.Utc);
        var organizations = Enumerable.Range(0, 102).Select(_ => Guid.CreateVersion7()).Order().ToList();
        var resumed = new List<Guid>();
        var current = Guid.Empty;
        var pages = 0;
        var repository = InterfaceStub.Of<IHelpdeskSyncRepository>(new()
        {
            [nameof(IHelpdeskSyncRepository.ListOrganizationsAsync)] = args =>
            {
                pages++;
                Assert.Equal(cutoff, args[0]);
                return Task.FromResult<IReadOnlyList<Guid>>(organizations.Where(id => id.CompareTo((Guid)args[2]!) > 0)
                    .Take((int)args[3]!).ToArray());
            },
        });
        var tenant = InterfaceStub.Of<ITenantScope>(new()
        {
            [nameof(ITenantScope.Enter)] = args => { current = (Guid)args[0]!; return new Lease(); },
        });
        var sync = InterfaceStub.Of<IHelpdeskSyncService>(new()
        {
            [nameof(IHelpdeskSyncService.ResumeAsync)] = _ =>
            {
                resumed.Add(current);
                if (resumed.Count == 1) throw new IOException("unavailable");
                return Task.FromResult(Result.Success());
            },
        });
        await using var provider = new ServiceCollection().AddSingleton(repository).AddSingleton(tenant).AddSingleton(sync)
            .BuildServiceProvider();
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();
        var recovery = new HelpdeskSafetyNetParticipant(scopes, new TenantJobRunner(scopes, NullLogger<TenantJobRunner>.Instance),
            new HelpdeskAvailability(enabled, false), TimeProvider.System, NullLogger<HelpdeskSafetyNetParticipant>.Instance);
        var ct = TestContext.Current.CancellationToken;
        if (enabled)
        {
            await Assert.ThrowsAsync<IOException>(() => recovery.RunAsync(cutoff, ct));
            Assert.Equal(2, pages);
            Assert.Equal(organizations, resumed);
        }
        else
        {
            await recovery.RunAsync(cutoff, ct);
            Assert.Equal(0, pages);
            Assert.Empty(resumed);
        }
    }

    private sealed class Lease : IDisposable
    {
        public void Dispose() { }
    }
}
