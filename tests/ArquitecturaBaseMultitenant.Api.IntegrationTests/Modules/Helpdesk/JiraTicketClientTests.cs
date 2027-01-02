using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>SP-05 y SP-06. Una respuesta perdida jamás autoriza a repetir el alta por cuenta del adaptador.</summary>
public sealed partial class JiraTicketClientTests
{
    private const string Site = "https://soporte.example.test";
    private const string Customer = "cliente-prueba";
    private const string Self = Site + "/rest/api/3/issue/123";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly HelpdeskTicketTarget Target = new(Guid.CreateVersion7(), Guid.CreateVersion7());
    private static string[] Labels => [Customer, Target.OrganizationLabel, Target.RequestLabel];
    private static HelpdeskTicketDraft Draft => new(Target, HelpdeskRequestType.Problem, "Resumen privado",
        "Descripción reservada", "Taller Delta", "Usuarios", "/org/usuarios/{id}", "1.0.0", null,
        $"https://portal.example.test/plataforma/soporte/{Target.RequestId}");

    [Theory]
    [InlineData(HelpdeskRequestType.Problem, "10016", true)]
    [InlineData(HelpdeskRequestType.Problem, "10016", false)]
    [InlineData(HelpdeskRequestType.Improvement, "10014", true)]
    [InlineData(HelpdeskRequestType.Improvement, "10014", false)]
    public async Task Creation_uses_the_service_account_and_only_the_allowlisted_fields(
        HelpdeskRequestType type, string issueType, bool serverAssignsReporter)
    {
        // El servidor simulado usa la cuenta autenticada como informante o exige el campo explícito.
        using var scene = new Scene(_ => serverAssignsReporter
            ? Json(new { id = "123", key = "SOP-4", self = Self }, HttpStatusCode.Created)
            : Json(new { errors = new { reporter = "Reporter is required" } }, HttpStatusCode.BadRequest));
        scene.Configuration.Jira.ProblemIssueTypeId = "10016";
        scene.Configuration.Jira.ImprovementIssueTypeId = "10014";
        Assert.True(new HelpdeskOptionsValidator().Validate(null, scene.Configuration).Succeeded);
        var result = await scene.Issuer.CreateAsync(Draft with { Type = type }, Ct);
        Assert.Equal(1, scene.Calls);
        Assert.Equal(serverAssignsReporter ? HelpdeskTicketOutcome.Linked : HelpdeskTicketOutcome.Rejected, result.Outcome);
        Assert.Equal(serverAssignsReporter ? "SOP-4" : null, result.JiraKey);
        Assert.Equal(serverAssignsReporter ? "123" : null, result.JiraId);
        Assert.Equal(HttpMethod.Post, scene.Method);
        Assert.Equal("/rest/api/3/issue", scene.Path);
        using var document = JsonDocument.Parse(scene.Body);
        var fields = document.RootElement.GetProperty("fields");
        Assert.Equal(["description", "issuetype", "labels", "project", "summary"],
            fields.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal("SOP", fields.GetProperty("project").GetProperty("key").GetString());
        Assert.Equal(issueType, fields.GetProperty("issuetype").GetProperty("id").GetString());
        Assert.Equal(Draft.Title, fields.GetProperty("summary").GetString());
        Assert.Equal(Labels, fields.GetProperty("labels").Deserialize<string[]>());
        var description = fields.GetProperty("description");
        Assert.Equal("doc", description.GetProperty("type").GetString());
        Assert.Equal(1, description.GetProperty("version").GetInt32());
        var text = description.GetProperty("content").EnumerateArray()
            .SelectMany(item => item.GetProperty("content").EnumerateArray())
            .Select(item => item.GetProperty("text").GetString()).ToArray();
        Assert.Contains(Draft.Description, text);
        Assert.Contains(Draft.InboxUrl, text);
        Assert.DoesNotContain("synthetic", scene.Body);
        Assert.DoesNotContain("privado", Draft.ToString());
    }

    [Fact]
    public async Task A_classification_can_only_add_the_two_option_ids_after_authorization()
    {
        using var scene = new Scene(_ => Json(new { id = "123", key = "SOP-4", self = Self }, HttpStatusCode.Created));
        var draft = Draft with { Classification = new("21", "43") };
        Assert.Equal(HelpdeskTicketOutcome.Inaccessible, (await scene.Issuer.CreateAsync(draft, Ct)).Outcome);
        Assert.Equal(0, scene.Calls);
        Assert.Equal(HelpdeskTicketOutcome.Linked, (await scene.Client.CreateAsync(draft, Ct)).Outcome);
        Assert.Equal(1, scene.Calls);
        using var document = JsonDocument.Parse(scene.Body);
        var fields = document.RootElement.GetProperty("fields");
        Assert.Equal(["components", "description", "issuetype", "labels", "priority", "project", "summary"],
            fields.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("21", fields.GetProperty("priority").GetProperty("id").GetString());
        Assert.Equal("43", Assert.Single(fields.GetProperty("components").EnumerateArray()).GetProperty("id").GetString());
    }

    [Theory]
    [InlineData(400, HelpdeskTicketOutcome.Rejected)]
    [InlineData(401, HelpdeskTicketOutcome.Unavailable)]
    [InlineData(403, HelpdeskTicketOutcome.Unavailable)]
    [InlineData(429, HelpdeskTicketOutcome.Unavailable)]
    [InlineData(503, HelpdeskTicketOutcome.Uncertain)]
    [InlineData(201, HelpdeskTicketOutcome.Uncertain)]
    public async Task Only_a_definite_creation_rejection_costs_an_attempt(int code, HelpdeskTicketOutcome expected)
    {
        using var scene = new Scene(_ =>
        {
            var response = new HttpResponseMessage((HttpStatusCode)code) { Content = new StringContent("secreto") };
            response.Headers.RetryAfter = new(TimeSpan.FromMinutes(3));
            return response;
        });
        var result = await scene.Issuer.CreateAsync(Draft, Ct);
        Assert.Equal(expected, result.Outcome);
        Assert.Equal(TimeSpan.FromMinutes(3), result.RetryAfter);
        Assert.DoesNotContain("secreto", result.ToString());
        Assert.Equal(1, scene.Calls);
    }

    [Fact]
    public async Task An_inbox_link_cannot_contain_credentials_query_strings_or_another_request()
    {
        using var scene = new Scene(_ => throw new InvalidOperationException());
        foreach (var url in new[]
        {
            Draft.InboxUrl + "?token=privado",
            Draft.InboxUrl + "#privado",
            $"https://portal.example.test/plataforma/soporte/{Guid.CreateVersion7()}",
            $"https://otro:privado@portal.example.test/plataforma/soporte/{Target.RequestId}",
        })
        {
            var result = await scene.Issuer.CreateAsync(Draft with { InboxUrl = url }, Ct);
            Assert.Equal(HelpdeskTicketOutcome.Inaccessible, result.Outcome);
        }
        Assert.Equal(0, scene.Calls);
    }

    [Fact]
    public async Task No_outgoing_request_if_the_configured_site_or_project_is_invalid()
    {
        using var scene = new Scene(_ => throw new InvalidOperationException());
        scene.Configuration.Jira.ProjectKey = "KAN";
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, (await scene.Issuer.FindAsync(Target, Ct)).Outcome);
        scene.Configuration.Jira.ProjectKey = "SOP";
        scene.Configuration.Jira.BaseUrl = "http://soporte.example.test";
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, (await scene.Issuer.CreateAsync(Draft, Ct)).Outcome);
        scene.Configuration.Jira.BaseUrl = Site;
        scene.Configuration.CustomerLabel = "cliente-no-valido";
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, (await scene.Issuer.ChangesAsync(null, Ct)).Outcome);
        Assert.Equal(0, scene.Calls);
    }

    [Fact]
    public async Task A_lost_reply_does_not_trigger_a_second_post_or_leak_the_exception()
    {
        using var scene = new Scene(_ => throw new HttpRequestException("privado"));
        Assert.Equal(HelpdeskTicketOutcome.Uncertain, (await scene.Issuer.CreateAsync(Draft, Ct)).Outcome);
        Assert.Equal(1, scene.Calls);
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, (await scene.Issuer.FindAsync(Target, Ct)).Outcome);
        Assert.Equal(2, scene.Calls);
    }

    [Fact]
    public async Task Only_a_complete_scoped_search_proves_absence_or_a_unique_match()
    {
        using var scene = new Scene(call => call switch
        {
            1 => Json(new { issues = Array.Empty<object>(), isLast = true }),
            2 => Json(new { issues = new[] { Issue() }, isLast = true }),
            3 => Json(new { issues = new[] { Issue(), Issue() }, isLast = true }),
            4 => Json(new { issues = new[] { Issue() }, isLast = false, nextPageToken = "more" }),
            _ => Json(new { issues = Array.Empty<object>() }),
        });
        Assert.Equal(HelpdeskTicketOutcome.Missing, (await scene.Issuer.FindAsync(Target, Ct)).Outcome);
        Assert.Equal("/rest/api/3/search/jql", scene.Path);
        using var document = JsonDocument.Parse(scene.Body);
        var jql = document.RootElement.GetProperty("jql").GetString();
        Assert.Contains("project = SOP", jql);
        foreach (var label in Labels) Assert.Contains(label, jql);
        Assert.Equal(2, document.RootElement.GetProperty("maxResults").GetInt32());
        Assert.Equal(HelpdeskTicketOutcome.Linked, (await scene.Issuer.FindAsync(Target, Ct)).Outcome);
        Assert.Equal(HelpdeskTicketOutcome.Ambiguous, (await scene.Issuer.FindAsync(Target, Ct)).Outcome);
        Assert.Equal(HelpdeskTicketOutcome.Ambiguous, (await scene.Issuer.FindAsync(Target, Ct)).Outcome);
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, (await scene.Issuer.FindAsync(Target, Ct)).Outcome);
    }

    [Fact]
    public async Task No_read_for_a_non_numeric_id_and_no_status_from_another_site_project_id_or_label()
    {
        using var scene = new Scene(call => Json(call switch
        {
            1 => Issue(self: "https://otro.example.test/rest/api/3/issue/123"),
            2 => Issue(project: "KAN"),
            3 => Issue(id: "321", self: Site + "/rest/api/3/issue/321"),
            4 => Issue(labels: ["cliente-otro", Target.OrganizationLabel, Target.RequestLabel]),
            5 => Issue(labels: [.. Labels, "org-" + Guid.CreateVersion7().ToString("N")]),
            6 => Issue(labels: [Customer, Target.OrganizationLabel]),
            _ => Issue(labels: [Customer, Target.OrganizationLabel, "pedido-" + Guid.CreateVersion7().ToString("N")]),
        }));
        Assert.Equal(HelpdeskTicketOutcome.Inaccessible, (await scene.Issuer.ReadAsync(Target, "../otro", Ct)).Outcome);
        Assert.Equal(0, scene.Calls);
        for (var i = 0; i < 7; i++)
        {
            var result = await scene.Issuer.ReadAsync(Target, "123", Ct);
            Assert.Equal(HelpdeskTicketOutcome.Inaccessible, result.Outcome);
            Assert.Null(result.Status);
        }
    }

    [Theory]
    [InlineData(403)]
    [InlineData(404)]
    public async Task A_missing_or_unauthorized_issue_never_confirms_deletion(int code)
    {
        using var scene = new Scene(_ => new HttpResponseMessage((HttpStatusCode)code));
        var result = await scene.Issuer.ReadAsync(Target, "123", Ct);
        Assert.Equal(HelpdeskTicketOutcome.Inaccessible, result.Outcome);
        Assert.Null(result.Status);
    }

    [Theory]
    [InlineData("new", HelpdeskRequestStatus.Received)]
    [InlineData("indeterminate", HelpdeskRequestStatus.InProgress)]
    [InlineData("done", HelpdeskRequestStatus.Resolved)]
    public async Task Read_uses_the_stable_id_and_the_category_and_offset_from_the_verified_issue(
        string category, HelpdeskRequestStatus expected)
    {
        using var scene = new Scene(_ => Json(Issue(category: category)));
        var result = await scene.Issuer.ReadAsync(Target, "123", Ct);
        Assert.StartsWith("/rest/api/3/issue/123?", scene.Path);
        Assert.Equal(HelpdeskTicketOutcome.Linked, result.Outcome);
        Assert.Equal(expected, result.Status);
        Assert.Equal(new DateTime(2026, 12, 21, 21, 0, 0, DateTimeKind.Utc), result.UpdatedAtUtc);
    }

    [Fact]
    public async Task Daily_pages_verify_scope_and_reject_a_repeated_cursor_or_foreign_result()
    {
        using var scene = new Scene(call => call switch
        {
            1 or 2 => Json(new { issues = new[] { Issue() }, isLast = false, nextPageToken = "opaque" }),
            _ => Json(new { issues = new[] { Issue(), Issue(project: "KAN") }, isLast = true }),
        });
        var page = await scene.Issuer.ChangesAsync(null, Ct);
        Assert.Equal(HelpdeskTicketOutcome.Linked, page.Outcome);
        Assert.Equal(Target, Assert.Single(page.Items).Target);
        Assert.Contains(Customer, scene.Body);
        Assert.Contains("-35d", scene.Body);
        Assert.Equal("opaque", page.NextPageToken);
        var repeated = await scene.Issuer.ChangesAsync(page.NextPageToken, Ct);
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, repeated.Outcome);
        Assert.Empty(repeated.Items);
        var foreign = await scene.Issuer.ChangesAsync(null, Ct);
        Assert.NotEqual(HelpdeskTicketOutcome.Linked, foreign.Outcome);
        Assert.Empty(foreign.Items);
    }

    [Fact]
    public async Task A_platform_failure_shares_the_page_with_a_request_but_never_without_the_installation_label()
    {
        const string root = Site + "/rest/api/3/issue/";
        using var scene = new Scene(call => Json(new
        {
            issues = new[]
            {
                Issue(),
                Issue(id: "124", self: root + "124", labels: [Customer, $"S-{Guid.CreateVersion7():N}"]),
                Issue(id: "125", self: root + "125", labels: call == 1 ? [Customer] : ["cliente-otro"]),
            },
            isLast = true,
        }));
        var page = await scene.Issuer.ChangesAsync(null, Ct);
        Assert.Equal(HelpdeskTicketOutcome.Linked, page.Outcome);
        Assert.Equal(["123", "124", "125"], page.Items.Select(item => item.JiraId));
        Assert.Equal([Target, default, default], page.Items.Select(item => item.Target));
        var foreign = await scene.Issuer.ChangesAsync(null, Ct);
        Assert.Equal(HelpdeskTicketOutcome.Inaccessible, foreign.Outcome);
        Assert.Empty(foreign.Items);
    }

    private static object Issue(string id = "123", string self = Self, string project = "SOP",
        string[]? labels = null, string category = "new") =>
        new
        {
            id,
            self,
            key = "SOP-4",
            fields = new
            {
                project = new { key = project },
                labels = labels ?? Labels,
                updated = "2026-12-21T18:00:00.000-0300",
                status = new { statusCategory = new { key = category } },
            },
        };

    private static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = JsonContent.Create(body, body.GetType()) };

    private sealed class Scene : HttpMessageHandler
    {
        private readonly HttpClient http;
        private readonly Func<int, Scene, HttpResponseMessage> reply;
        public int Calls { get; private set; }
        public HttpMethod? Method { get; private set; }
        public string Body { get; private set; } = "";
        public string Path { get; private set; } = "";
        public HelpdeskTicketIssuer Issuer { get; }
        public HelpdeskOptions Configuration { get; }
        public JiraTicketClient Client { get; }

        public Scene(Func<int, HttpResponseMessage> reply) : this((call, _) => reply(call)) { }

        public Scene(Func<int, Scene, HttpResponseMessage> reply)
        {
            this.reply = reply;
            http = new HttpClient(this, disposeHandler: false);
            Configuration = new HelpdeskOptions
            {
                CustomerLabel = Customer,
                Jira = new()
                {
                    BaseUrl = Site,
                    ProjectKey = "SOP",
                    ProblemIssueTypeId = "1",
                    ImprovementIssueTypeId = "2",
                    AccountEmail = "service@example.test",
                    ApiToken = "synthetic",
                },
            };
            Client = new JiraTicketClient(http, Options.Create(Configuration), new FakeTimeProvider());
            Issuer = new(Client);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) http.Dispose();
            base.Dispose(disposing);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal(Site, request.RequestUri!.GetLeftPart(UriPartial.Authority));
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            Assert.Equal(Convert.ToBase64String(Encoding.UTF8.GetBytes("service@example.test:synthetic")),
                request.Headers.Authorization?.Parameter);
            Method = request.Method;
            Path = request.RequestUri.PathAndQuery;
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            return reply(Calls, this);
        }
    }
}
