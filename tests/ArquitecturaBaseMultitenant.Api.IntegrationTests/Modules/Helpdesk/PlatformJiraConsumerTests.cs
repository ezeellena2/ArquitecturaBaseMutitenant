using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Un turno nuevo toma la credencial de Plataforma sin sesión de usuario ni credenciales propias de Soporte.</summary>
public sealed partial class PlatformJiraConsumerTests
{
    private const string Site = "https://equipo-ficticio.atlassian.net";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_pending_request_uses_the_current_account_after_rotation_and_never_falls_back_after_key_loss()
    {
        var config = new HelpdeskOptions
        {
            CustomerLabel = "cliente-prueba",
            Jira = new() { ProjectKey = "SOP", ProblemIssueTypeId = "10016", ImprovementIssueTypeId = "10014" },
        };
        Assert.True(new HelpdeskOptionsValidator().Validate(null, config).Succeeded);
        var store = new Connection();
        using var handler = new Provider();
        using var http = new HttpClient(handler, disposeHandler: false);
        var clock = new FakeTimeProvider();
        var client = new HelpdeskPlatformJiraClient(http, Options.Create(config), clock, store, store);
        var draft = new HelpdeskTicketDraft(new(Guid.CreateVersion7(), Guid.CreateVersion7()), HelpdeskRequestType.Problem,
            "Ejemplo", "Texto de prueba", "Organización", null, null, "1.0", null, "https://portal.example.test/plataforma/soporte");
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, (await client.CreateAsync(draft, Ct)).Outcome);
        Assert.Equal(0, handler.Calls);

        var now = clock.GetUtcNow().UtcDateTime;
        var actor = Guid.CreateVersion7();
        var email = Email.Create("servicio@example.test").Value;
        var row = store.Row = PlatformJiraConnection.Create();
        Assert.True(row.Activate(Site, email, "operador", "uno", actor, now, now).IsSuccess);
        Assert.True(row.Activate(Site, email, "operador", "dos", actor, now, now).IsSuccess);
        Assert.Equal(HelpdeskTicketOutcome.Linked, (await client.CreateAsync(draft, Ct)).Outcome);
        Assert.Equal(1, handler.Calls);
        store.Unreadable = true;
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, (await client.FindAsync(draft.Target, Ct)).Outcome);
        Assert.Equal(1, handler.Calls);
    }

    private sealed class Connection : IJiraConnectionRepository, IPayloadProtector
    {
        public PlatformJiraConnection? Row { get; set; }
        public bool Unreadable { get; set; }
        public Task<string?> FindSiteAsync(CancellationToken ct) => Task.FromResult(Row?.Site);
        public Task<PlatformJiraConnection?> FindAsync(CancellationToken ct) => Task.FromResult(Row);
        public Task<PlatformJiraConnection?> GetForUpdateAsync(uint expectedVersion, CancellationToken ct) => throw new NotSupportedException();
        public void Add(PlatformJiraConnection row) => throw new NotSupportedException();
        public string Protect(string payload) => throw new NotSupportedException();
        public string Unprotect(string protectedPayload) => throw new NotSupportedException();
        public string? TryUnprotect(string protectedPayload, Guid scopeId) =>
            !Unreadable && scopeId == PlatformJiraConnection.SingletonId ? "prueba-" + protectedPayload : null;
    }

    private sealed class Provider : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            const string path = Site + "/rest/api/3/issue";
            Assert.Equal(path, request.RequestUri!.AbsoluteUri);
            Assert.Equal(Convert.ToBase64String(Encoding.UTF8.GetBytes("servicio@example.test:prueba-dos")), request.Headers.Authorization!.Parameter);
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var fields = document.RootElement.GetProperty("fields");
            Assert.Equal("operador", fields.GetProperty("reporter").GetProperty("id").GetString());
            Assert.Equal("SOP", fields.GetProperty("project").GetProperty("key").GetString());
            Assert.Equal("10016", fields.GetProperty("issuetype").GetProperty("id").GetString());
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = JsonContent.Create(new { id = "12", key = "SOP-2", self = path + "/12" }),
            };
        }
    }
}
