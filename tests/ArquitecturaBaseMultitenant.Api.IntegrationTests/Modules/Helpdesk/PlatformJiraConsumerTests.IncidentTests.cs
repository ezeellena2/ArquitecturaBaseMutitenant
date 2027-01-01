using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>La conexión de Plataforma se prueba con un destino sustituido, sin sesión ni salida de red.</summary>
public sealed partial class PlatformJiraConsumerTests
{
    [Fact]
    public async Task Simulated_platform_issue_uses_only_the_platform_connection_and_safe_fields()
    {
        var services = new ServiceCollection();
        var store = new Connection();
        services.AddSingleton<IJiraConnectionRepository>(store);
        services.AddSingleton<IPayloadProtector>(store);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Options.Create(new HelpdeskOptions
        {
            CustomerLabel = "cliente-prueba",
            Jira = new()
            {
                ProjectKey = "SOP",
                ProblemIssueTypeId = "1",
                ImprovementIssueTypeId = "2",
                BaseUrl = "https://legacy.example.test",
                AccountEmail = "old@example.test",
                ApiToken = "synthetic"
            },
        }));
        services.AddHelpdeskJira();
        Assert.DoesNotContain(services, s => s.ServiceType == typeof(IHelpdeskPlatformIncidentClient)
            || s.ServiceType == typeof(IHelpdeskIncidentAutomation));
        var draft = new HelpdeskPlatformIncidentDraft(new(null, Guid.CreateVersion7()));
        var calls = 0;
        services.AddHelpdeskIncidentHttpSimulation(async (request, ct) =>
        {
            calls++;
            Assert.Equal(Site + "/rest/api/3/issue", request.RequestUri!.AbsoluteUri);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(Convert.ToBase64String(Encoding.UTF8.GetBytes("servicio@example.test:prueba-dos")),
                request.Headers.Authorization!.Parameter);
            var expected = JsonSerializer.SerializeToNode(new
            {
                fields = new
                {
                    project = new { key = "SOP" },
                    issuetype = new { id = "1" },
                    summary = draft.Summary,
                    labels = new[] { "cliente-prueba", draft.Reference }
                },
            });
            Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))));
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = JsonContent.Create(new { id = "12", key = "SOP-2", self = Site + "/rest/api/3/issue/12" }),
            };
        });
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var client = scope.ServiceProvider.GetRequiredService<IHelpdeskPlatformIncidentClient>();
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, (await client.CreateAsync(draft, Ct)).Outcome);
        store.Row = ActiveConnection();
        Assert.Equal(HelpdeskTicketOutcome.Linked, (await client.CreateAsync(draft, Ct)).Outcome);
        store.Unreadable = true;
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, (await client.CreateAsync(draft, Ct)).Outcome);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task An_ambiguous_search_or_foreign_link_cannot_authorize_a_platform_write()
    {
        var services = new ServiceCollection();
        var store = new Connection { Row = ActiveConnection() };
        services.AddSingleton<IJiraConnectionRepository>(store);
        services.AddSingleton<IPayloadProtector>(store);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Options.Create(new HelpdeskOptions
        {
            CustomerLabel = "cliente-prueba",
            Jira = new() { ProjectKey = "SOP", ProblemIssueTypeId = "1" },
        }));
        services.AddHelpdeskJira();
        var reference = new HelpdeskIncidentTarget(null, Guid.CreateVersion7()).Reference;
        var id = Guid.CreateVersion7();
        var issue = new
        {
            id = "12",
            key = "SOP-2",
            self = Site + "/rest/api/3/issue/12",
            fields = new { project = new { key = "SOP" }, labels = new[] { "cliente-prueba", reference, $"org-{id:N}" } }
        };
        var calls = 0;
        services.AddHelpdeskIncidentHttpSimulation((request, _) =>
        {
            calls++;
            var path = request.RequestUri!.AbsolutePath;
            object result = (request.Method.Method, path) switch
            {
                ("GET", "/rest/api/3/issue/12") => issue,
                ("POST", "/rest/api/3/search/jql") => new { issues = Array.Empty<object>(), isLast = true, total = 1 },
                _ => throw new InvalidOperationException("No se debe enviar una transición ni un comentario."),
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(result) });
        });
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var client = scope.ServiceProvider.GetRequiredService<IHelpdeskPlatformIncidentClient>();
        Assert.Equal(HelpdeskTicketOutcome.Inaccessible, (await client.FindAsync(reference + " extra", Ct)).Outcome);
        Assert.Equal(HelpdeskTicketOutcome.Rejected, (await client.CommentAsync(reference, "12", id, "diagnóstico", Ct)).Outcome);
        Assert.Equal(0, calls);
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, (await client.FindAsync(reference, Ct)).Outcome);
        Assert.Equal(HelpdeskTicketOutcome.Inaccessible, (await client.ReopenAsync(reference, "12", id, Ct)).Outcome);
        Assert.False((await client.ReadConversationAsync(reference, "12", Ct)).Complete);
        Assert.Equal(3, calls);
    }

    private static PlatformJiraConnection ActiveConnection()
    {
        var now = TimeProvider.System.GetUtcNow().UtcDateTime;
        var row = PlatformJiraConnection.Create();
        Assert.True(row.Activate(Site, Email.Create("servicio@example.test").Value, "operador",
            "dos", Guid.CreateVersion7(), now, now).IsSuccess);
        return row;
    }
}
