using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Lo que hace la cola a la hora de cada baja, para una prueba que la vence cambiando su fecha en la base o adelantando el reloj: consume una
/// vez el aviso de cada cuenta vencida y de cada espacio personal con copias vencidas.
/// </summary>
internal static class DueDeletions
{
    /// <summary>La que falla no frena a las demás: cada aviso es de una cuenta, y la cola lo vuelve a entregar por su lado.</summary>
    internal static async Task RunAsync(IServiceProvider services, CancellationToken ct)
    {
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        ProcessAccountDeletion[] due;
        await using (var discovery = services.CreateAsyncScope())
        {
            var accounts = await discovery.ServiceProvider.GetRequiredService<IAccountDeletionRepository>().ListScheduledAsync(ct);
            var retained = await discovery.ServiceProvider.GetRequiredService<IConsumerDataRetentionReader>().ListPendingAsync(ct);
            due =
            [
                .. accounts.Where(row => row.ScheduledForUtc <= nowUtc)
                    .Select(row => new ProcessAccountDeletion(AccountDeletionStage.Account, row.UserId, row.ScheduledForUtc)),
                .. retained.Where(row => row.RetainUntilUtc <= nowUtc)
                    .Select(row => new ProcessAccountDeletion(AccountDeletionStage.RetainedCopies, row.ConsumerTenantId, row.RetainUntilUtc)),
            ];
        }

        foreach (var message in due)
        {
            try
            {
                await ConsumeAsync(services, message, ct);
            }
            catch (InvalidOperationException)
            {
            }
        }
    }

    internal static async Task<Result> ConsumeAsync(IServiceProvider services, ProcessAccountDeletion message, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<ProcessAccountDeletion>>().ConsumeAsync(message, ct);
    }
}
