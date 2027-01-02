using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk.HelpdeskIncidentPersistenceTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>El banco sustituye el transporte, no la decisión de crear, cerrar ni recuperar un acuse de SOP.</summary>
public sealed partial class PlatformJiraConsumerTests
{
    [Fact]
    public async Task Http_acknowledgements_are_recovered_by_reference_and_per_resolution()
    {
        await using var database = new ApiFactory { BackgroundJobs = false };
        await database.InitializeAsync();
        var now = TimeProvider.System.GetUtcNow().UtcDateTime.AddHours(-3);
        var sop = new IncidentSop(now);
        var connection = new Connection { Row = ActiveConnection() };
        using var host = database.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IJiraConnectionRepository>(connection);
                services.AddSingleton<IPayloadProtector>(connection);
                services.AddHelpdeskIncidentHttpSimulation(sop.RespondAsync);
            });
        });
        var key = Guid.CreateVersion7().ToString("N");
        Assert.Equal(HelpdeskFailureAction.Create, await CaptureAsync(host, null, key, now));
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var incidents = services.GetRequiredService<ApplicationDbContext>().Set<HelpdeskIncident>().AsNoTracking();
        var daily = services.GetRequiredService<HelpdeskDailyJob>();
        var first = await incidents.SingleAsync(Ct);
        Assert.Equal(first.Reference, sop.Reference);
        Assert.Equal("12", first.JiraId);
        for (var episode = 1; episode <= 2; episode++)
        {
            var at = now.AddHours(episode);
            sop.Close(at);
            Assert.Equal(JobRunOutcome.Completed, (await daily.RunAsync(Ct)).Outcome);
            var closed = await incidents.SingleAsync(Ct);
            Assert.Equal(HelpdeskRequestStatus.Resolved, closed.Status);
            Assert.Equal(Domain.Common.StoredInstant.Truncate(at), closed.ClosedAtUtc);
            Assert.Equal(HelpdeskFailureAction.Reopen, await CaptureAsync(host, null, key, at.AddMinutes(1)));
            Assert.Equal(JobRunOutcome.Completed, (await daily.RunAsync(Ct)).Outcome);
            Assert.Null((await incidents.SingleAsync(Ct)).PendingMessageId);
            Assert.Equal((1, episode, episode), (sop.Creates, sop.Reopens, sop.Comments));
        }
    }

    private sealed class IncidentSop(DateTime start, string id = "12", Guid? organization = null)
    {
        private const string Root = "/rest/api/3/issue";
        private readonly List<object> history = [];
        private readonly List<object> comments = [];
        private string status = "new";
        private DateTime updated = start;
        public string? Reference { get; private set; }
        public JsonNode? CreatedFields { get; private set; }
        public int Creates { get; private set; }
        public int Reopens { get; private set; }
        public int Comments => comments.Count;

        public void Close(DateTime at) => Move("done", at);

        private void Move(string next, DateTime at)
        {
            updated = at;
            status = next;
            history.Add(new
            {
                id = (history.Count + 1).ToString(CultureInfo.InvariantCulture),
                created = at,
                items = new[] { new { fieldId = "status", to = next } }
            });
        }

        public async Task<HttpResponseMessage> RespondAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            Assert.Equal(Site, uri.GetLeftPart(UriPartial.Authority));
            if (request.Method == HttpMethod.Get) return Read(uri.AbsolutePath);
            Assert.Equal(HttpMethod.Post, request.Method);
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!;
            switch (uri.AbsolutePath)
            {
                case "/rest/api/3/search/jql" when IsDailySearch(body):
                    return Daily(this);
                case "/rest/api/3/search/jql":
                    if (Reference is not null)
                        Assert.Contains(Reference, body["jql"]!.GetValue<string>(), StringComparison.Ordinal);
                    return Ok(new { issues = Reference is null ? Array.Empty<object>() : [Issue()], isLast = true });
                case Root:
                    CreatedFields = body["fields"];
                    Reference = CreatedFields!["labels"]!.AsArray().Last()!.GetValue<string>();
                    Creates++;
                    break;
                case var path when path == Root + "/" + id + "/transitions":
                    Assert.Equal("5", body["transition"]!["id"]!.GetValue<string>());
                    Reopens++;
                    Move("indeterminate", updated.AddMinutes(1));
                    break;
                case var path when path == Root + "/" + id + "/comment":
                    var blocks = body["body"]!["content"]!.AsArray();
                    Assert.Equal(2, blocks.Count);
                    Assert.Equal(HelpdeskTexts.Get("Helpdesk.IncidentRecurred", CultureInfo.CurrentUICulture),
                        blocks[1]!["content"]![0]!["text"]!.GetValue<string>());
                    comments.Add(new
                    {
                        id = (comments.Count + 1).ToString(CultureInfo.InvariantCulture),
                        author = new { accountId = "operador" },
                        created = updated,
                        updated,
                        body = body["body"]
                    });
                    break;
                default:
                    throw new InvalidOperationException("Ruta no prevista en la simulación.");
            }
            throw new HttpRequestException("Se perdió la confirmación después de guardar.");
        }

        internal static bool IsDailySearch(JsonNode body) =>
            body["jql"]!.GetValue<string>().Contains("updated >=", StringComparison.Ordinal);

        /// <summary>La búsqueda diaria ve juntas las fallas de Plataforma y las de cada organización.</summary>
        internal static HttpResponseMessage Daily(params IncidentSop[] all) => Ok(new
        {
            issues = all.Where(row => row.Reference is not null).OrderBy(row => row.updated).ThenBy(row => row.Id, StringComparer.Ordinal)
                .Select(row => row.Issue()).ToArray(),
            isLast = true,
        });

        private string Id => id;

        private object Issue() => new
        {
            id,
            key = "SOP-" + id,
            self = Site + Root + "/" + id,
            fields = new
            {
                project = new { key = "SOP" },
                labels = organization is { } tenant
                    ? new[] { "cliente-prueba", $"org-{tenant:N}", Reference }
                    : new[] { "cliente-prueba", Reference },
                updated,
                status = new { statusCategory = new { key = status } }
            },
        };

        private HttpResponseMessage Read(string path) => path switch
        {
            _ when path == Root + "/" + id => Ok(Issue()),
            "/rest/api/3/myself" => Ok(new { accountId = "operador" }),
            _ when path == Root + "/" + id + "/comment" => Ok(new { comments, startAt = 0, total = comments.Count, maxResults = 50 }),
            _ when path == Root + "/" + id + "/changelog" => Ok(new { values = history, startAt = 0, total = history.Count, maxResults = 50, isLast = true }),
            _ when path == Root + "/" + id + "/transitions" => Ok(new { transitions = new[] { new { id = "5", to = new { statusCategory = new { key = "indeterminate" } } } } }),
            "/rest/api/3/project/SOP/statuses" => Ok(new[] { new { statuses = new[] { "done", "indeterminate" }
                .Select(id => new { id, statusCategory = new { key = id } }) } }),
            _ => throw new InvalidOperationException("Lectura inesperada."),
        };

        private static HttpResponseMessage Ok(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    }
}
