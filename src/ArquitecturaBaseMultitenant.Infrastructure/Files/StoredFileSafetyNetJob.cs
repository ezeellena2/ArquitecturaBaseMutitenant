using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

internal sealed class StoredFileSafetyNetJob(TenantJobRunner scopes, IFileStoreMaintenance journal, IFileStore files,
    TimeProvider clock, ILogger<StoredFileSafetyNetJob> logger) : IScheduledJob
{
    public static string Id => "files.safety-net";

    public static string Cron => "8 * * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        try { await ReconcileJournalAsync(nowUtc - StoredFileCleanupPolicy.JournalGrace, ct); }
        catch (Exception error) when (error is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            ExceptionLog.Write(logger, "StoredFileJournalEnumerate", error);
        }
        await RequeueReleasedAsync(nowUtc - StoredFileCleanupPolicy.ReleasedGrace, ct);
    }

    private async Task ReconcileJournalAsync(DateTime cutoffUtc, CancellationToken ct)
    {
        await foreach (var page in journal.ReadUnconfirmedFilePagesAsync(cutoffUtc, ct))
        {
            var platformKeys = page.Where(item => item.OrganizationId is null).Select(item => item.StorageKey).ToArray();
            if (platformKeys.Length > 0)
                await RunPlatformAsync((services, token) => ReconcileKeysAsync(services, platformKeys, token), ct);

            var byOwner = page.Where(item => item.OrganizationId is not null).GroupBy(item => item.OrganizationId!.Value)
                .ToDictionary(group => group.Key, group => group.Select(item => item.StorageKey).ToArray());
            await scopes.RunAsync(byOwner.Keys, (services, token) =>
            {
                var tenant = services.GetRequiredService<ITenantContext>();
                return ReconcileKeysAsync(services, byOwner[tenant.RequiredTenantId], token);
            }, ct);
        }

        await journal.DiscardInterruptedAsync(FileJournal.Category, cutoffUtc, ct);
    }

    private async Task ReconcileKeysAsync(IServiceProvider services, string[] keys, CancellationToken ct)
    {
        var reader = services.GetRequiredService<IStoredFileCleanupReader>();
        var referenced = (await reader.ListReferencedKeysAsync(keys, ct)).ToHashSet(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            try
            {
                if (referenced.Contains(key)) await journal.ConfirmAsync(key, FileJournal.Category, ct);
                else await files.DeleteAsync(key, ct);
            }
            catch (Exception error) when (error is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                ExceptionLog.Write(logger, "StoredFileJournalReconcile", error);
            }
        }
    }

    private async Task RequeueReleasedAsync(DateTime cutoffUtc, CancellationToken ct)
    {
        var owners = await scopes.RunInScopeAsync(null, (services, token) => services
            .GetRequiredService<IStoredFileCleanupReader>()
            .FindReleasedFileOwnersAsync(cutoffUtc, clock.GetUtcNow().UtcDateTime, token), ct);

        if (owners.PlatformDue) await RunPlatformAsync(EnqueueScopeAsync, ct);
        await scopes.RunAsync(owners.OrganizationIds, EnqueueScopeAsync, ct);

        async Task EnqueueScopeAsync(IServiceProvider services, CancellationToken token)
        {
            var cleanup = services.GetRequiredService<IStoredFileCleanupService>();
            for (var page = 0; page < StoredFileCleanupPolicy.MaxPagesPerRun; page++)
            {
                var result = await cleanup.RequeueReleasedPageAsync(cutoffUtc, token);
                if (result.IsFailure) throw new InvalidOperationException(result.Error.Code);
                if (result.Value < StoredFileCleanupPolicy.BatchSize) return;
            }
        }
    }

    // Una falla de Plataforma no frena la limpieza de las organizaciones descubiertas.
    private async Task RunPlatformAsync(Func<IServiceProvider, CancellationToken, Task> job, CancellationToken ct)
    {
        try { await scopes.RunInScopeAsync(null, job, ct); }
        catch (Exception error) when (error is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            ExceptionLog.Write(logger, nameof(StoredFileSafetyNetJob), error);
        }
    }
}
