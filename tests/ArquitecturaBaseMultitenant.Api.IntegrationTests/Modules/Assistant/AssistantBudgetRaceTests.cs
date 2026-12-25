using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// El aviso y el cambio que le da destinatario se guardan a la vez: cada uno decide sin ver al otro. En los dos órdenes sale una vez, sin
/// que pase nada más después.
/// </summary>
public sealed class AssistantBudgetRaceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_notice_still_being_saved_when_the_signal_of_the_change_runs_goes_out_once()
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<AssistantBudgetAlert>().Any());
        await using var world = await AssistantBudgetWorld.StartAsync(configure: hold.Install);
        var (owner, organizationId) = await WithTheModuleOffAsync(world);

        // El aviso ya vio que no hay a quién mandárselo y falta confirmarlo: la señal del cambio corre y todavía no lo encuentra.
        var (saved, changed) = await hold.RaceAsync(world.Host.Services,
            () => DoneAsync(() => world.SpendAsync(organizationId, owner.Id, 80)),
            () => DoneAsync(async () =>
            {
                await world.SetModuleAsync(organizationId, enabled: true);
                await world.QuietAsync();
            }), Ct);

        Assert.True(await saved && await changed);
        Assert.Single(await world.WaitForNoticesAsync(organizationId, 1));
    }

    [Fact]
    public async Task A_change_still_being_saved_when_the_signal_of_the_notice_runs_sends_it_once()
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<TenantFeature>().Any());
        await using var world = await AssistantBudgetWorld.StartAsync(configure: hold.Install);
        var (owner, organizationId) = await WithTheModuleOffAsync(world);

        // Al revés: el aviso se confirma y su señal lo vuelve a mirar cuando el módulo sigue apagado para todos.
        var (changed, saved) = await hold.RaceAsync(world.Host.Services,
            () => DoneAsync(() => world.SetModuleAsync(organizationId, enabled: true)),
            () => DoneAsync(async () =>
            {
                await world.SpendAsync(organizationId, owner.Id, 80);
                await world.QuietAsync();
            }), Ct);

        Assert.True(await changed && await saved);
        Assert.Single(await world.WaitForNoticesAsync(organizationId, 1));
    }

    private static async Task<(AssistantBudgetWorld.Person Owner, Guid OrganizationId)> WithTheModuleOffAsync(AssistantBudgetWorld world)
    {
        var owner = await world.PersonAsync();
        var organizationId = await world.OrganizationAsync(owner, "Acme");
        await world.SetModuleAsync(organizationId, enabled: false);
        return (owner, organizationId);
    }

    private static async Task<bool> DoneAsync(Func<Task> work)
    {
        await work();
        return true;
    }
}
