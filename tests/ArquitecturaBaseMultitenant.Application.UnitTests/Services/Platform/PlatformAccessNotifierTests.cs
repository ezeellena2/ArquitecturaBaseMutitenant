using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Platform;

public sealed class PlatformAccessNotifierTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // KAN-82: el aviso de una suspensión va después del commit; si un módulo falla (una lectura de la base, una organización
    // caída), la suspensión ya quedó guardada: no vuelve como error del pedido ni deja sin aviso a los otros módulos.
    [Fact]
    public async Task A_failing_suspension_observer_after_commit_neither_throws_nor_stops_the_others()
    {
        var failing = new Observer(fail: true);
        var after = new Observer(fail: false);
        var notifier = new PlatformAccessNotifier([], [failing, after], NullLogger<PlatformAccessNotifier>.Instance);
        var accountId = Guid.NewGuid();

        await notifier.AccountSuspendedAsync(accountId, Ct);

        Assert.Equal([accountId], failing.Suspended);
        Assert.Equal([accountId], after.Suspended);
    }

    private sealed class Observer(bool fail) : IAccountSuspensionObserver
    {
        public List<Guid> Suspended { get; } = [];

        public Task AccountSuspendedAsync(Guid userId, CancellationToken ct)
        {
            Suspended.Add(userId);
            return fail ? throw new InvalidOperationException("La base no respondió.") : Task.CompletedTask;
        }
    }
}
