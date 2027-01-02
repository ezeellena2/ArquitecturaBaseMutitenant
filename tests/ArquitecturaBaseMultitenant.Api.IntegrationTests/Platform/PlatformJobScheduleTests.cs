using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Hangfire;
using Hangfire.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>TR-07 y TR-08: el horario guardado manda sobre el del código, y un pedido a mano corre una sola vez y con quien todavía puede.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class PlatformJobScheduleTests
{
    private const string Path = "/api/platform/scheduled-jobs";
    private const string Counters = "rate-limit.counter-cleanup";
    private const string Responses = "idempotency.cleanup";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static readonly object Weekly = new { kind = "weekly", days = new[] { 1, 4 }, timeOfDay = "03:00:00", timeZoneId = "America/Argentina/Buenos_Aires" };
    private static readonly object Daily = new { kind = "daily", timeOfDay = "03:00:00", timeZoneId = "America/Argentina/Buenos_Aires" };
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_saved_schedule_is_audited_applied_and_survives_a_copy_that_declares_another()
    {
        await using var app = await StartAsync();
        var (client, operatorId) = await OperatorAsync(app, PlatformPermissions.Jobs.Manage);
        using var _ = client;
        var before = await JobAsync(client, Counters);
        Assert.True(before.Editable);
        Assert.Equal(1, before.Policy!.Version);
        Assert.Equal([ScheduledJobMode.Automatic, ScheduledJobMode.Manual, ScheduledJobMode.Disabled], before.Policy.AllowedModes);
        Assert.Null((await JobAsync(client, "invitations.retention")).Policy);

        var preview = await client.GetFromJsonAsync<NextScheduledRunsResponse>(
            $"{Path}/{Counters}/next-runs?kind=weekly&days=1&days=4&timeOfDay=03:00:00&timeZoneId=America/Argentina/Buenos_Aires", Json, Ct);
        var saved = await ReadAsync<ScheduledJobPolicyResponse>(await PutAsync(client, Counters, "automatic", Weekly, 1));
        Assert.Equal(2, saved.Version);
        Assert.Equal(3, preview!.NextRunsUtc.Count);
        Assert.Equal(preview.NextRunsUtc[0], saved.NextRunAtUtc);
        await AssertProblemAsync(await PutAsync(client, Counters, "automatic", Daily, 1), HttpStatusCode.Conflict, "General.ConcurrencyConflict");

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var change = await db.SecurityEvents.AsNoTracking().SingleAsync(item => item.Type == SecurityEventType.ScheduledJobChanged, Ct);
        Assert.Equal((operatorId, "Evitar el cierre diario"), (change.ActorId, change.Reason));
        Assert.Contains("America/Argentina/Buenos_Aires", change.Changes, StringComparison.Ordinal);
        Assert.Equal(1, await MessagesAsync(app));
        Assert.Empty(await db.Set<ScheduledJobRun>().Where(run => run.JobId == Counters).ToListAsync(Ct));

        // Aplicar y volver a arrancar dejan el guardado, no el del código.
        await ApplyAsync(app, null);
        await app.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        using var storage = app.Services.GetRequiredService<JobStorage>().GetConnection();
        var recurring = storage.GetRecurringJobs().ToDictionary(job => job.Id, StringComparer.Ordinal);
        Assert.Equal(("0 3 * * 1,4", "America/Argentina/Buenos_Aires"), (recurring[Counters].Cron, recurring[Counters].TimeZoneId));
        Assert.Equal(saved.NextRunAtUtc, recurring[Counters].NextExecution);
        Assert.Equal(("35 3 * * *", "UTC"), (recurring[Responses].Cron, recurring[Responses].TimeZoneId));
        var after = await JobAsync(client, Counters);
        Assert.Equal(JobScheduleKind.Weekly, after.Schedule.Kind);
        Assert.Equal([1, 4], after.Schedule.Days);
        Assert.Equal(saved.NextRunAtUtc, after.NextRunAtUtc);

        // Lo que dispare otra versión a otra hora queda omitido.
        await DispatchAsync(app, Counters);
        var skipped = Assert.Single((await HistoryAsync(client, Counters)).Items);
        Assert.Equal((WorkState.Skipped, JobRunReason.NotDue), (skipped.Outcome, skipped.Reason));
    }

    [Fact]
    public async Task Protected_jobs_modes_and_pauses_are_rejected_without_a_trace()
    {
        await using var app = await StartAsync();
        var (client, _) = await OperatorAsync(app, PlatformPermissions.Jobs.Manage, PlatformPermissions.Jobs.Run);
        using var __ = client;
        var now = app.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        foreach (var job in (await client.GetFromJsonAsync<ScheduledJobsResponse>(Path, Json, Ct))!.Jobs.Where(job => !job.Editable))
        {
            await AssertProblemAsync(await PutAsync(client, job.Id, "automatic", Daily, 1), HttpStatusCode.UnprocessableEntity, "Platform.ScheduledJob.NotConfigurable");
            await AssertProblemAsync(await RunAsync(client, job.Id, 1), HttpStatusCode.UnprocessableEntity, "Platform.ScheduledJob.NotConfigurable");
        }
        await AssertProblemAsync(await PutAsync(client, "unknown.job", "automatic", Daily, 1), HttpStatusCode.NotFound, "Platform.ScheduledJob.NotFound");
        await AssertProblemAsync(await PutAsync(client, Responses, "disabled", Daily, 1), HttpStatusCode.BadRequest, "Validation.Failed");
        await AssertProblemAsync(await PutAsync(client, Responses, "paused", Daily, 1), HttpStatusCode.BadRequest, "Validation.Failed");
        await AssertProblemAsync(await PutAsync(client, Responses, "paused", Daily, 1, now.AddDays(8)), HttpStatusCode.BadRequest, "Validation.Failed");
        await AssertProblemAsync(await PutAsync(client, Counters, "automatic", new { kind = "weekly", days = Array.Empty<int>(), timeOfDay = "03:00:00", timeZoneId = "UTC" }, 1),
            HttpStatusCode.BadRequest, "Validation.Failed");
        await AssertProblemAsync(await PutAsync(client, Counters, "automatic", new { kind = "daily", timeOfDay = "03:00:30", timeZoneId = "UTC" }, 1),
            HttpStatusCode.BadRequest, "Validation.Failed");
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<ScheduledJobPolicy>().AnyAsync(Ct));
        Assert.False(await db.SecurityEvents.AnyAsync(item => item.Type == SecurityEventType.ScheduledJobChanged
            || item.Type == SecurityEventType.ScheduledJobRunRequested, Ct));

        // En pausa no corre, ni solo ni a pedido, y se ve cuándo vuelve.
        var paused = await ReadAsync<ScheduledJobPolicyResponse>(await PutAsync(client, Responses, "paused", Daily, 1, now.AddDays(3)));
        Assert.True(paused.NextRunAtUtc >= now.AddDays(3));
        await AssertProblemAsync(await RunAsync(client, Responses, 2), HttpStatusCode.Conflict, "Platform.ScheduledJob.TurnedOff");
        await DispatchAsync(app, Responses);
        Assert.Equal(JobRunReason.Paused, Assert.Single((await HistoryAsync(client, Responses)).Items).Reason);
    }

    [Fact]
    public async Task Two_requests_before_it_starts_are_one_run_with_two_events_and_a_repeated_turn_does_nothing()
    {
        await using var app = await StartAsync();
        var (client, _) = await OperatorAsync(app, PlatformPermissions.Jobs.Run, PlatformPermissions.Jobs.Manage);
        using var __ = client;
        // A pedido: no hay un turno que lo haga correr por su cuenta.
        await ReadAsync<ScheduledJobPolicyResponse>(await PutAsync(client, Counters, "manual", Daily, 1));
        var first = await ReadAsync<ScheduledJobRunAcceptedResponse>(await RunAsync(client, Counters, 2), HttpStatusCode.Accepted);
        var second = await ReadAsync<ScheduledJobRunAcceptedResponse>(await RunAsync(client, Counters, 2), HttpStatusCode.Accepted);
        Assert.Equal(first.Number, second.Number);
        Assert.Equal(WorkState.Requested, (await JobAsync(client, Counters)).State);

        await ApplyAsync(app, first.Number);
        await DispatchAsync(app, Counters);
        await DispatchAsync(app, Counters);
        var history = (await HistoryAsync(client, Counters)).Items;
        var ran = Assert.Single(history, run => run.Number == first.Number);
        Assert.Equal((WorkState.Completed, JobRunOrigin.Manual), (ran.Outcome, ran.Origin));
        Assert.Equal(JobRunReason.NotDue, Assert.Single(history, run => run.Number != first.Number).Reason);
        var job = await JobAsync(client, Counters);
        Assert.False(job.NeedsAttention);
        Assert.Null(job.NextRunAtUtc);
        await using var scope = app.Services.CreateAsyncScope();
        Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SecurityEvents
            .CountAsync(item => item.Type == SecurityEventType.ScheduledJobRunRequested, Ct));
    }

    [Theory]
    [InlineData(JobRunReason.RequesterNotAllowed)]
    [InlineData(JobRunReason.RequestExpired)]
    [InlineData(JobRunReason.TurnedOff)]
    public async Task A_request_is_checked_again_when_it_starts(JobRunReason reason)
    {
        await using var app = await StartAsync();
        var (client, operatorId) = await OperatorAsync(app, PlatformPermissions.Jobs.Run, PlatformPermissions.Jobs.Manage);
        using var _ = client;
        await ReadAsync<ScheduledJobPolicyResponse>(await PutAsync(client, Counters, "manual", Daily, 1));
        var number = (await ReadAsync<ScheduledJobRunAcceptedResponse>(await RunAsync(client, Counters, 2), HttpStatusCode.Accepted)).Number;
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        switch (reason)
        {
            case JobRunReason.RequesterNotAllowed:
                await PlatformOperators.GrantAsync(app.Services, operatorId, [PlatformPermissions.Jobs.Read], Ct);
                break;
            case JobRunReason.RequestExpired:
                await db.Set<ScheduledJobRun>().Where(run => run.Number == number)
                    .ExecuteUpdateAsync(set => set.SetProperty(run => run.RequestedAtUtc, run => run.RequestedAtUtc!.Value.AddMinutes(-11)), Ct);
                Assert.Equal(WorkState.Late, (await JobAsync(client, Counters)).State);
                break;
            default:
                await ReadAsync<ScheduledJobPolicyResponse>(await PutAsync(client, Counters, "disabled", Daily, 2));
                break;
        }

        await DispatchAsync(app, Counters);
        var run = await db.Set<ScheduledJobRun>().AsNoTracking().SingleAsync(row => row.JobId == Counters, Ct);
        Assert.Equal((number, JobRunOutcome.Skipped, (JobRunReason?)reason, (DateTime?)null), (run.Number, run.Outcome, run.Reason, run.StartedAtUtc));
    }

    [Fact]
    public async Task Each_write_needs_its_own_permission_and_a_recent_second_factor()
    {
        await using var app = await StartAsync();
        var (manager, _) = await OperatorAsync(app, PlatformPermissions.Jobs.Manage);
        var (runner, _) = await OperatorAsync(app, PlatformPermissions.Jobs.Run);
        using var _m = manager;
        using var _r = runner;
        Assert.Equal(HttpStatusCode.Forbidden, (await RunAsync(manager, Counters, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(runner, Counters, "manual", Daily, 1)).StatusCode);
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<PlatformSession>()
            .ExecuteUpdateAsync(set => set.SetProperty(session => session.RecentProofUntilUtc, DateTime.UnixEpoch), Ct);
        await AssertProblemAsync(await PutAsync(manager, Counters, "manual", Daily, 1), HttpStatusCode.Forbidden, "Auth.Platform.ReauthenticationRequired");
        await AssertProblemAsync(await RunAsync(runner, Counters, 1), HttpStatusCode.Forbidden, "Auth.Platform.ReauthenticationRequired");
    }

    [Fact]
    public async Task A_missing_hour_moves_to_the_first_valid_one_and_a_repeated_hour_runs_once()
    {
        await using var app = await StartAsync();
        await using var scope = app.Services.CreateAsyncScope();
        var scheduler = scope.ServiceProvider.GetRequiredService<IScheduledJobScheduler>();
        static DateTime Utc(int month, int day, int hour, int minute = 0) => new(2027, month, day, hour, minute, 0, DateTimeKind.Utc);
        Assert.Equal([Utc(3, 14, 7), Utc(3, 15, 6, 30)],
            scheduler.Next(new([], new TimeOnly(2, 30), "America/New_York"), Utc(3, 14, 0, 0).AddHours(5), 2));
        Assert.Equal([Utc(11, 7, 5, 30), Utc(11, 8, 6, 30)],
            scheduler.Next(new([], new TimeOnly(1, 30), "America/New_York"), Utc(11, 7, 0), 2));
    }

    private static async Task<ApiFactory> StartAsync()
    {
        // La cola entrega como siempre, pero no aplica los horarios: cada prueba lo hace cuando le toca, sin una carrera con la copia.
        var app = new ApiFactory
        {
            BackgroundJobs = false,
            ReplaceServices = services => services.Replace(ServiceDescriptor.Scoped<IQueuedMessageConsumer<ApplyScheduledJobs>, HeldConsumer>()),
        };
        await app.InitializeAsync();
        await app.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        return app;
    }

    private static async Task ApplyAsync(ApiFactory app, long? number)
    {
        await using var scope = app.Services.CreateAsyncScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<IPlatformJobScheduleService>().ConsumeAsync(new ApplyScheduledJobs(number), Ct)).IsSuccess);
    }

    private static async Task DispatchAsync(ApiFactory app, string id)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ScheduledJobDispatcher>().RunAsync(id, Ct);
    }

    private static async Task<long> MessagesAsync(ApiFactory app)
    {
        await using var connection = new NpgsqlConnection(app.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM dispatch.dispatch_events WHERE contract='platform.apply-scheduled-jobs'", connection);
        return Assert.IsType<long>(await count.ExecuteScalarAsync(Ct));
    }

    private static async Task<(HttpClient Client, Guid UserId)> OperatorAsync(ApiFactory app, params string[] permissions)
    {
        var client = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(app, client, Ct);
        await PlatformOperators.GrantAsync(app.Services, account.UserId, permissions, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return (client, account.UserId);
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, string id, string mode, object schedule, int version, DateTime? until = null) =>
        client.PutAsJsonAsync($"{Path}/{id}", new { mode, schedule, version, pausedUntilUtc = until, reason = "Evitar el cierre diario" }, Ct);

    private static Task<HttpResponseMessage> RunAsync(HttpClient client, string id, int version)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{Path}/{id}/runs")
        {
            Content = JsonContent.Create(new { version, reason = "Revisar la limpieza pendiente", confirmed = true }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return client.SendAsync(request, Ct);
    }

    private static async Task<ScheduledJobResponse> JobAsync(HttpClient client, string id) =>
        Assert.Single((await client.GetFromJsonAsync<ScheduledJobsResponse>(Path, Json, Ct))!.Jobs, job => job.Id == id);

    private static async Task<CursorResult<ScheduledJobRunResponse>> HistoryAsync(HttpClient client, string id) =>
        (await client.GetFromJsonAsync<CursorResult<ScheduledJobRunResponse>>($"{Path}/runs?jobId={id}", Json, Ct))!;

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        Assert.True(response.StatusCode == status, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == status && body.Contains($"\"{code}\"", StringComparison.Ordinal), $"{(int)response.StatusCode}: {body}");
    }

    private sealed class HeldConsumer : IQueuedMessageConsumer<ApplyScheduledJobs>
    {
        public Task<Result> ConsumeAsync(ApplyScheduledJobs message, CancellationToken ct) => Task.FromResult(Result.Success());
    }
}
