using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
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

    public async Task<ScheduledJobResult> RunAsync(CancellationToken ct)
    {
        var progress = new CleanupProgress();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        try { await ReconcileJournalAsync(progress, nowUtc - StoredFileCleanupPolicy.JournalGrace, ct); }
        catch (Exception error) when (error is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            progress.Failures++;
            ExceptionLog.Write(logger, "StoredFileJournalEnumerate", error);
        }
        return await RequeueReleasedAsync(ct, progress: progress);
    }

    private async Task ReconcileJournalAsync(CleanupProgress progress, DateTime cutoffUtc, CancellationToken ct)
    {
        await foreach (var page in journal.ReadUnconfirmedFilePagesAsync(cutoffUtc, ct))
        {
            var platformKeys = page.Where(item => item.OrganizationId is null).Select(item => item.StorageKey).ToArray();
            if (platformKeys.Length > 0)
                await RunPlatformAsync(progress, (services, token) => ReconcileKeysAsync(progress, services, platformKeys, token), ct);

            var byOwner = page.Where(item => item.OrganizationId is not null).GroupBy(item => item.OrganizationId!.Value)
                .ToDictionary(group => group.Key, group => group.Select(item => item.StorageKey).ToArray());
            var failed = await scopes.RunAsync(byOwner.Keys, (services, token) =>
            {
                var tenant = services.GetRequiredService<ITenantContext>();
                return ReconcileKeysAsync(progress, services, byOwner[tenant.RequiredTenantId], token);
            }, ct);
            progress.Failures += failed;
        }

        await journal.DiscardInterruptedAsync(FileJournal.Category, cutoffUtc, ct);
        await journal.DiscardInterruptedAsync(LocalFileUploadGrants.BlockCategory, cutoffUtc, ct);
    }

    // La limpieza de partes comparte tiempo y turnos con los demás dueños. El archivo saneado usa otra clave.
    private async Task<bool> DiscardBlockPageAsync(DateTime cutoffUtc, CancellationToken ct)
    {
        var blocks = await journal.ListUnconfirmedAsync(LocalFileUploadGrants.BlockCategory, cutoffUtc, ct);
        foreach (var key in blocks) await files.DeleteAsync(key, ct);
        return blocks.Count >= StoredFileCleanupPolicy.BatchSize;
    }

    private async Task ReconcileKeysAsync(CleanupProgress progress, IServiceProvider services, string[] keys, CancellationToken ct)
    {
        var reader = services.GetRequiredService<IStoredFileCleanupReader>();
        var referenced = (await reader.ListReferencedKeysAsync(keys, ct)).ToHashSet(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            try
            {
                if (referenced.Contains(key)) await journal.ConfirmAsync(key, FileJournal.Category, ct);
                else await files.DeleteAsync(key, ct);
                progress.Affected++;
            }
            catch (Exception error) when (error is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                progress.Failures++;
                ExceptionLog.Write(logger, "StoredFileJournalReconcile", error);
            }
        }
    }

    /// <summary>
    /// Lo que falló, quedó en revisión, reservó una copia que no volvió o se perdió con la cola de RabbitMQ. Una falla no frena a los demás
    /// dueños, y al final se propaga: la pasada figura fallida y, si fue la base, el rescate del arranque se repite.
    /// </summary>
    internal async Task<ScheduledJobResult> RequeueReleasedAsync(CancellationToken ct, TimeSpan? budget = null,
        CleanupProgress? progress = null)
    {
        var cutoffUtc = clock.GetUtcNow().UtcDateTime - StoredFileCleanupPolicy.ReleasedGrace;
        var owners = await scopes.RunInScopeAsync(null, (services, token) => services
            .GetRequiredService<IStoredFileCleanupReader>()
            .FindReleasedFileOwnersAsync(cutoffUtc, clock.GetUtcNow().UtcDateTime, token), ct);

        // Una página por turno y por dueño: después de una caída larga del almacén, uno con miles de archivos no deja sin turno a los demás.
        List<CleanupLane> lanes = [.. owners.OrganizationIds.Select(id => scopes.Lane(id, RequeuePageAsync, rethrow: true))];
        if (owners.PlatformDue) lanes.Insert(0, token => scopes.RunInScopeAsync(null, RequeuePageAsync, token));
        if (progress is not null)
        {
            var abandoned = clock.GetUtcNow().UtcDateTime - StoredFileCleanupPolicy.JournalGrace;
            lanes.Add(token => DiscardBlockPageAsync(abandoned, token));
            var completed = await CleanupDrain.RunScheduledAsync(clock, lanes, progress, logger, Id, ct, budget);
            return progress.Finish(completed);
        }

        // El rescate de arranque sigue necesitando la excepción de base para decidir si vuelve a intentar.
        var finished = await CleanupDrain.RunAllAsync(clock, lanes, error => ExceptionLog.Write(logger, nameof(StoredFileSafetyNetJob), error), ct, budget);
        if (!finished) CleanupDrain.LogUnfinished(logger, Id);
        return CleanupProgress.Result(0, !finished, null);

        async Task<bool> RequeuePageAsync(IServiceProvider services, CancellationToken token)
        {
            var requeued = await services.GetRequiredService<IStoredFileCleanupService>().RequeueReleasedPageAsync(cutoffUtc, token);
            if (requeued.IsFailure) throw new InvalidOperationException(requeued.Error.Code);
            if (progress is not null) progress.Affected += requeued.Value;
            return requeued.Value >= StoredFileCleanupPolicy.BatchSize;
        }
    }

    // Una falla de Plataforma no frena la limpieza de las organizaciones descubiertas.
    private async Task RunPlatformAsync(CleanupProgress progress, Func<IServiceProvider, CancellationToken, Task> job, CancellationToken ct)
    {
        try { await scopes.RunInScopeAsync(null, job, ct); }
        catch (Exception error) when (error is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            progress.Failures++;
            ExceptionLog.Write(logger, nameof(StoredFileSafetyNetJob), error);
        }
    }
}
