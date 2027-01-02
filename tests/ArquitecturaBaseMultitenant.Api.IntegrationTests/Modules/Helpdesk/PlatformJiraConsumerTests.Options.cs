using System.Net;
using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>S5. Solo la selección completa de esa pantalla de alta, conexión e intento puede llegar a la oferta.</summary>
public sealed partial class PlatformJiraConsumerTests
{
    [Theory]
    [InlineData(HelpdeskRequestType.Problem, "10016")]
    [InlineData(HelpdeskRequestType.Improvement, "10014")]
    public async Task Options_follow_the_creation_screen_and_expire_with_the_original_attempt(HelpdeskRequestType type, string issueType)
    {
        using var test = new OptionScene();
        var client = test.Client;
        var row = await client.ReadOptionsAsync(test.Target, 7, type, test.Attempt, test.End, Ct);
        Assert.NotNull(row);
        var path = $"/rest/api/3/issue/createmeta/SOP/issuetypes/{issueType}";
        Assert.Equal([path + "?startAt=0&maxResults=100", path + "?startAt=1&maxResults=100", "/rest/api/3/priority/2"], test.Paths);
        var priority = Assert.Single(row.Selection.Options.Priorities);
        Assert.Equal(("2", "Alta", "Un bloqueo"), (priority.Id, priority.Name, priority.Description));
        Assert.Equal("31", Assert.Single(row.Selection.Options.Components).Id);
        Assert.True(await test.Reader.IsCurrentAsync(row, test.Target, 7, type, test.Attempt, Ct));
        Assert.False(await test.Reader.IsCurrentAsync(row, test.Target with { OrganizationId = Guid.NewGuid() }, 7, type, test.Attempt, Ct));
        Assert.False(await test.Reader.IsCurrentAsync(row, test.Target with { RequestId = Guid.NewGuid() }, 7, type, test.Attempt, Ct));
        Assert.False(await test.Reader.IsCurrentAsync(row, test.Target, 8, type, test.Attempt, Ct));
        Assert.False(await test.Reader.IsCurrentAsync(row, test.Target, 7, type, Guid.NewGuid(), Ct));
        var other = type == HelpdeskRequestType.Problem ? HelpdeskRequestType.Improvement : HelpdeskRequestType.Problem;
        Assert.False(await test.Reader.IsCurrentAsync(row, test.Target, 7, other, test.Attempt, Ct));
        test.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.False(await test.Reader.IsCurrentAsync(row, test.Target, 7, type, test.Attempt, Ct));
        Assert.Null(await test.ReadAsync());
        Assert.Equal(3, test.Paths.Count);
    }

    [Theory]
    [InlineData("gap")]
    [InlineData("project")]
    [InlineData("type")]
    [InlineData("badName")]
    [InlineData("changedTotal")]
    [InlineData("duplicateField")]
    [InlineData("duplicateOption")]
    [InlineData("badId")]
    [InlineData("emptyName")]
    [InlineData("wrongPriority")]
    [InlineData("failure")]
    [InlineData("expired")]
    [InlineData("rotation")]
    public async Task Options_discard_partial_or_changed_catalogues(string fault)
    {
        using var test = new OptionScene(fault);
        Assert.Null(await test.ReadAsync());
        Assert.InRange(test.Paths.Count, 1, 3);
    }

    [Theory]
    [InlineData("missing", 0, 1, 2)]
    [InlineData("oversized", 1, 0, 3)]
    public async Task Options_use_one_list_when_the_other_is_missing_or_too_long(string project, int priorities, int components, int calls)
    {
        using var test = new OptionScene(project);
        var row = await test.ReadAsync();
        Assert.NotNull(row);
        Assert.Equal(priorities, row.Priorities.Count);
        Assert.Equal(components, row.Components.Count);
        Assert.Equal(calls, test.Paths.Count);
    }

    [Fact]
    public async Task Options_never_use_legacy_configuration_or_survive_rotation()
    {
        using var test = new OptionScene();
        var row = await test.ReadAsync();
        Assert.NotNull(row);
        test.Config.Jira.ProblemIssueTypeId = "991";
        Assert.False(await test.Reader.IsCurrentAsync(row, test.Target, 7, HelpdeskRequestType.Problem, test.Attempt, Ct));
        test.Config.Jira.ProblemIssueTypeId = "10016";
        test.Config.CustomerLabel = "cliente-otra";
        Assert.False(await test.Reader.IsCurrentAsync(row, test.Target, 7, HelpdeskRequestType.Problem, test.Attempt, Ct));
        test.Config.CustomerLabel = "cliente-prueba";
        test.Rotate();
        Assert.False(await test.Reader.IsCurrentAsync(row, test.Target, 7, HelpdeskRequestType.Problem, test.Attempt, Ct));
        test.Store.Row = null;
        test.Config.Jira.BaseUrl = Site;
        Assert.Null(await test.ReadAsync());
        Assert.Equal(3, test.Paths.Count);
    }

    [Fact]
    public async Task Reservation_rechecks_the_local_version_after_the_http_client_has_closed()
    {
        var scene = new OptionScene();
        HelpdeskJiraSelection? selection;
        using (scene)
        {
            selection = await scene.ReadAsync();
        }
        Assert.NotNull(selection);
        var reader = scene.Reader;
        Assert.True(await reader.IsCurrentAsync(selection, scene.Target, 7, HelpdeskRequestType.Problem, scene.Attempt, Ct));
        scene.Rotate();
        Assert.False(await reader.IsCurrentAsync(selection, scene.Target, 7, HelpdeskRequestType.Problem, scene.Attempt, Ct));
        Assert.Equal(3, scene.Paths.Count);
    }

    private sealed class OptionScene : HttpMessageHandler
    {
        private readonly HttpClient http;
        private readonly string? fault;
        public readonly Connection Store = new();
        public readonly FakeTimeProvider Clock = new();
        public readonly Guid Attempt = Guid.NewGuid();
        public readonly HelpdeskTicketTarget Target = new(Guid.NewGuid(), Guid.NewGuid());
        public readonly List<string> Paths = [];
        public readonly HelpdeskOptions Config = new()
        {
            CustomerLabel = "cliente-prueba",
            Jira = new() { ProjectKey = "SOP", ProblemIssueTypeId = "10016", ImprovementIssueTypeId = "10014" },
        };
        public DateTime End { get; }
        public IHelpdeskJiraOptionsClient Client { get; }
        public IHelpdeskJiraSelectionReader Reader { get; }

        public OptionScene(string? fault = null)
        {
            this.fault = fault;
            var now = Clock.GetUtcNow().UtcDateTime;
            End = now.AddMinutes(1);
            Store.Row = PlatformJiraConnection.Create();
            Assert.True(Store.Row.Activate(Site, Email.Create("servicio@example.test").Value, "operador", "uno",
                Guid.NewGuid(), now, now).IsSuccess);
            Rotate();
            http = new HttpClient(this, disposeHandler: false);
            var platform = new HelpdeskPlatformJiraClient(http, Options.Create(Config), Clock, Store, Store);
            Client = Assert.IsAssignableFrom<IHelpdeskJiraOptionsClient>(platform);
            Reader = Assert.IsAssignableFrom<IHelpdeskJiraSelectionReader>(platform.Selections);
        }

        public void Rotate() => typeof(PlatformJiraConnection).GetProperty(nameof(PlatformJiraConnection.Version))!
            .SetValue(Store.Row, Store.Row!.Version + 1u);

        public Task<HelpdeskJiraSelection?> ReadAsync() =>
            Client.ReadOptionsAsync(Target, 7, HelpdeskRequestType.Problem, Attempt, End, Ct);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(Site, request.RequestUri!.GetLeftPart(UriPartial.Authority));
            Paths.Add(request.RequestUri.PathAndQuery);
            Assert.InRange(Paths.Count, 1, 3);
            var component = new { id = fault == "badId" ? "../31" : "31", name = fault == "emptyName" ? " " : "Accesos" };
            if (Paths.Count == 1)
            {
                var count = fault switch { "oversized" => 51, "duplicateOption" => 2, _ => 1 };
                var allowedValues = Enumerable.Range(0, count).Select(n =>
                    fault == "oversized" ? new { id = (n + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), name = "Área" } : component);
                return Page(0, 2, new { fieldId = "components", allowedValues });
            }
            if (Paths.Count == 2)
            {
                var fieldId = fault switch { "missing" => "summary", "duplicateField" => "components", _ => "priority" };
                return Page(fault == "gap" ? 2 : 1, fault == "changedTotal" ? 3 : 2,
                    new { fieldId, allowedValues = new[] { new { id = "2", name = "Alta" } } });
            }
            if (fault == "expired") Clock.Advance(TimeSpan.FromMinutes(1));
            if (fault == "rotation") Rotate();
            if (fault == "failure") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            return Ok(new { id = fault == "wrongPriority" ? "3" : "2", name = fault == "badName" ? "Baja" : "Alta", description = "Un bloqueo" });
        }

        private Task<HttpResponseMessage> Page(int startAt, int total, object field) =>
            Ok(new
            {
                startAt,
                total,
                maxResults = 1,
                fields = new[] { field },
                projectKey = fault == "project" ? "OTRO" : null,
                issueTypeId = fault == "type" ? "999" : null,
            });

        private static Task<HttpResponseMessage> Ok(object data) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(data, data.GetType()) });

        protected override void Dispose(bool disposing)
        {
            if (disposing) http.Dispose();
            base.Dispose(disposing);
        }
    }
}
