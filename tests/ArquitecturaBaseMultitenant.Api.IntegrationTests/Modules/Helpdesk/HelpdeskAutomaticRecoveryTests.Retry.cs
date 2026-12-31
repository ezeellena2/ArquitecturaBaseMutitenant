using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

public sealed partial class HelpdeskAutomaticRecoveryTests
{
    [Fact]
    public async Task A_temporary_outage_schedules_and_delivers_the_same_request_without_another_signal()
    {
        await using var database = new ApiFactory { BackgroundJobs = false };
        await database.InitializeAsync();
        var jira = new SimulatedJira();
        var outage = new TemporaryOutage(jira);
        await using var configured = jira.Start(database, worker: true);
        await using var host = configured.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHelpdeskTicketClient>();
            services.AddSingleton<IHelpdeskTicketClient>(outage);
            services.AddSingleton<TimeProvider>(outage);
        }));

        using var client = Client(host);
        var key = await SubmitAsync(host, client);
        var retryId = await PublishedHelpdeskEventAsync(database, key.Tenant, Ct, deferred: true);
        var target = new HelpdeskTicketTarget(key.Tenant, key.Id);
        Assert.Equal(target, outage.FirstTarget);
        Assert.Equal(1, outage.Calls);
        Assert.Equal(0, jira.Creates);
        await WaitForRequestAsync(host, key, (request, _) =>
            request is { DeliveryState: HelpdeskDeliveryState.Pending, JiraId: null, Attempts: 0 }
            && request.NextAttemptAtUtc == outage.DueUtc);

        // PostgreSQL suma la espera al registrar el turno, después de que Soporte fijó su vencimiento.
        // El consumidor exige ambas fechas. El transporte conserva sus temporizadores reales.
        var deliveryUtc = await DeliveryAtAsync(database, key.Tenant, retryId);
        var readyUtc = deliveryUtc > outage.DueUtc ? deliveryUtc : outage.DueUtc;
        outage.AdvanceTo(readyUtc);
        await WaitForCompletedTurnAsync(database, key.Tenant, retryId);
        await WaitForRequestAsync(host, key, IsLinked);
        Assert.Equal(2, outage.Calls);
        Assert.Equal(target, outage.RetryTarget);
        Assert.Equal(readyUtc, outage.RetriedAtUtc);
        Assert.Equal(1, jira.Creates);
        Assert.Equal(0, jira.Sweeps);
    }

    private static async Task<DateTime> DeliveryAtAsync(ApiFactory database, Guid tenant, Guid eventId)
    {
        await using var db = new NpgsqlConnection(database.AdminConnectionString);
        await db.OpenAsync(Ct);
        await using var query = new NpgsqlCommand("""
            SELECT delivery_at FROM dispatch.dispatch_events
            WHERE origin='local' AND tenant_id=$1 AND event_id=$2 AND contract='helpdesk.sync-requests'
            """, db);
        query.Parameters.AddWithValue(tenant);
        query.Parameters.AddWithValue(eventId);
        return Assert.IsType<DateTime>(await query.ExecuteScalarAsync(Ct));
    }

    /// <summary>La primera alta no llega a Jira. El resto usa los dos puertos del simulador habitual.</summary>
    private sealed class TemporaryOutage(SimulatedJira jira) : TimeProvider, IHelpdeskTicketClient
    {
        private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(5);
        private long frozenTicks;
        private int calls;
        internal int Calls => Volatile.Read(ref calls);
        internal HelpdeskTicketTarget FirstTarget { get; private set; }
        internal HelpdeskTicketTarget RetryTarget { get; private set; }
        internal DateTime DueUtc { get; private set; }
        internal DateTime RetriedAtUtc { get; private set; }

        public override DateTimeOffset GetUtcNow() => Volatile.Read(ref frozenTicks) is > 0 and var ticks
            ? new DateTimeOffset(ticks, TimeSpan.Zero) : jira.GetUtcNow();

        internal void AdvanceTo(DateTime utc) => Volatile.Write(ref frozenTicks, utc.Ticks);

        public Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft, CancellationToken ct)
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                FirstTarget = draft.Target;
                var now = StoredInstant.Truncate(jira.GetUtcNow().UtcDateTime);
                DueUtc = now.Add(RetryAfter);
                Volatile.Write(ref frozenTicks, now.Ticks);
                return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Unavailable, RetryAfter: RetryAfter));
            }

            RetryTarget = draft.Target;
            RetriedAtUtc = GetUtcNow().UtcDateTime;
            return jira.CreateAsync(draft, ct);
        }

        public Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct) =>
            jira.ReadAsync(target, jiraId, ct);

        public Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
            jira.FindAsync(target, ct);

        public Task<HelpdeskTicketChanges> ChangesAsync(string? nextPageToken, CancellationToken ct) =>
            jira.ChangesAsync(nextPageToken, ct);
    }
}
