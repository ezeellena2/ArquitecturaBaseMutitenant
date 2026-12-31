using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

public sealed partial class HelpdeskAutomaticRecoveryTests
{
    /// <summary>Los dos puertos de Jira terminan aquí. El reloj conserva los temporizadores reales del transporte.</summary>
    private sealed class SimulatedJira : TimeProvider, IHelpdeskTicketClient, IHelpdeskConversationClient
    {
        private const string Issue = "4123516";
        private const string Key = "SOP-216";
        private HelpdeskTicketTarget target;
        private HelpdeskComment? accepted;
        private volatile bool visible;
        private volatile bool resolved;
        private int creates;
        private int posts;
        private int sweeps;
        internal int Creates => Volatile.Read(ref creates);
        internal int Posts => Volatile.Read(ref posts);
        internal int Sweeps => Volatile.Read(ref sweeps);
        public override DateTimeOffset GetUtcNow() => System.GetUtcNow().AddDays(resolved ? 1 : 0);
        internal void RevealReceipt() => visible = true;
        internal void ResolveWithoutWebhook() => resolved = true;

        internal WebApplicationFactory<Program> Start(ApiFactory database, bool worker) =>
            database.WithWebHostBuilder(builder =>
            {
                HelpdeskTestHost.Configure(builder, syncWorker: worker);
                builder.UseSetting("Authentication:Issuer", "https://localhost");
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IHelpdeskTicketClient>();
                    services.RemoveAll<IHelpdeskConversationClient>();
                    services.AddSingleton<IHelpdeskTicketClient>(this);
                    services.AddSingleton<IHelpdeskConversationClient>(this);
                    services.AddSingleton<TimeProvider>(this);
                });
            });

        public Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft, CancellationToken ct)
        {
            Assert.Equal(1, Interlocked.Increment(ref creates));
            target = draft.Target;
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, Issue, Key));
        }

        public Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget requested, CancellationToken ct)
            => throw new InvalidOperationException("No se perdió el acuse de alta.");

        public Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget requested, string jiraId, CancellationToken ct)
        {
            Assert.Equal(target, requested);
            Assert.Equal(Issue, jiraId);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, Issue, Key, GetUtcNow().UtcDateTime,
                resolved ? HelpdeskRequestStatus.Resolved : HelpdeskRequestStatus.InProgress));
        }

        public Task<HelpdeskTicketChanges> ChangesAsync(string? nextPageToken, CancellationToken ct)
        {
            Assert.Null(nextPageToken);
            Interlocked.Increment(ref sweeps);
            return Task.FromResult(new HelpdeskTicketChanges(HelpdeskTicketOutcome.Linked,
                [new(target, Issue, GetUtcNow().UtcDateTime)]));
        }

        public Task<HelpdeskTicketResult> CommentAsync(HelpdeskTicketTarget requested, string jiraId, Guid messageId,
            string text, CancellationToken ct)
        {
            Assert.Equal(target, requested);
            Assert.Equal(Issue, jiraId);
            var now = GetUtcNow().UtcDateTime;
            accepted = new("901", null, now, now, messageId);
            Assert.Equal(1, Interlocked.Increment(ref posts));
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Uncertain, RetryAfter: TimeSpan.FromSeconds(5)));
        }

        public Task<HelpdeskTicketResult> JoinCommentAsync(HelpdeskTicketTarget requested, string jiraId, Guid messageId,
            string text, CancellationToken ct) => throw new InvalidOperationException("No se solicitó una adhesión.");

        public Task<HelpdeskConversationResult> ReadConversationAsync(HelpdeskTicketTarget requested, string jiraId, CancellationToken ct)
        {
            Assert.Equal(target, requested);
            Assert.Equal(Issue, jiraId);
            return Task.FromResult(new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked,
                visible && accepted is { } comment ? [comment] : [], [], true));
        }

        public Task<HelpdeskTicketResult> ReopenAsync(HelpdeskTicketTarget requested, string jiraId, Guid messageId,
            CancellationToken ct) => throw new InvalidOperationException("No se pidió reabrir.");
    }
}
