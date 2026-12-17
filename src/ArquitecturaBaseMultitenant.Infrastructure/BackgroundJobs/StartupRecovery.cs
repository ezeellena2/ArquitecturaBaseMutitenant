using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

internal static class StartupRecovery
{
    // Un alcance por página. Los avisos y el seguimiento de EF se liberan antes de la siguiente lectura.
    internal static async Task<Result> RunAsync(IServiceScopeFactory scopes, int batchSize,
        Func<IServiceProvider, RecoveryPosition?, CancellationToken, Task<IReadOnlyList<RecoveryPosition>>> read,
        Func<IServiceProvider, Guid[], CancellationToken, Task<Result>> enqueue, CancellationToken ct)
    {
        RecoveryPosition? after = null;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            await using var scope = scopes.CreateAsyncScope();
            var page = await read(scope.ServiceProvider, after, ct);
            if (page.Count == 0) return Result.Success();

            var result = await enqueue(scope.ServiceProvider, page.Select(row => row.Id).ToArray(), ct);
            if (result.IsFailure || page.Count < batchSize) return result;
            after = page[^1];
        }
    }
}
