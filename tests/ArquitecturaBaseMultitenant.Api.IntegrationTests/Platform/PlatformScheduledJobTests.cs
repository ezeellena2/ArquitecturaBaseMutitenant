using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Hangfire;
using Hangfire.Common;
using Hangfire.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>Consulta el horario, el bloqueo y las corridas reales desde las tres rutas de Plataforma.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class PlatformScheduledJobTests(ApiFactory factory)
{
    private const string Path = "/api/platform/scheduled-jobs";
    private const string Cleanup = "rate-limit.counter-cleanup";
    private const string Files = "files.safety-net";
    private const string Templates = "whatsapp.template-sync";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Partial_runs_and_results_are_public_in_both_languages_without_disclosing_uncapped_counts()
    {
        await using var host = new ApiFactory { BackgroundJobs = false };
        await host.InitializeAsync();
        using var client = await OperatorAsync(host);
        await host.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        await RecordAsync(host, Cleanup, new(JobRunOutcome.Partial, JobRunReason.ScopesFailed, FailedScopes: 2, Affected: 1));
        var number = await RecordAsync(host, Cleanup, new(JobRunOutcome.Partial, JobRunReason.ScopesFailed, FailedScopes: 1, Affected: 1240));
        var list = await client.GetFromJsonAsync<JsonElement>(Path, Ct);
        var row = Assert.Single(list.GetProperty("jobs").EnumerateArray(), job => job.GetProperty("id").GetString() == Cleanup);
        var detail = await client.GetFromJsonAsync<JsonElement>($"{Path}/{Cleanup}", Ct);
        foreach (var item in new[] { row, detail })
        {
            Assert.Equal(0, item.GetProperty("failuresLast30Days").GetInt32());
            Assert.Equal(2, item.GetProperty("partialLast30Days").GetInt32());
            Assert.Equal("Falló en 1 organización. En las demás borró más de 1.000 contadores.",
                item.GetProperty("lastRun").GetProperty("resultText").GetString());
        }
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US");
        var history = await client.GetFromJsonAsync<JsonElement>($"{Path}/runs?jobId={Cleanup}&number={number}", Ct);
        Assert.Equal("Failed in 1 organization. Deleted more than 1,000 counters in the others.",
            Assert.Single(history.GetProperty("items").EnumerateArray()).GetProperty("resultText").GetString());
    }

    [Fact]
    public async Task A_missing_schedule_and_a_missed_start_explain_why_the_last_success_is_not_enough()
    {
        await using var host = new ApiFactory { BackgroundJobs = false };
        await host.InitializeAsync();
        using var client = await OperatorAsync(host);
        var number = await RecordAsync(host, Files, new(JobRunOutcome.Completed, Affected: 0));
        var unscheduled = await JobAsync(client, Files);
        Assert.True(unscheduled.NeedsAttention);
        Assert.Equal(WorkState.Late, unscheduled.State);
        Assert.Equal("El trabajo no tiene un próximo turno.", unscheduled.ReasonText);
        await host.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        var missedUtc = (await ListAsync(client)).ObservedAtUtc.Date.AddDays(-1).AddMinutes(220);
        using var connection = host.Services.GetRequiredService<JobStorage>().GetConnection();
        using (var transaction = connection.CreateWriteTransaction())
        {
            transaction.SetRangeInHash($"recurring-job:{Files}",
                [new KeyValuePair<string, string>("NextExecution", JobHelper.SerializeDateTime(missedUtc))]);
            transaction.Commit();
        }
        var detail = await client.GetFromJsonAsync<JsonElement>($"{Path}/{Files}", Ct);
        Assert.Equal("Tenía que correr a las 00:40 y no corrió.", detail.GetProperty("reasonText").GetString());
        Assert.Equal(detail.GetProperty("reasonText").GetString(), (await JobAsync(client, Files)).ReasonText);
        var previous = detail.GetProperty("lastRun");
        Assert.Equal(number, previous.GetProperty("number").GetInt64());
        Assert.Equal("No encontró nada para borrar.", previous.GetProperty("resultText").GetString());
    }

    [Fact]
    public async Task Handovers_count_accounts_and_a_retained_record_is_not_a_failure_or_a_timeout()
    {
        using var client = await OperatorAsync(factory);
        var disabled = await RecordAsync(factory, Templates, new(JobRunOutcome.Skipped, JobRunReason.ProcessingDisabled, Affected: 0));
        var keys = await RecordAsync(factory, Templates, new(JobRunOutcome.Skipped, JobRunReason.KeyRingMismatch, Affected: 3));
        var failed = await RecordAsync(factory, Templates, new(JobRunOutcome.Partial, JobRunReason.HandOverFailed, FailedScopes: 1, Affected: 2));
        var retained = await RecordAsync(factory, "assistant.retention", new(JobRunOutcome.Partial, HasPendingWork: true, Affected: 0));
        Assert.Contains("No había cuentas para pasar a la cola.", await ResultTextAsync(disabled), StringComparison.Ordinal);
        Assert.Contains("Pasó 3 cuentas a la cola.", await ResultTextAsync(keys), StringComparison.Ordinal);
        Assert.Equal("No pudo pasar 1 cuenta a la cola. Pasó 2 cuentas a la cola.", await ResultTextAsync(failed));
        Assert.Contains("Todavía no se podían borrar algunos registros.", await ResultTextAsync(retained), StringComparison.Ordinal);

        async Task<string?> ResultTextAsync(long number)
        {
            var page = await client.GetFromJsonAsync<JsonElement>($"{Path}/runs?number={number}", Ct);
            return Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("resultText").GetString();
        }
    }

    [Fact]
    public async Task Every_installed_job_distinguishes_a_zero_from_an_unmeasured_result_in_both_languages()
    {
        await using var host = new ApiFactory { BackgroundJobs = false };
        await host.InitializeAsync();
        using var client = await OperatorAsync(host);
        var ids = (await ListAsync(client)).Jobs.Select(job => job.Id).ToArray();
        Assert.NotEmpty(ids);
        foreach (var count in new long?[] { null, 0, 1, 1000 })
        {
            foreach (var id in ids) await RecordAsync(host, id, new(JobRunOutcome.Completed, Affected: count));
            foreach (var culture in new[] { "es-AR", "en-US" })
            {
                client.DefaultRequestHeaders.AcceptLanguage.Clear();
                client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(culture);
                var page = await client.GetFromJsonAsync<JsonElement>(Path, Ct);
                foreach (var job in page.GetProperty("jobs").EnumerateArray())
                {
                    var run = job.GetProperty("lastRun");
                    var text = run.GetProperty("resultText").GetString();
                    if (count is null) Assert.Null(text);
                    else if (count == 0)
                    {
                        Assert.False(string.IsNullOrWhiteSpace(text));
                        Assert.DoesNotContain("0", text, StringComparison.Ordinal);
                    }
                    else
                    {
                        var value = count == 1 ? "1" : culture == "es-AR" ? "1.000" : "1,000";
                        Assert.Contains($"{value} {run.GetProperty("unit").GetString()}", text, StringComparison.Ordinal);
                        Assert.DoesNotContain("more than", text, StringComparison.Ordinal);
                        Assert.DoesNotContain("más de", text, StringComparison.Ordinal);
                    }
                }
            }
        }
    }

    [Fact]
    public async Task The_list_orders_failures_before_partial_runs_and_exposes_only_safe_counts()
    {
        using var client = await OperatorAsync(factory);
        await factory.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        await RecordAsync(factory, Cleanup, new(JobRunOutcome.Completed, Affected: 1));
        var number = await RecordAsync(factory, Cleanup, new(JobRunOutcome.Partial, JobRunReason.ScopesFailed,
            FailedScopes: 1, HasPendingWork: true, Affected: 1240));
        var failed = await RecordAsync(factory, Files, new(JobRunOutcome.Failed, JobRunReason.ExecutionFailed));
        await RecordAsync(factory, Files, new(JobRunOutcome.Skipped, JobRunReason.AlreadyRunning));

        var list = await ListAsync(client);
        Assert.True(list.Attention >= 2);
        Assert.Equal(20, list.FirstPriority);
        var jobs = list.Jobs.Where(job => job.Id is Files or Cleanup).ToArray();
        Assert.Equal(Files, jobs[0].Id);
        Assert.Equal(failed, jobs[0].LastRun!.Number);
        Assert.Equal(1, jobs[0].FailuresLast30Days);
        var partial = jobs[1];
        Assert.Equal(WorkState.Partial, partial.State);
        Assert.True(partial.NeedsAttention);
        Assert.NotNull(partial.LastCompletedAtUtc);
        Assert.Equal(number, partial.LastRun!.Number);
        Assert.True(partial.LastRun.HasPendingWork);
        Assert.Equal(1, partial.LastRun.FailedScopes);
        Assert.Equal(1000L, partial.LastRun.Affected);
        Assert.True(partial.LastRun.LimitReached);
        Assert.False(partial.LastRun.FailedScopesLimitReached);
        Assert.NotEmpty(partial.LastRun.Unit!);
        Assert.NotEmpty(partial.LastRun.ReasonText!);
        Assert.NotEmpty(partial.NextStep);
        Assert.True(partial.Editable);
        Assert.False(jobs[0].Editable);

        var detail = await client.GetFromJsonAsync<ScheduledJobDetailResponse>($"{Path}/{Cleanup}", Json, Ct);
        Assert.Equal(partial.LastRun, detail!.LastRun);
        Assert.Equal(partial.Function, detail.Function);
        Assert.Equal(partial.Purpose, detail.Purpose);
        var history = await HistoryAsync(client, $"jobId={Cleanup}&number={number}&attention=true");
        Assert.Equal(number, Assert.Single(history.Items).Number);
        Assert.Empty((await HistoryAsync(client, $"jobId={Files}&number={number}")).Items);

        var next = await RecordAsync(factory, Cleanup, new(JobRunOutcome.Partial, JobRunReason.ScopesFailed,
            FailedScopes: 1001, Affected: 0));
        var item = Assert.Single((await HistoryAsync(client, $"jobId={Cleanup}&number={next}")).Items);
        Assert.Equal(0L, item.Affected);
        Assert.False(item.LimitReached);
        Assert.Equal(1000, item.FailedScopes);
        Assert.True(item.FailedScopesLimitReached);
    }

    [Fact]
    public async Task A_skip_only_requires_attention_when_the_keys_differ_and_the_reason_comes_from_the_module()
    {
        using var client = await OperatorAsync(factory);
        await factory.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        await RecordAsync(factory, Templates, new(JobRunOutcome.Completed));
        await RecordAsync(factory, Templates, new(JobRunOutcome.Skipped, JobRunReason.ProcessingDisabled, Affected: 0));
        var disabled = await JobAsync(client, Templates);
        Assert.Equal(WorkState.Skipped, disabled.State);
        Assert.False(disabled.NeedsAttention);
        Assert.Equal(0L, disabled.LastRun!.Affected);
        Assert.Contains("WhatsApp", disabled.LastRun.ReasonText, StringComparison.Ordinal);

        var mismatch = await RecordAsync(factory, Templates, new(JobRunOutcome.Skipped, JobRunReason.KeyRingMismatch, Affected: 1));
        var skipped = await JobAsync(client, Templates);
        Assert.True(skipped.NeedsAttention);
        Assert.NotEmpty(skipped.LastRun!.ReasonText!);
        Assert.NotEqual(disabled.LastRun.Unit, skipped.LastRun.Unit);
        var attention = await HistoryAsync(client, $"jobId={Templates}&attention=true");
        Assert.Contains(attention.Items, run => run.Number == mismatch);
        Assert.DoesNotContain(attention.Items, run => run.Reason == JobRunReason.ProcessingDisabled);
    }

    [Fact]
    public async Task Releasing_the_other_connection_changes_an_open_run_to_interrupted_before_the_next_start()
    {
        const string id = "identity.retention";
        using var client = await OperatorAsync(factory);
        await factory.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        await using var lease = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(factory.RuntimeConnectionString)
        {
            Pooling = false
        }.ConnectionString);
        await lease.OpenAsync(Ct);
        await using var take = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtextextended(@key, 0))", lease);
        take.Parameters.AddWithValue("key", "scheduled-job:" + id);
        Assert.True(await take.ExecuteScalarAsync(Ct) is true);
        var running = await RecordAsync(factory, id, null);
        var locks = Assert.IsType<ScheduledJobStorage>(factory.Services.GetRequiredService<JobStorage>()).Locks;
        using var overlap = locks.TryAcquire(id, recordOverlap: true);
        Assert.Null(overlap);
        var open = await JobAsync(client, id);
        Assert.Equal(WorkState.Running, open.State);
        Assert.Equal(running, open.LastRun!.Number);
        Assert.False(open.NeedsAttention);
        Assert.Empty((await HistoryAsync(client, $"jobId={id}&number={running}&attention=true")).Items);

        await lease.CloseAsync();
        var interrupted = await JobAsync(client, id);
        Assert.Equal(WorkState.Failed, interrupted.State);
        Assert.Equal(JobRunReason.Interrupted, interrupted.LastRun!.Reason);
        Assert.Equal("La ejecución empezó, pero no se registró cómo terminó.", interrupted.LastRun.ReasonText);
        var history = await HistoryAsync(client, $"jobId={id}&number={running}&attention=true");
        Assert.Equal(JobRunReason.Interrupted, Assert.Single(history.Items).Reason);
        var next = await RecordAsync(factory, id, new(JobRunOutcome.Completed));
        Assert.Equal(next, (await JobAsync(client, id)).LastRun!.Number);
        Assert.NotEqual(running, next);
    }

    [Fact]
    public async Task The_calendar_agrees_with_Hangfire_and_an_unstarted_queue_entry_is_late_even_with_a_future_next_time()
    {
        // El reloj de Hangfire y la cola de prueba quedan en una base aparte.
        await using var isolated = new ApiFactory { BackgroundJobs = false };
        await isolated.InitializeAsync();
        using var client = await OperatorAsync(isolated);
        await isolated.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        using var connection = isolated.Services.GetRequiredService<JobStorage>().GetConnection();
        var recurring = connection.GetRecurringJobs();
        var list = await ListAsync(client);
        Assert.NotEmpty(list.Jobs);
        Assert.Null(list.FirstPriority);
        foreach (var job in list.Jobs)
        {
            var registered = Assert.Single(recurring, row => row.Id == job.Id);
            Assert.NotNull(registered.NextExecution);
            Assert.Equal(registered.NextExecution, job.NextRunAtUtc);
            Assert.Equal(registered.TimeZoneId, job.Schedule.TimeZoneId);
            if (job.Id == Cleanup) Assert.Equal(new TimeOnly(3, 0), job.Schedule.TimeOfDay);
            Assert.Equal(WorkState.NoData, job.State);
        }

        // Una versión anterior dejó una fecha, pero no existe una corrida para mostrar en el historial.
        var previousUtc = list.ObservedAtUtc.Date.AddHours(-2);
        using (var transaction = connection.CreateWriteTransaction())
        {
            transaction.SetRangeInHash($"recurring-job:{Files}",
            [
                new KeyValuePair<string, string>("LastExecution", JobHelper.SerializeDateTime(previousUtc))
            ]);
            transaction.SetRangeInHash("recurring-job:identity.retention",
            [
                new KeyValuePair<string, string>("NextExecution", JobHelper.SerializeDateTime(list.ObservedAtUtc.AddMinutes(-11)))
            ]);
            transaction.Commit();
        }
        var legacy = await JobAsync(client, Files);
        Assert.Equal(WorkState.NoData, legacy.State);
        Assert.Null(legacy.LastRun);
        var detail = await client.GetFromJsonAsync<JsonElement>($"{Path}/{Files}", Ct);
        Assert.Equal(previousUtc, detail.GetProperty("lastExecutionAtUtc").GetDateTime());
        await AssertPreviousDateInAssistantAsync(isolated, previousUtc);
        Assert.Empty((await HistoryAsync(client, $"jobId={Files}")).Items);
        Assert.Equal(WorkState.Late, (await JobAsync(client, "identity.retention")).State);

        var failed = await RecordAsync(isolated, Files, new(JobRunOutcome.Failed, JobRunReason.ExecutionFailed));
        var locks = Assert.IsType<ScheduledJobStorage>(isolated.Services.GetRequiredService<JobStorage>()).Locks;
        using (var active = locks.TryAcquire(Files))
        {
            Assert.NotNull(active);
            using var omitted = locks.TryAcquire(Files, recordOverlap: true);
            Assert.Null(omitted);
        }
        var overlap = (await HistoryAsync(client, $"jobId={Files}")).Items[0];
        Assert.Equal(JobRunReason.AlreadyRunning, overlap.Reason);
        using (var transaction = connection.CreateWriteTransaction())
        {
            transaction.SetRangeInHash($"recurring-job:{Files}",
            [
                new KeyValuePair<string, string>("LastExecution", JobHelper.SerializeDateTime(overlap.StartedAtUtc!.Value))
            ]);
            transaction.Commit();
        }
        Assert.Equal(failed, (await JobAsync(client, Files)).LastRun!.Number);

        var manager = (IRecurringJobManagerV2)isolated.Services.GetRequiredService<IRecurringJobManager>();
        var enqueued = manager.TriggerJob(Cleanup);
        await using var db = new NpgsqlConnection(isolated.RuntimeConnectionString);
        await db.OpenAsync(Ct);
        await using var delay = new NpgsqlCommand("""
            UPDATE hangfire.job SET createdat = now() - interval '11 minutes' WHERE id = @id::bigint
            """, db);
        delay.Parameters.AddWithValue("id", enqueued!);
        Assert.Equal(1, await delay.ExecuteNonQueryAsync(Ct));
        var delayed = await JobAsync(client, Cleanup);
        Assert.Equal(WorkState.Late, delayed.State);
        Assert.True(delayed.NeedsAttention);
        Assert.True(delayed.NextRunAtUtc > list.ObservedAtUtc);
        Assert.Contains("Tenía que correr a las", delayed.ReasonText, StringComparison.Ordinal);
        Assert.Null(delayed.LastRun);
    }

    [Fact]
    public async Task A_replica_running_without_history_can_return_after_the_upgrade_without_erasing_any_run()
    {
        await using var current = new ApiFactory { BackgroundJobs = false };
        await current.InitializeAsync();
        await using var previous = current.WithWebHostBuilder(_ => { });
        using var client = await OperatorAsync(current);
        await current.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);

        await RunWithoutHistoryAsync();
        Assert.Equal(WorkState.NoData, (await JobAsync(client, Cleanup)).State);
        Assert.Empty((await HistoryAsync(client, $"jobId={Cleanup}")).Items);

        var first = await RunWithHistoryAsync();
        var second = await RunWithHistoryAsync();
        Assert.True(first < second);
        await RunWithoutHistoryAsync();
        var rolledBack = await JobAsync(client, Cleanup);
        Assert.Equal(WorkState.NoData, rolledBack.State);
        Assert.Null(rolledBack.LastRun);
        Assert.NotNull(rolledBack.LastCompletedAtUtc);
        var third = await RunWithHistoryAsync();
        var history = await HistoryAsync(client, $"jobId={Cleanup}");
        Assert.Equal(new[] { third, second, first }, history.Items.Select(row => row.Number));
        Assert.All(history.Items, row => Assert.Equal(WorkState.Completed, row.Outcome));

        async Task<long> RunWithHistoryAsync()
        {
            await ScheduledJobHistory.PassADayAsync(current.Services, Cleanup, Ct);
            await using var scope = current.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ScheduledJobDispatcher>().RunAsync(Cleanup, Ct);
            var row = await JobAsync(client, Cleanup);
            Assert.Equal(WorkState.Completed, row.State);
            return row.LastRun!.Number;
        }

        async Task RunWithoutHistoryAsync()
        {
            // Como en la versión anterior, Hangfire deja su fecha y el dispatcher invoca directamente el trabajo.
            await using var scope = previous.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var connection = services.GetRequiredService<JobStorage>().GetConnection();
            using var transaction = connection.CreateWriteTransaction();
            var instant = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            transaction.SetRangeInHash($"recurring-job:{Cleanup}",
                [new KeyValuePair<string, string>("LastExecution", JobHelper.SerializeDateTime(instant))]);
            transaction.Commit();
            await services.GetRequiredService<RateLimitCounterCleanupJob>().RunAsync(Ct);
        }
    }

    [Fact]
    public async Task History_uses_ten_row_pages_and_does_not_expose_a_job_from_another_installation()
    {
        using var client = await OperatorAsync(factory);
        const string id = "idempotency.cleanup";
        const string unknown = "absent.retention";
        var expected = new List<long>();
        for (var row = 0; row < 11; row++)
            expected.Add(await RecordAsync(factory, id, new(JobRunOutcome.Completed)));
        var hidden = await RecordAsync(factory, unknown, new(JobRunOutcome.Completed));
        Assert.DoesNotContain((await ListAsync(client)).Jobs, job => job.Id == unknown);
        Assert.Empty((await HistoryAsync(client, $"number={hidden}")).Items);

        var first = await HistoryAsync(client, $"jobId={id}");
        Assert.True(first.HasMore);
        Assert.NotEmpty(first.NextCursor!);
        Assert.Equal(expected.AsEnumerable().Reverse().Take(10), first.Items.Select(run => run.Number));
        var next = await HistoryAsync(client, $"jobId={id}&cursor={first.NextCursor}");
        Assert.Equal(expected[0], next.Items[0].Number);

        foreach (var suffix in new[] { $"/{unknown}", $"/runs?jobId={unknown}" })
        {
            using var response = await client.GetAsync(Path + suffix, Ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Contains(ScheduledJobErrors.NotFoundCode, await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }
        foreach (var query in new[] { "number=0", "number=-1", "cursor=bad" })
        {
            using var response = await client.GetAsync($"{Path}/runs?{query}", Ct);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("Validation.Failed", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("consumer")]
    [InlineData("business")]
    public async Task Neither_a_person_nor_an_owner_can_read_any_panel_route(string access)
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        Guid? tenant = access == "business"
            ? await OrganizationJourney.StageAsync(factory, account, "Paneles " + Guid.NewGuid().ToString("N"), Ct) : null;
        await AccountJourney.AuthorizeAsync(client, access, Ct, tenant);
        await AssertPanelForbiddenAsync(client);
    }

    [Fact]
    public async Task Removing_the_permission_blocks_all_five_reads_with_the_same_token()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, [PlatformPermissions.Jobs.Read], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        Assert.NotEmpty((await ListAsync(client)).Jobs);

        await PlatformOperators.GrantAsync(factory.Services, account.UserId, [PlatformPermissions.Accounts.Read], Ct);
        await AssertPanelForbiddenAsync(client);
    }

    private static async Task AssertPanelForbiddenAsync(HttpClient client)
    {
        foreach (var url in new[] { Path, $"{Path}/{Cleanup}", Path + "/runs",
            "/api/platform/stuck-work", "/api/platform/stuck-work/technical" })
        {
            using var denied = await client.GetAsync(url, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }
    }

    private static async Task<HttpClient> OperatorAsync(ApiFactory host)
    {
        var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.Jobs.Read], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return client;
    }

    private static async Task<ScheduledJobsResponse> ListAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<ScheduledJobsResponse>(Path, Json, Ct))!;

    private static async Task<ScheduledJobResponse> JobAsync(HttpClient client, string id) =>
        Assert.Single((await ListAsync(client)).Jobs, job => job.Id == id);

    private static async Task<CursorResult<ScheduledJobRunResponse>> HistoryAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<CursorResult<ScheduledJobRunResponse>>($"{Path}/runs?{query}", Json, Ct))!;

    private static async Task AssertPreviousDateInAssistantAsync(ApiFactory host, DateTime previousUtc)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var source = scope.ServiceProvider.GetServices<IReadCapabilitySource>().Single(s =>
            s.Capabilities.Any(read => read.Key == "platform_jobs"));
        foreach (var key in new[] { "platform_jobs", "platform_job" })
        {
            var read = source.Capabilities.Single(r => r.Key == key);
            var args = key == "platform_job" ? JsonSerializer.SerializeToElement(new { jobId = Files })
                : JsonSerializer.SerializeToElement(new { });
            var result = await source.ExecuteAsync(read, new CapabilityArguments(args), Ct);
            var data = JsonSerializer.SerializeToElement(result.Value.AssistantProjection!.Data, Json);
            var row = key == "platform_job" ? data : data.GetProperty("items").EnumerateArray()
                .Single(job => job.GetProperty("jobId").GetString() == Files);
            Assert.Equal(previousUtc, row.GetProperty("lastExecutionAtUtc").GetDateTime());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("lastRun").ValueKind);
        }
    }

    private static async Task<long> RecordAsync(ApiFactory host, string id, ScheduledJobResult? result)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var runs = scope.ServiceProvider.GetRequiredService<IScheduledJobRunService>();
        await ScheduledJobHistory.PassADayAsync(host.Services, id, Ct);
        var start = await runs.StartAsync(id, Ct);
        Assert.True(start.IsSuccess);
        if (result is not null)
            Assert.True((await runs.FinishAsync(start.Value.Number, result, Ct)).IsSuccess);
        return start.Value.Number;
    }
}
