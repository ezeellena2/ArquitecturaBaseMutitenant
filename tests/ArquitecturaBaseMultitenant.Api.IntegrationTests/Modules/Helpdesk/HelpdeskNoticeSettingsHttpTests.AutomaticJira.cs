using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

public sealed partial class HelpdeskNoticeSettingsHttpTests
{
    /// <summary>Dos consumidores reales reciben el mismo cambio firmado. Solo se simulan las respuestas externas.</summary>
    private sealed class NoticeJira(PhoneProbe probe) : IHelpdeskTicketClient, IHelpdeskConversationClient
    {
        private const string Secret = "local-s2b-only";
        private const string Issue = "98031";
        private const string Key = "SOP-" + Issue;
        private readonly List<HelpdeskStatusChange> history = [];
        private HelpdeskComment? comment;
        private HelpdeskTicketTarget target;
        private DateTime updated;

        internal WebApplicationFactory<Program> Start(ApiFactory database) => database.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: true);
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "true");
            builder.UseSetting("Helpdesk:Jira:WebhookSecret", Secret);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHelpdeskTicketClient>();
                services.RemoveAll<IHelpdeskConversationClient>();
                services.AddSingleton<IHelpdeskTicketClient>(this);
                services.AddSingleton<IHelpdeskConversationClient>(this);
                probe.Install(services);
            });
        });

        internal async Task PublishAsync(HelpdeskTicketTarget destination, HelpdeskFactKind kind, DateTime at,
            HttpClient first, HttpClient second)
        {
            Assert.Equal(target, destination);
            updated = at;
            if (kind == HelpdeskFactKind.Reply) comment = new("81", "Respuesta privada de prueba", at, at, null);
            else if (kind == HelpdeskFactKind.Resolution) history.Add(new("82", HelpdeskRequestStatus.Resolved, at));
            else history.Add(new("83", HelpdeskRequestStatus.InProgress, at));
            var payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                timestamp = new DateTimeOffset(at).ToUnixTimeMilliseconds(),
                webhookEvent = "jira:issue_updated",
                issue = new
                {
                    id = Issue,
                    key = Key,
                    self = "https://soporte.example.test/rest/api/3/issue/" + Issue,
                    fields = new { labels = new[] { "cliente-prueba", target.OrganizationLabel, target.RequestLabel }, project = new { key = "SOP" } },
                },
            });
            await Task.WhenAll(SendAsync(first, payload), SendAsync(second, payload));
        }

        private static async Task SendAsync(HttpClient client, byte[] payload)
        {
            using var content = new ByteArrayContent(payload);
            content.Headers.ContentType = new("application/json");
            var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), payload);
            using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/helpdesk/jira") { Content = content };
            request.Headers.Add("X-Hub-Signature", $"sha256={Convert.ToHexStringLower(hash)}");
            using var received = await client.SendAsync(request, Ct);
            Assert.Equal(HttpStatusCode.NoContent, received.StatusCode);
        }

        public Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget requested, string jiraId, CancellationToken ct)
        {
            Assert.Equal(target, requested);
            Assert.Equal(Issue, jiraId);
            var status = history.Count == 0 ? HelpdeskRequestStatus.InProgress : history[^1].Status;
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, Issue, Key, updated, status));
        }

        public Task<HelpdeskConversationResult> ReadConversationAsync(HelpdeskTicketTarget requested, string jiraId, CancellationToken ct)
        {
            Assert.Equal(target, requested);
            Assert.Equal(Issue, jiraId);
            return Task.FromResult(new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked,
                comment is null ? [] : [comment], history.ToArray(), true));
        }

        public Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft, CancellationToken ct)
        {
            target = draft.Target;
            updated = TimeProvider.System.GetUtcNow().UtcDateTime;
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, Issue, Key));
        }
        public Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget request, CancellationToken ct) => throw new NotSupportedException();
        public Task<HelpdeskTicketChanges> ChangesAsync(string? next, CancellationToken ct) => throw new NotSupportedException();
        public Task<HelpdeskTicketResult> ReopenAsync(HelpdeskTicketTarget request, string id, Guid message, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<HelpdeskTicketResult> JoinCommentAsync(HelpdeskTicketTarget request, string id, Guid message, string text, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<HelpdeskTicketResult> CommentAsync(HelpdeskTicketTarget request, string id, Guid message, string text, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
