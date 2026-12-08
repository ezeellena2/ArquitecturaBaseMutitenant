using System.Globalization;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using Hangfire;
using Hangfire.Common;
using Hangfire.Storage;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// Sincroniza el catálogo de <see cref="IScheduledJob"/> registrados con Hangfire en UTC y elimina con
/// <see cref="IRecurringJobManager.RemoveIfExists"/> únicamente los trabajos que ninguna réplica viva del clúster
/// declara, evitando que una copia saliente que reinicia o escala durante un despliegue borre los trabajos nuevos de la
/// versión entrante (ADR 0060 y 0076 §5 y §8).
/// </summary>
internal sealed partial class ScheduledJobCatalogSync(
    JobStorage jobStorage,
    IRecurringJobManager recurringJobs,
    ScheduledJobCatalog catalog,
    TimeProvider clock,
    ILogger<ScheduledJobCatalogSync> logger) : IHostedService
{
    private const string SyncLockResource = "mt:scheduled-job-catalog-sync";
    private const string ReplicasHashKey = "mt:scheduled-job-replicas";
    private static readonly TimeSpan SyncLockTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan BootGraceWindow = TimeSpan.FromSeconds(60);

    private bool _hosted;

    internal string ReplicaId { get; } = Guid.NewGuid().ToString("N");

    internal string ServerName => $"mt-{ReplicaId}";

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _hosted = true;
        return SyncCoreAsync(registerHostedReplica: true, unregisterHostedReplica: false, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (!_hosted)
        {
            return Task.CompletedTask;
        }

        _hosted = false;
        try
        {
            return SyncCoreAsync(registerHostedReplica: false, unregisterHostedReplica: true, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }
        catch
        {
            // Si la base ya cayó durante el apagado del contenedor, el ServerWatchdog vence el latido de esta copia solo.
            return Task.CompletedTask;
        }
    }

    public Task SyncAsync(CancellationToken cancellationToken) =>
        SyncCoreAsync(registerHostedReplica: _hosted, unregisterHostedReplica: false, cancellationToken);

    private Task SyncCoreAsync(bool registerHostedReplica, bool unregisterHostedReplica, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var nowUnixMs = clock.GetUtcNow().ToUnixTimeMilliseconds();
        var liveServerNames = jobStorage.GetMonitoringApi()
            .Servers()
            .Select(server => server.Name)
            .Where(static name => !string.IsNullOrWhiteSpace(name))
            .ToArray();

        using var connection = jobStorage.GetConnection();
        using var syncLock = connection.AcquireDistributedLock(SyncLockResource, SyncLockTimeout);

        var storedEntries = connection.GetAllEntriesFromHash(ReplicasHashKey) ?? new Dictionary<string, string>(StringComparer.Ordinal);
        if (unregisterHostedReplica)
        {
            storedEntries.Remove(ReplicaId);
        }
        else if (registerHostedReplica || IsServerLive(ReplicaId, liveServerNames))
        {
            var graceUntil = nowUnixMs + (long)BootGraceWindow.TotalMilliseconds;
            storedEntries[ReplicaId] = EncodeReplicaCatalog(graceUntil, catalog.All);
        }

        var aliveEntries = new Dictionary<string, string>(StringComparer.Ordinal);
        var alivePeerJobs = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (replicaId, encoded) in storedEntries)
        {
            if (!TryDecodeReplicaCatalog(encoded, out var graceUntilUnixMs, out var jobs))
            {
                continue;
            }

            var isSelfHosted = registerHostedReplica && string.Equals(replicaId, ReplicaId, StringComparison.Ordinal);
            if (!isSelfHosted && !IsServerLive(replicaId, liveServerNames) && nowUnixMs > graceUntilUnixMs)
            {
                continue;
            }

            aliveEntries[replicaId] = encoded;
            foreach (var (jobId, cron) in jobs)
            {
                alivePeerJobs[jobId] = cron;
            }
        }

        PersistAliveEntries(connection, aliveEntries);

        // Si la última réplica viva se está apagando (reinicio de una sola copia), deja la tabla de recurrentes intacta.
        if (unregisterHostedReplica && aliveEntries.Count == 0)
        {
            return Task.CompletedTask;
        }

        var desiredJobs = new Dictionary<string, string>(alivePeerJobs, StringComparer.Ordinal);
        if (!unregisterHostedReplica)
        {
            foreach (var descriptor in catalog.All)
            {
                desiredJobs[descriptor.Id] = descriptor.Cron;
            }
        }

        var existingIds = connection.GetRecurringJobs()
            .Select(job => job.Id)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var existingId in existingIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!desiredJobs.ContainsKey(existingId))
            {
                recurringJobs.RemoveIfExists(existingId);
                LogRemovedJob(logger, existingId);
            }
        }

        var options = new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc };
        foreach (var (jobId, cron) in desiredJobs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            recurringJobs.AddOrUpdate(
                jobId,
                Job.FromExpression<ScheduledJobDispatcher>(dispatcher => dispatcher.RunAsync(jobId, CancellationToken.None)),
                cron,
                options);
        }

        return Task.CompletedTask;
    }

    private static bool IsServerLive(string replicaId, string[] liveServerNames)
    {
        var prefix = $"mt-{replicaId}:";
        var exact = $"mt-{replicaId}";
        foreach (var name in liveServerNames)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal) || string.Equals(name, exact, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static void PersistAliveEntries(IStorageConnection connection, Dictionary<string, string> aliveEntries)
    {
        using var transaction = connection.CreateWriteTransaction();
        transaction.RemoveHash(ReplicasHashKey);
        if (aliveEntries.Count > 0)
        {
            transaction.SetRangeInHash(ReplicasHashKey, aliveEntries);
        }

        transaction.Commit();
    }

    private static string EncodeReplicaCatalog(long graceUntilUnixMs, IReadOnlyCollection<ScheduledJobDescriptor> descriptors)
    {
        var builder = new StringBuilder();
        builder.Append(VersionWireFormatter.Format(graceUntilUnixMs));
        foreach (var descriptor in descriptors)
        {
            builder.Append('\n').Append(descriptor.Id).Append('\t').Append(descriptor.Cron);
        }

        return builder.ToString();
    }

    private static bool TryDecodeReplicaCatalog(
        string? encoded,
        out long graceUntilUnixMs,
        out List<(string Id, string Cron)> jobs)
    {
        graceUntilUnixMs = 0;
        jobs = [];
        if (string.IsNullOrWhiteSpace(encoded))
        {
            return false;
        }

        var lines = encoded.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0 || !long.TryParse(lines[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out graceUntilUnixMs))
        {
            return false;
        }

        for (var index = 1; index < lines.Length; index++)
        {
            var separator = lines[index].IndexOf('\t', StringComparison.Ordinal);
            if (separator <= 0 || separator >= lines[index].Length - 1)
            {
                continue;
            }

            jobs.Add((lines[index][..separator], lines[index][(separator + 1)..]));
        }

        return true;
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Removed undeclared scheduled job '{JobId}' from Hangfire recurring catalog.")]
    private static partial void LogRemovedJob(ILogger logger, string jobId);
}
