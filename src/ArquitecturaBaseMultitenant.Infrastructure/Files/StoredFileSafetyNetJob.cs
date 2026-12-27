using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>
/// Una vez por día revisa el diario del almacén y vuelve a pedir los borrados que nadie está haciendo. Los demás se reintentan solos
/// por RabbitMQ durante un día. Corre después de las limpiezas que liberan archivos.
/// </summary>
internal sealed class StoredFileSafetyNetJob(TenantJobRunner scopes, IFileStoreMaintenance journal, IFileStore files,
    TimeProvider clock, ILogger<StoredFileSafetyNetJob> logger) : IScheduledJob
{
    public static string Id => "files.safety-net";

    public static string Function => "files";
    public static ResourceManager Texts => WorkTexts.ResourceManager;
    public static string Cron => "15 4 * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        try { await ReconcileJournalAsync(nowUtc - StoredFileCleanupPolicy.JournalGrace, ct); }
        catch (Exception error) when (error is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            ExceptionLog.Write(logger, "StoredFileJournalEnumerate", error);
        }
        await RequeueReleasedAsync(ct);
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

    /// <summary>
    /// Lo que falló, quedó en revisión, reservó una copia que no volvió o se perdió con la cola de RabbitMQ. Una falla no frena a los demás
    /// dueños, y al final se propaga: la pasada figura fallida y, si fue la base, el rescate del arranque se repite.
    /// </summary>
    internal async Task RequeueReleasedAsync(CancellationToken ct, TimeSpan? budget = null)
    {
        var cutoffUtc = clock.GetUtcNow().UtcDateTime - StoredFileCleanupPolicy.ReleasedGrace;
        var owners = await scopes.RunInScopeAsync(null, (services, token) => services
            .GetRequiredService<IStoredFileCleanupReader>()
            .FindReleasedFileOwnersAsync(cutoffUtc, clock.GetUtcNow().UtcDateTime, token), ct);

        // Una página por turno y por dueño: después de una caída larga del almacén, uno con miles de archivos no deja sin turno a los demás.
        List<CleanupLane> lanes = [.. owners.OrganizationIds.Select(id => scopes.Lane(id, RequeuePageAsync, rethrow: true))];
        if (owners.PlatformDue) lanes.Insert(0, token => scopes.RunInScopeAsync(null, RequeuePageAsync, token));
        if (!await CleanupDrain.RunAllAsync(clock, lanes, error => ExceptionLog.Write(logger, nameof(StoredFileSafetyNetJob), error), ct, budget))
            CleanupDrain.LogUnfinished(logger, Id);

        async Task<bool> RequeuePageAsync(IServiceProvider services, CancellationToken token)
        {
            var requeued = await services.GetRequiredService<IStoredFileCleanupService>().RequeueReleasedPageAsync(cutoffUtc, token);
            if (requeued.IsFailure) throw new InvalidOperationException(requeued.Error.Code);
            return requeued.Value >= StoredFileCleanupPolicy.BatchSize;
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
