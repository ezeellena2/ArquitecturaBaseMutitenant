using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Lo que hace la cola a la hora de cada baja, para una prueba que la vence cambiando su fecha en la base o adelantando el reloj: consume una
/// vez el aviso de cada cuenta vencida y de cada espacio personal con copias vencidas.
/// </summary>
internal static class DueDeletions
{
    internal static async Task RunAsync(IServiceProvider services, CancellationToken ct)
    {
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        ProcessAccountDeletion[] due;
        await using (var discovery = services.CreateAsyncScope())
        {
            var accounts = await discovery.ServiceProvider.GetRequiredService<IAccountDeletionRepository>().ListScheduledAsync(null, 1_000, ct);
            var retained = await discovery.ServiceProvider.GetRequiredService<IConsumerDataRetentionReader>().ListPendingAsync(null, 1_000, ct);
            due =
            [
                .. accounts.Select(row => new ProcessAccountDeletion(AccountDeletionStage.Account, row.UserId, row.DueAtUtc)),
                .. retained.Select(row => new ProcessAccountDeletion(AccountDeletionStage.RetainedCopies, row.ConsumerTenantId,
                    row.RetryAtUtc ?? row.RetainUntilUtc)).Distinct(),
            ];
        }

        foreach (var message in due.Where(message => message.DueUtc <= nowUtc)) Assert.True((await ConsumeAsync(services, message, ct)).IsSuccess);
    }

    /// <summary>
    /// El reloj de la prueba en su copia. Esa copia no atiende la cola: con el reloj adelantado tomaría antes de hora los avisos que la prueba mide.
    /// </summary>
    internal static void UseClock(IServiceCollection services, TimeProvider clock)
    {
        services.RemoveAll<TimeProvider>();
        services.AddSingleton(clock);
        if (services.SingleOrDefault(service => service.ImplementationType == typeof(DispatchHost)) is { } host) services.Remove(host);
    }

    internal static async Task<Result> ConsumeAsync(IServiceProvider services, ProcessAccountDeletion message, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<ProcessAccountDeletion>>().ConsumeAsync(message, ct);
    }
}
