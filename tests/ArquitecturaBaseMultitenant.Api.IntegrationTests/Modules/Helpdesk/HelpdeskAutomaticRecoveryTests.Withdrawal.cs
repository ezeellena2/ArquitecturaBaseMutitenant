using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Publication = ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk.JiraTicketClientTests.Publication;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

public sealed partial class HelpdeskAutomaticRecoveryTests
{
    /// <summary>X2. La segunda página falla una vez. Solo el consumidor puede pedirla de nuevo.</summary>
    internal sealed class WithdrawalJira : TimeProvider, IHelpdeskTicketClient, IHelpdeskConversationClient
    {
        private long frozenTicks;
        private int reads;
        private int conversations;
        private HelpdeskTicketTarget expected;
        private DateTime updatedUtc;

        internal void Install(IServiceCollection services)
        {
            services.RemoveAll<IHelpdeskTicketClient>();
            services.RemoveAll<IHelpdeskConversationClient>();
            services.AddSingleton<IHelpdeskTicketClient>(this);
            services.AddSingleton<IHelpdeskConversationClient>(this);
            services.AddSingleton<TimeProvider>(this);
        }

        public override DateTimeOffset GetUtcNow() => Volatile.Read(ref frozenTicks) is > 0 and var ticks
            ? new DateTimeOffset(ticks, TimeSpan.Zero) : System.GetUtcNow();

        internal async Task<Guid> SignalAndWaitForRetryAsync(IServiceProvider root, ApiFactory database, HelpdeskTicketTarget target)
        {
            expected = target;
            updatedUtc = StoredInstant.Truncate(GetUtcNow().UtcDateTime);
            await using var scope = root.CreateAsyncScope();
            var webhook = scope.ServiceProvider.GetRequiredService<IHelpdeskWebhookService>();
            var scheduled = await webhook.ScheduleRefreshAsync(new(target, "123", updatedUtc), Ct);
            Assert.True(scheduled.IsSuccess && scheduled.Value);
            var retry = await PublishedHelpdeskEventAsync(database, target.OrganizationId, Ct, deferred: true);
            Assert.Equal(1, Volatile.Read(ref reads));
            Assert.Equal(1, Volatile.Read(ref conversations));
            return retry;
        }

        internal async Task AdvanceToRetryAsync(ApiFactory database, Guid tenant, Guid retry, DateTime due)
        {
            // El turno comprueba tanto la fecha del pedido como la del transporte.
            var release = await DeliveryAtAsync(database, tenant, retry);
            Volatile.Write(ref frozenTicks, Math.Max(due.Ticks, release.Ticks));
            await WaitForCompletedTurnAsync(database, tenant, retry);
            Assert.Equal(2, Volatile.Read(ref reads));
            Assert.Equal(2, Volatile.Read(ref conversations));
        }

        public Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct)
        {
            Assert.Equal(expected, target);
            Assert.Equal("123", jiraId);
            if (Interlocked.Increment(ref reads) == 1)
                Volatile.Write(ref frozenTicks, StoredInstant.Truncate(GetUtcNow().UtcDateTime).Ticks);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, jiraId, "SOP-123",
                updatedUtc, HelpdeskRequestStatus.Received, RetryAfter: TimeSpan.FromSeconds(5)));
        }

        public Task<HelpdeskConversationResult> ReadConversationAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct)
        {
            Assert.Equal(expected, target);
            var phase = Interlocked.Increment(ref conversations) == 1 ? Publication.Gap : Publication.Recovered;
            return JiraTicketClientTests.ReadPublicationAsync(new(target, 0, HelpdeskDeliveryState.Delivered,
                jiraId, null, true), phase);
        }

        public Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<HelpdeskTicketChanges> ChangesAsync(string? nextPageToken, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<HelpdeskTicketResult> CommentAsync(HelpdeskTicketTarget target, string id, Guid messageId, string text, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<HelpdeskTicketResult> JoinCommentAsync(HelpdeskTicketTarget target, string id, Guid messageId, string text, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<HelpdeskTicketResult> ReopenAsync(HelpdeskTicketTarget target, string id, Guid messageId, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
