using System.Resources;
using System.Diagnostics;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Hangfire;
using Hangfire.AspNetCore;
using Hangfire.Common;
using Hangfire.PostgreSql;
using Hangfire.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// ADR 0076 §5 y §8 (B3): comprueba con dos <see cref="BackgroundJobServer"/> reales sobre la misma base PostgreSQL
/// que cada disparo recurrente corre una sola vez, que una segunda vez concurrente se saltea con <c>Canceled</c> sin
/// fallar ni bloquear workers, que un id desconocido en una copia vieja no falla, que <see cref="ScheduledJobCatalogSync"/>
/// sincroniza en UTC y elimina trabajos retirados, y que una excepción de proveedor queda saneada en <c>hangfire</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class ScheduledJobClusterTests(ApiFactory factory)
{
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(15);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_locked_history_table_costs_one_recording_timeout_but_does_not_stop_the_job()
    {
        var state = new ClusterProbeState();
        await using var node = BuildClusterNode(state, includeObsolete: false);
        await using var scope = node.Services.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<ScheduledJobDispatcher>();
        await using var db = new NpgsqlConnection(factory.AdminConnectionString);
        await db.OpenAsync(Ct);
        await using var control = await db.BeginTransactionAsync(Ct);
        await using var block = new NpgsqlCommand("""LOCK TABLE platform."ScheduledJobRuns" IN SHARE MODE""", db, control);
        await block.ExecuteNonQueryAsync(Ct);
        await using var count = new NpgsqlCommand("""
            SELECT count(*) FROM platform."ScheduledJobRuns" WHERE "JobId" = @id
            """, db, control);
        count.Parameters.AddWithValue("id", OnceProbeJob.Id);
        var before = Assert.IsType<long>(await count.ExecuteScalarAsync(Ct));
        var timer = Stopwatch.StartNew();
        await dispatcher.RunAsync(OnceProbeJob.Id, Ct).WaitAsync(WaitTimeout, Ct);
        timer.Stop();
        // Tres segundos para guardar, con margen solo para la activación del trabajo y la vuelta del reloj.
        Assert.InRange(timer.Elapsed, TimeSpan.FromSeconds(2.8), TimeSpan.FromSeconds(4));
        Assert.Equal(1, state.OnceExecutions);
        Assert.Equal(before, await count.ExecuteScalarAsync(Ct));
        await control.RollbackAsync(Ct);

        await dispatcher.RunAsync(OnceProbeJob.Id, Ct);
        Assert.Equal(2, state.OnceExecutions);
        await AssertLastRunAsync(OnceProbeJob.Id, state.OnceResult);
    }

    [Fact]
    public void Duplicate_or_malformed_job_ids_fail_at_startup()
    {
        var duplicateServices = new ServiceCollection();
        duplicateServices.AddScheduledJob<OnceProbeJob>();
        Assert.Throws<InvalidOperationException>(() => duplicateServices.AddScheduledJob<DuplicateIdProbeJob>());

        var malformedServices = new ServiceCollection();
        Assert.Throws<ArgumentException>(() => malformedServices.AddScheduledJob<MalformedIdProbeJob>());
    }

    [Fact]
    public async Task Two_servers_run_each_occurrence_once_and_skip_overlapping_runs()
    {
        var state = new ClusterProbeState();
        await using var nodeA = BuildClusterNode(state, includeObsolete: false);
        await using var nodeB = BuildClusterNode(state, includeObsolete: false);

        await nodeA.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);

        using var serverA = StartServer(nodeA.Services, "node-a");
        using var serverB = StartServer(nodeB.Services, "node-b");

        var manager = (IRecurringJobManagerV2)nodeA.Services.GetRequiredService<IRecurringJobManager>();

        // Caso 1: un disparo corre una sola vez entre los dos servidores.
        var singleJobId = manager.TriggerJob(OnceProbeJob.Id);
        var singleState = await WaitForTerminalStateAsync(nodeA.Storage, singleJobId, Ct);
        Assert.Equal("Succeeded", singleState);
        Assert.Equal(1, state.OnceExecutions);
        await AssertLastRunAsync(OnceProbeJob.Id, state.OnceResult);

        // Caso 2: mientras una corrida está en curso, una segunda vez se saltea con Canceled (Deleted) sin esperar ni fallar.
        var firstBlockingId = manager.TriggerJob(BlockingProbeJob.Id);
        try
        {
            await state.BlockingEntered.Task.WaitAsync(WaitTimeout, Ct);

            var skippedBefore = await CountOverlapsAsync();
            var secondBlockingId = manager.TriggerJob(BlockingProbeJob.Id);
            var skippedState = await WaitForTerminalStateAsync(nodeA.Storage, secondBlockingId, Ct);
            Assert.Equal("Deleted", skippedState);
            Assert.Equal(skippedBefore + 1, await CountOverlapsAsync());
            Assert.Equal(1, state.BlockingExecutions);
            Assert.Equal(1, state.MaxConcurrentBlocking);
        }
        finally
        {
            state.ReleaseBlocking.TrySetResult();
        }

        var firstState = await WaitForTerminalStateAsync(nodeA.Storage, firstBlockingId, Ct);
        Assert.Equal("Succeeded", firstState);
        Assert.Equal(1, state.BlockingExecutions);
    }

    [Fact]
    public async Task A_run_longer_than_the_hangfire_lock_timeout_still_skips_the_next_occurrence()
    {
        // El lock distribuido de Hangfire vence (DistributedLockTimeout, 10 min por defecto; 1 s acá) sin renovarse, y quien
        // llega lo borra por viejo: el lock de cada trabajo no puede depender de él, sino durar lo que dure la corrida.
        var state = new ClusterProbeState();
        await using var nodeA = BuildClusterNode(state, includeObsolete: false, hangfireLockTimeout: TimeSpan.FromSeconds(1));
        await using var nodeB = BuildClusterNode(state, includeObsolete: false, hangfireLockTimeout: TimeSpan.FromSeconds(1));
        await nodeA.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);

        using var serverA = StartServer(nodeA.Services, "node-a");
        using var serverB = StartServer(nodeB.Services, "node-b");
        var manager = (IRecurringJobManagerV2)nodeA.Services.GetRequiredService<IRecurringJobManager>();

        var firstBlockingId = manager.TriggerJob(BlockingProbeJob.Id);
        try
        {
            await state.BlockingEntered.Task.WaitAsync(WaitTimeout, Ct);
            await Task.Delay(TimeSpan.FromSeconds(2.5), Ct);

            var secondBlockingId = manager.TriggerJob(BlockingProbeJob.Id);
            var skippedState = await WaitForTerminalStateAsync(nodeA.Storage, secondBlockingId, Ct);
            Assert.Equal("Deleted", skippedState);
            Assert.Equal(1, state.BlockingExecutions);
            Assert.Equal(1, state.MaxConcurrentBlocking);
        }
        finally
        {
            state.ReleaseBlocking.TrySetResult();
        }

        Assert.Equal("Succeeded", await WaitForTerminalStateAsync(nodeA.Storage, firstBlockingId, Ct));
    }

    [Fact]
    public async Task Running_jobs_on_every_worker_do_not_hold_the_connections_of_the_hangfire_pool()
    {
        // Dos trabajos largos, uno por worker, con un pool de Hangfire de dos conexiones: ninguno puede quedarse con una
        // mientras corre, porque el tablero, el latido y el programador de esa copia las siguen usando.
        var state = new ClusterProbeState();
        await using var node = BuildClusterNode(state, includeObsolete: false, poolTimeoutSeconds: 10);
        await node.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);

        using var server = StartServer(node.Services, "node-busy");
        var manager = (IRecurringJobManagerV2)node.Services.GetRequiredService<IRecurringJobManager>();

        var blockingId = manager.TriggerJob(BlockingProbeJob.Id);
        var secondBlockingId = manager.TriggerJob(SecondBlockingProbeJob.Id);
        try
        {
            await state.BlockingEntered.Task.WaitAsync(WaitTimeout, Ct);
            await state.SecondBlockingEntered.Task.WaitAsync(WaitTimeout, Ct);

            var watch = Stopwatch.StartNew();
            var statistics = node.Storage.GetMonitoringApi().GetStatistics();
            Assert.Equal(2, statistics.Processing);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"The dashboard waited {watch.Elapsed} for a connection.");
        }
        finally
        {
            state.ReleaseBlocking.TrySetResult();
        }

        Assert.Equal("Succeeded", await WaitForTerminalStateAsync(node.Storage, blockingId, Ct));
        Assert.Equal("Succeeded", await WaitForTerminalStateAsync(node.Storage, secondBlockingId, Ct));
    }

    [Fact]
    public async Task Unknown_job_id_is_skipped_without_failing_and_catalog_sync_removes_undeclared_jobs()
    {
        var state = new ClusterProbeState();
        await using var oldNode = BuildClusterNode(state, includeObsolete: true);
        await using var newNode = BuildClusterNode(state, includeObsolete: false);

        // La versión anterior sincronizó dos trabajos en UTC, guardando siempre ScheduledJobDispatcher.RunAsync.
        await oldNode.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        using (var connection = oldNode.Storage.GetConnection())
        {
            var recurring = connection.GetRecurringJobs();
            Assert.Contains(recurring, job => job.Id == OnceProbeJob.Id
                && job.TimeZoneId == TimeZoneInfo.Utc.Id
                && job.Job?.Type == typeof(ScheduledJobDispatcher)
                && job.Job.Method.Name == nameof(ScheduledJobDispatcher.RunAsync));
            Assert.Contains(recurring, job => job.Id == ObsoleteProbeJob.Id);
        }

        // Al arrancar la nueva versión sin ObsoleteProbeJob, la sincronización lo borra con RemoveIfExists.
        await newNode.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        using (var connection = newNode.Storage.GetConnection())
        {
            var ids = connection.GetRecurringJobs().Select(job => job.Id).ToArray();
            Assert.Contains(OnceProbeJob.Id, ids);
            Assert.DoesNotContain(ObsoleteProbeJob.Id, ids);
        }

        // Si durante el despliegue una copia recibe un id que no conoce, lo registra y termina sin fallar.
        using var server = StartServer(newNode.Services, "node-rolling");
        var client = newNode.Services.GetRequiredService<IBackgroundJobClient>();
        var unknownBackgroundId = client.Create(
            Job.FromExpression<ScheduledJobDispatcher>(d => d.RunAsync("future.new-release-job", CancellationToken.None)),
            new Hangfire.States.EnqueuedState());

        var terminal = await WaitForTerminalStateAsync(newNode.Storage, unknownBackgroundId, Ct);
        Assert.Equal("Succeeded", terminal);
    }

    [Fact]
    public async Task Failing_job_persists_sanitized_exception_without_original_message_or_automatic_retries()
    {
        const string sensitiveEmail = "secreto-cliente@example.test";
        const string sensitivePhone = "+5491166667777";
        const string sensitiveToken = "meta-bearer-secret-998877";

        var state = new ClusterProbeState
        {
            FailureMessage = $"Provider rejected {sensitiveEmail} phone={sensitivePhone} token={sensitiveToken}",
        };
        await using var node = BuildClusterNode(state, includeObsolete: false);
        await node.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);

        using var server = StartServer(node.Services, "node-fail");
        var manager = (IRecurringJobManagerV2)node.Services.GetRequiredService<IRecurringJobManager>();
        var failingJobId = manager.TriggerJob(FailingProbeJob.Id);

        var terminal = await WaitForTerminalStateAsync(node.Storage, failingJobId, Ct);
        Assert.Equal("Failed", terminal);
        Assert.Equal(1, state.FailingExecutions);
        await AssertLastRunAsync(FailingProbeJob.Id, new(JobRunOutcome.Failed, JobRunReason.ExecutionFailed));

        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT coalesce(string_agg(s.data::text || ' ' || coalesce(s.reason, ''), ' '), '')
            FROM hangfire.state s
            WHERE s.jobid = @jobId
            """, admin);
        command.Parameters.AddWithValue("jobId", long.Parse(failingJobId, System.Globalization.CultureInfo.InvariantCulture));
        var storedPayload = (string)(await command.ExecuteScalarAsync(Ct))!;

        Assert.Contains(nameof(ScheduledJobFailedException), storedPayload, StringComparison.Ordinal);
        Assert.Contains(FailingProbeJob.Id, storedPayload, StringComparison.Ordinal);
        Assert.Contains(nameof(HttpRequestException), storedPayload, StringComparison.Ordinal);
        Assert.DoesNotContain(sensitiveEmail, storedPayload, StringComparison.Ordinal);
        Assert.DoesNotContain(sensitivePhone, storedPayload, StringComparison.Ordinal);
        Assert.DoesNotContain(sensitiveToken, storedPayload, StringComparison.Ordinal);

        await using var expireCommand = new NpgsqlCommand("SELECT expireat FROM hangfire.job WHERE id = @jobId", admin);
        expireCommand.Parameters.AddWithValue("jobId", long.Parse(failingJobId, System.Globalization.CultureInfo.InvariantCulture));
        var expireAt = await expireCommand.ExecuteScalarAsync(Ct);
        Assert.False(expireAt is null or DBNull, "A failed job must carry expireat so read-only /ops/hangfire tables do not grow forever.");
    }

    [Fact]
    public async Task Older_replica_booting_during_rolling_deploy_keeps_newer_replica_jobs_until_rollback()
    {
        var state = new ClusterProbeState();
        await using var v2Node = BuildClusterNode(state, includeObsolete: false, includeNewRelease: true);
        await using var v1AutoscaleNode = BuildClusterNode(state, includeObsolete: false, includeNewRelease: false);

        var v2Sync = v2Node.Services.GetRequiredService<ScheduledJobCatalogSync>();
        var v1Sync = v1AutoscaleNode.Services.GetRequiredService<ScheduledJobCatalogSync>();

        await v2Sync.StartAsync(Ct);
        using var v2Server = StartServer(v2Node.Services, v2Sync.ServerName, exactServerName: false);

        // Mientras V2 está viva, una copia V1 reinicia o autoescala: no debe borrar el trabajo nuevo de V2.
        await v1Sync.StartAsync(Ct);
        using (var v1Server = StartServer(v1AutoscaleNode.Services, v1Sync.ServerName, exactServerName: false))
        {
            using var connection = v2Node.Storage.GetConnection();
            var ids = connection.GetRecurringJobs().Select(job => job.Id).ToArray();
            Assert.Contains(NewReleaseProbeJob.Id, ids);
        }

        // V1 termina de drenar y se apaga: el trabajo nuevo de V2 sigue registrado.
        await v1Sync.StopAsync(Ct);
        using (var connection = v2Node.Storage.GetConnection())
        {
            var ids = connection.GetRecurringJobs().Select(job => job.Id).ToArray();
            Assert.Contains(NewReleaseProbeJob.Id, ids);
        }

        // Si en cambio se vuelve atrás a V1 (V2 se apaga y V1 queda sola), el trabajo de V2 sí se retira.
        await v1Sync.StartAsync(Ct);
        using var rollbackServer = StartServer(v1AutoscaleNode.Services, v1Sync.ServerName, exactServerName: false);
        v2Server.Dispose();
        await v2Sync.StopAsync(Ct);

        using (var connection = v1AutoscaleNode.Storage.GetConnection())
        {
            var ids = connection.GetRecurringJobs().Select(job => job.Id).ToArray();
            Assert.Contains(OnceProbeJob.Id, ids);
            Assert.DoesNotContain(NewReleaseProbeJob.Id, ids);
        }

        await v1Sync.StopAsync(Ct);
    }

    /// <summary>
    /// Un horario que cambia de versión: mientras conviven, la copia anterior puede reponer el suyo al arrancar, y un trabajo que
    /// limpia corre de más. En cuanto se va, o en cuanto arranca otra nueva si se cayó sin avisar, queda el nuevo.
    /// </summary>
    [Fact]
    public async Task A_new_schedule_stays_once_the_copies_of_the_previous_version_are_gone()
    {
        var state = new ClusterProbeState();
        await using var oldNode = BuildClusterNode(state, includeObsolete: false, previousSchedule: true);
        await using var newNode = BuildClusterNode(state, includeObsolete: false);
        await using var otherNewNode = BuildClusterNode(state, includeObsolete: false);
        var oldSync = oldNode.Services.GetRequiredService<ScheduledJobCatalogSync>();
        var newSync = newNode.Services.GetRequiredService<ScheduledJobCatalogSync>();
        var otherNewSync = otherNewNode.Services.GetRequiredService<ScheduledJobCatalogSync>();

        await oldSync.StartAsync(Ct);
        Assert.Equal(PreviousOnceProbeJob.Cron, OnceCron(newNode.Storage));
        await newSync.StartAsync(Ct);
        Assert.Equal(OnceProbeJob.Cron, OnceCron(newNode.Storage));
        using var server = StartServer(newNode.Services, newSync.ServerName, exactServerName: false);

        // Una copia anterior que reinicia en medio del despliegue repone el suyo, y al apagarse deja el nuevo.
        await oldSync.StartAsync(Ct);
        Assert.Equal(PreviousOnceProbeJob.Cron, OnceCron(newNode.Storage));
        await oldSync.StopAsync(Ct);
        Assert.Equal(OnceProbeJob.Cron, OnceCron(newNode.Storage));

        // Si en cambio se cayó sin apagarse, lo corrige la próxima copia nueva que arranca.
        await oldSync.StartAsync(Ct);
        await otherNewSync.StartAsync(Ct);
        Assert.Equal(OnceProbeJob.Cron, OnceCron(newNode.Storage));
        await otherNewSync.StopAsync(Ct);
        await oldSync.StopAsync(Ct);
        await newSync.StopAsync(Ct);

        static string OnceCron(JobStorage storage)
        {
            using var connection = storage.GetConnection();
            return Assert.Single(connection.GetRecurringJobs(), job => job.Id == OnceProbeJob.Id).Cron;
        }
    }

    /// <summary>
    /// Con una pasada por día, perder una importa: si a esa hora no había ninguna copia encendida, corre al arrancar la primera, una
    /// sola vez aunque hayan faltado varias, y sigue con su horario.
    /// </summary>
    [Fact]
    public async Task A_daily_run_missed_with_every_copy_off_runs_once_when_one_starts()
    {
        var state = new ClusterProbeState();
        await using var node = BuildClusterNode(state, includeObsolete: false);
        await using var other = BuildClusterNode(state, includeObsolete: false);
        await node.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        // Corrió hace cuatro días y desde entonces no hubo nadie: Hangfire cuenta lo perdido desde la última corrida.
        var missedUtc = TimeProvider.System.GetUtcNow().UtcDateTime.AddDays(-3);
        using (var connection = node.Storage.GetConnection())
        using (var transaction = connection.CreateWriteTransaction())
        {
            transaction.SetRangeInHash($"recurring-job:{OnceProbeJob.Id}",
            [
                new KeyValuePair<string, string>("LastExecution", JobHelper.SerializeDateTime(missedUtc.AddDays(-1))),
                new KeyValuePair<string, string>("NextExecution", JobHelper.SerializeDateTime(missedUtc)),
            ]);
            transaction.AddToSet("recurring-jobs", OnceProbeJob.Id, JobHelper.ToTimestamp(missedUtc));
            transaction.Commit();
        }

        // Volver a registrar el catálogo al arrancar no corre la fecha que quedó atrás.
        await node.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        await other.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        using var server = StartServer(node.Services, "node-late");
        using var otherServer = StartServer(other.Services, "node-late-too");

        var watch = Stopwatch.StartNew();
        while (state.OnceExecutions == 0 && watch.Elapsed < WaitTimeout) await Task.Delay(75, Ct);
        await Task.Delay(TimeSpan.FromSeconds(1), Ct);
        Assert.Equal(1, state.OnceExecutions);
        using var read = node.Storage.GetConnection();
        Assert.True(Assert.Single(read.GetRecurringJobs(), job => job.Id == OnceProbeJob.Id).NextExecution > TimeProvider.System.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public async Task Dropping_lock_connection_mid_run_cancels_active_job_and_lock_open_failure_is_sanitized()
    {
        var lockAppName = $"hf-drop-locks-{Guid.NewGuid():N}";
        var state = new ClusterProbeState();
        await using var node = BuildClusterNode(
            state,
            includeObsolete: false,
            lockWatchInterval: TimeSpan.FromMilliseconds(100),
            locksApplicationName: lockAppName);
        await node.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);

        using (var server = StartServer(node.Services, "node-lock-drop"))
        {
            var manager = (IRecurringJobManagerV2)node.Services.GetRequiredService<IRecurringJobManager>();
            var runningJobId = manager.TriggerJob(BlockingProbeJob.Id);

            try
            {
                await state.BlockingEntered.Task.WaitAsync(WaitTimeout, Ct);

                // Corta desde PostgreSQL la sesión sin pool que sostiene el advisory lock mientras el job sigue corriendo.
                var superuserOnDb = new NpgsqlConnectionStringBuilder(factory.BootstrapConnectionString)
                {
                    Database = factory.DatabaseName,
                }.ConnectionString;
                await using (var superuser = new NpgsqlConnection(superuserOnDb))
                {
                    await superuser.OpenAsync(Ct);
                    await using var terminate = new NpgsqlCommand("""
                        SELECT count(pg_terminate_backend(pid))::int
                        FROM pg_stat_activity
                        WHERE datname = @database AND application_name = @appName
                        """, superuser);
                    terminate.Parameters.AddWithValue("database", factory.DatabaseName);
                    terminate.Parameters.AddWithValue("appName", lockAppName);
                    var terminated = (int)(await terminate.ExecuteScalarAsync(Ct))!;
                    Assert.Equal(1, terminated);
                }

                // El vigía del lock detecta la sesión caída y cancela el CancellationToken del trabajo en curso.
                var terminalAfterDrop = await WaitForTerminalStateAsync(node.Storage, runningJobId, Ct);
                Assert.Equal("Failed", terminalAfterDrop);
                await AssertLastRunAsync(BlockingProbeJob.Id, new(JobRunOutcome.Failed, JobRunReason.Interrupted));
            }
            finally
            {
                state.ReleaseBlocking.TrySetResult();
            }
        }

        // Si abrir la conexión del lock falla en OnPerforming, la excepción en hangfire.state también queda saneada.
        var brokenLocks = "Host=127.0.0.1;Port=1;Database=broken;Username=mt_app;Password=secreto-lock-password;Timeout=1;Pooling=false";
        await using var brokenNode = BuildClusterNode(state, includeObsolete: false, customLocksConnectionString: brokenLocks);
        using var brokenServer = StartServer(brokenNode.Services, "node-broken-lock");
        var brokenManager = (IRecurringJobManagerV2)brokenNode.Services.GetRequiredService<IRecurringJobManager>();
        var brokenJobId = brokenManager.TriggerJob(OnceProbeJob.Id);

        Assert.Equal("Failed", await WaitForTerminalStateAsync(brokenNode.Storage, brokenJobId, Ct));

        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(Ct);
        await using var stateQuery = new NpgsqlCommand("""
            SELECT coalesce(string_agg(s.data::text || ' ' || coalesce(s.reason, ''), ' '), '')
            FROM hangfire.state s
            WHERE s.jobid = @jobId
            """, admin);
        stateQuery.Parameters.AddWithValue("jobId", long.Parse(brokenJobId, System.Globalization.CultureInfo.InvariantCulture));
        var brokenPayload = (string)(await stateQuery.ExecuteScalarAsync(Ct))!;

        Assert.Contains(nameof(ScheduledJobFailedException), brokenPayload, StringComparison.Ordinal);
        Assert.DoesNotContain("secreto-lock-password", brokenPayload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("127.0.0.1", brokenPayload, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, true, "Failed")]
    [InlineData(1, false, "Failed")]
    [InlineData(0, true, "Succeeded")]
    public async Task Partial_runs_preserve_failures_and_budget_and_only_failures_are_red(int failures, bool pending, string expectedState)
    {
        var result = failures == 0
            ? new ScheduledJobResult(JobRunOutcome.Partial, JobRunReason.TimeBudgetExhausted, HasPendingWork: true, Affected: 2)
            : new ScheduledJobResult(JobRunOutcome.Partial, JobRunReason.ScopesFailed, failures, pending, 2);
        await using var node = BuildClusterNode(new ClusterProbeState { OnceResult = result }, includeObsolete: false);
        await node.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        using var server = StartServer(node.Services, "node-partial");
        var manager = (IRecurringJobManagerV2)node.Services.GetRequiredService<IRecurringJobManager>();
        var occurrence = manager.TriggerJob(OnceProbeJob.Id);

        Assert.Equal(expectedState, await WaitForTerminalStateAsync(node.Storage, occurrence, Ct));
        await AssertLastRunAsync(OnceProbeJob.Id, result);
    }

    private async Task AssertLastRunAsync(string id, ScheduledJobResult result)
    {
        await using var connection = new NpgsqlConnection(factory.RuntimeConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT "Outcome", "Reason", "FailedScopes", "HasPendingWork", "Affected", "FinishedAtUtc"
            FROM platform."ScheduledJobRuns"
            WHERE "JobId" = @id AND "Origin" = 'Scheduled' ORDER BY "Number" DESC LIMIT 1
            """, connection);
        command.Parameters.AddWithValue("id", id);
        await using var row = await command.ExecuteReaderAsync(Ct);
        Assert.True(await row.ReadAsync(Ct));
        Assert.Equal(result.Outcome.ToString(), row.GetString(0));
        Assert.Equal(result.Reason?.ToString(), row.IsDBNull(1) ? null : row.GetString(1));
        Assert.Equal(result.FailedScopes, row.IsDBNull(2) ? null : row.GetInt32(2));
        Assert.Equal(result.HasPendingWork, row.GetBoolean(3));
        Assert.Equal(result.Affected, row.IsDBNull(4) ? null : row.GetInt64(4));
        Assert.False(row.IsDBNull(5));
    }

    private async Task<long> CountOverlapsAsync()
    {
        await using var connection = new NpgsqlConnection(factory.RuntimeConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT COUNT(*) FROM platform."ScheduledJobRuns"
            WHERE "JobId" = @id AND "Outcome" = 'Skipped' AND "Reason" = 'AlreadyRunning'
                AND "StartedAtUtc" = "FinishedAtUtc"
            """, connection);
        command.Parameters.AddWithValue("id", BlockingProbeJob.Id);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    private ClusterNode BuildClusterNode(
        ClusterProbeState state,
        bool includeObsolete,
        TimeSpan? hangfireLockTimeout = null,
        int poolTimeoutSeconds = 15,
        bool includeNewRelease = false,
        bool previousSchedule = false,
        TimeSpan? lockWatchInterval = null,
        string? locksApplicationName = null,
        string? customLocksConnectionString = null)
    {
        SchedulingRegistration.EnsureSerializerConfigured();

        var storageOptions = new PostgreSqlStorageOptions
        {
            SchemaName = HangfireSchemaInstaller.SchemaName,
            PrepareSchemaIfNecessary = false,
            QueuePollInterval = TimeSpan.FromMilliseconds(150),
            EnableLongPolling = false,
            UseSlidingInvisibilityTimeout = true,
            DistributedLockTimeout = hangfireLockTimeout ?? TimeSpan.FromMinutes(10),
        };
        var connectionString = new NpgsqlConnectionStringBuilder(factory.RuntimeConnectionString)
        {
            Pooling = true,
            MinPoolSize = 0,
            MaxPoolSize = 2,
            Timeout = poolTimeoutSeconds,
            ApplicationName = $"hf-cluster-{Guid.NewGuid():N}",
        }.ConnectionString;
        var locksConnectionString = customLocksConnectionString ?? new NpgsqlConnectionStringBuilder(factory.RuntimeConnectionString)
        {
            Pooling = false,
            ApplicationName = locksApplicationName ?? $"hf-cluster-locks-{Guid.NewGuid():N}",
        }.ConnectionString;
        var storage = SchedulingRegistration.CreateStorage(
            connectionString,
            locksConnectionString,
            storageOptions,
            lockWatchInterval: lockWatchInterval);

        var services = new ServiceCollection();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(state);
        services.AddScoped(_ => new RecordingScope(factory.Services));
        services.AddScoped(provider => provider.GetRequiredService<RecordingScope>().Runs);
        services.AddScoped(provider => provider.GetRequiredService<RecordingScope>().Policies);
        services.AddSingleton<JobStorage>(storage);
        // Los nodos de prueba comparten proceso y pueden apagarse en cualquier orden.
        // Sus clientes no deben instalar un ILoggerFactory de vida limitada en Hangfire.
        services.AddSingleton<IRecurringJobManager>(provider => new RecurringJobManager(provider.GetRequiredService<JobStorage>()));
        services.AddSingleton<IBackgroundJobClient>(provider => new BackgroundJobClient(provider.GetRequiredService<JobStorage>()));
        services.AddScheduledJobInfrastructure();
        services.AddSingleton<ScheduledJobCatalogSync>();
        if (previousSchedule) services.AddScheduledJob<PreviousOnceProbeJob>();
        else services.AddScheduledJob<OnceProbeJob>();
        services.AddScheduledJob<BlockingProbeJob>();
        services.AddScheduledJob<SecondBlockingProbeJob>();
        services.AddScheduledJob<FailingProbeJob>();
        if (includeObsolete)
        {
            services.AddScheduledJob<ObsoleteProbeJob>();
        }

        if (includeNewRelease)
        {
            services.AddScheduledJob<NewReleaseProbeJob>();
        }

        return new ClusterNode(services.BuildServiceProvider(), storage);
    }

    private static BackgroundJobServer StartServer(IServiceProvider services, string serverName, int workerCount = 2, bool exactServerName = true)
    {
        var storage = services.GetRequiredService<JobStorage>();
        // Cada nodo activa el despachador con su propio contenedor y catálogo.
        var activator = new AspNetCoreJobActivator(services.GetRequiredService<IServiceScopeFactory>());
        var options = new BackgroundJobServerOptions
        {
            ServerName = exactServerName ? $"{serverName}-{Guid.NewGuid():N}" : serverName,
            WorkerCount = workerCount,
            Activator = activator,
            SchedulePollingInterval = TimeSpan.FromMilliseconds(200),
            HeartbeatInterval = TimeSpan.FromSeconds(30),
            CancellationCheckInterval = TimeSpan.FromSeconds(30),
            ServerTimeout = TimeSpan.FromMinutes(5),
        };
        return new BackgroundJobServer(options, storage);
    }

    private static async Task<string> WaitForTerminalStateAsync(JobStorage storage, string backgroundJobId, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < WaitTimeout)
        {
            using (var connection = storage.GetConnection())
            {
                var data = connection.GetJobData(backgroundJobId);
                if (data?.State is "Succeeded" or "Failed" or "Deleted")
                {
                    return data.State;
                }
            }

            await Task.Delay(75, ct);
        }

        throw new TimeoutException($"Background job {backgroundJobId} did not reach a terminal state within {WaitTimeout}.");
    }

    private sealed class ClusterNode(ServiceProvider provider, PostgreSqlStorage storage) : IAsyncDisposable
    {
        public IServiceProvider Services => provider;

        public JobStorage Storage => storage;

        public ValueTask DisposeAsync() => provider.DisposeAsync();
    }

    private sealed class RecordingScope(IServiceProvider services) : IAsyncDisposable
    {
        private readonly AsyncServiceScope _scope = services.CreateAsyncScope();
        public IScheduledJobRunService Runs => _scope.ServiceProvider.GetRequiredService<IScheduledJobRunService>();
        public IScheduledJobPolicyRepository Policies => _scope.ServiceProvider.GetRequiredService<IScheduledJobPolicyRepository>();
        public ValueTask DisposeAsync() => _scope.DisposeAsync();
    }

    private sealed class ClusterProbeState
    {
        private int _onceExecutions;
        private int _blockingExecutions;
        private int _currentBlocking;
        private int _maxConcurrentBlocking;
        private int _failingExecutions;

        public ScheduledJobResult OnceResult { get; init; } = new(JobRunOutcome.Completed);

        public int OnceExecutions => Volatile.Read(ref _onceExecutions);

        public int BlockingExecutions => Volatile.Read(ref _blockingExecutions);

        public int MaxConcurrentBlocking => Volatile.Read(ref _maxConcurrentBlocking);

        public int FailingExecutions => Volatile.Read(ref _failingExecutions);

        public string FailureMessage { get; init; } = "sensitive failure";

        public TaskCompletionSource BlockingEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource ReleaseBlocking { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource SecondBlockingEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task RunSecondBlockingAsync(CancellationToken ct)
        {
            SecondBlockingEntered.TrySetResult();
            await ReleaseBlocking.Task.WaitAsync(ct);
        }

        public void RecordOnce() => Interlocked.Increment(ref _onceExecutions);

        public void RecordFailure() => Interlocked.Increment(ref _failingExecutions);

        public async Task RunBlockingAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref _blockingExecutions);
            var active = Interlocked.Increment(ref _currentBlocking);
            UpdateMax(active);
            try
            {
                BlockingEntered.TrySetResult();
                await ReleaseBlocking.Task.WaitAsync(ct);
            }
            finally
            {
                Interlocked.Decrement(ref _currentBlocking);
            }
        }

        private void UpdateMax(int active)
        {
            while (true)
            {
                var current = Volatile.Read(ref _maxConcurrentBlocking);
                if (active <= current || Interlocked.CompareExchange(ref _maxConcurrentBlocking, active, current) == current)
                {
                    return;
                }
            }
        }
    }

    private sealed class OnceProbeJob(ClusterProbeState state) : IScheduledJob
    {
        public static string Id => "test.cluster-once";

        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "0 3 * * *";

        public Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken)
        {
            state.RecordOnce();
            return Task.FromResult(state.OnceResult);
        }
    }

    /// <summary>El mismo trabajo como lo declaraba la versión anterior: una vez por hora.</summary>
    private sealed class PreviousOnceProbeJob : IScheduledJob
    {
        public static string Id => OnceProbeJob.Id;

        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "35 * * * *";

        public Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ScheduledJobResult(JobRunOutcome.Completed));
    }

    private sealed class BlockingProbeJob(ClusterProbeState state) : IScheduledJob
    {
        public static string Id => "test.cluster-blocking";

        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "0 4 * * *";

        public async Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken)
        {
            await state.RunBlockingAsync(cancellationToken);
            return new(JobRunOutcome.Completed);
        }
    }

    private sealed class SecondBlockingProbeJob(ClusterProbeState state) : IScheduledJob
    {
        public static string Id => "test.cluster-second-blocking";

        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "0 9 * * *";

        public async Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken)
        {
            await state.RunSecondBlockingAsync(cancellationToken);
            return new(JobRunOutcome.Completed);
        }
    }

    private sealed class FailingProbeJob(ClusterProbeState state) : IScheduledJob
    {
        public static string Id => "test.cluster-failing";

        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "0 5 * * *";

        public Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken)
        {
            state.RecordFailure();
            throw new HttpRequestException(state.FailureMessage);
        }
    }

    private sealed class ObsoleteProbeJob : IScheduledJob
    {
        public static string Id => "test.cluster-obsolete";

        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "0 6 * * *";

        public Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ScheduledJobResult(JobRunOutcome.Completed));
    }

    private sealed class NewReleaseProbeJob : IScheduledJob
    {
        public static string Id => "test.cluster-new-release";

        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "30 2 * * *";

        public Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ScheduledJobResult(JobRunOutcome.Completed));
    }

    private sealed class DuplicateIdProbeJob : IScheduledJob
    {
        public static string Id => OnceProbeJob.Id;

        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "0 7 * * *";

        public Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ScheduledJobResult(JobRunOutcome.Completed));
    }

    private sealed class MalformedIdProbeJob : IScheduledJob
    {
        public static string Id => "Invalid_Job_Id";

        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "0 8 * * *";

        public Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ScheduledJobResult(JobRunOutcome.Completed));
    }
}
